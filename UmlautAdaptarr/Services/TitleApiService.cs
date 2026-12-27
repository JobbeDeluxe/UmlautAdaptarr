using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using UmlautAdaptarr.Options;
using UmlautAdaptarr.Utilities;

namespace UmlautAdaptarr.Services
{
    public class TitleApiService(IHttpClientFactory clientFactory, ILogger<TitleApiService> logger, IOptions<GlobalOptions> options,
        SettingsStore? settings = null)
    {
        public const string PrimaryClientName = "PrimaryTitleApi";
        public GlobalOptions Options { get; } = options.Value;

        private DateTime lastRequestTime = DateTime.MinValue;
        private PrimaryFailure? primaryFailure;
        private string? PrimaryHost => settings?.PrimaryHost ?? Options.TitleApiPrimaryHost;
        private bool FallbackEnabled => settings?.Current.FallbackEnabled != false;

        private async Task EnsureMinimumDelayAsync()
        {
            var sinceLastRequest = DateTime.Now - lastRequestTime;
            if (sinceLastRequest < TimeSpan.FromSeconds(1))
            {
                await Task.Delay(TimeSpan.FromSeconds(1) - sinceLastRequest);
            }
            lastRequestTime = DateTime.Now;
        }

        public async Task<(string? germanTitle, string[]? aliases)> FetchGermanTitleAndAliasesByExternalIdAsync(string mediaType, string externalId)
        {
            if (mediaType == "tv" && await FetchPrimaryTitleAsync(externalId) is { } primary)
            {
                return primary;
            }
            return FallbackEnabled ? await FetchLegacyTitleAsync(mediaType, externalId) : (null, null);
        }

        private async Task<(string? germanTitle, string[]? aliases)> FetchLegacyTitleAsync(string mediaType, string externalId)
        {
            try
            {
                await EnsureMinimumDelayAsync();

                var httpClient = clientFactory.CreateClient();
                var titleApiUrl = $"{Options.UmlautAdaptarrApiHost}/tvshow_german.php?tvdbid={externalId}";
                logger.LogInformation($"TitleApiService GET {UrlUtilities.RedactApiKey(titleApiUrl)}");
                var response = await httpClient.GetStringAsync(titleApiUrl);
                var titleApiResponseData = JsonConvert.DeserializeObject<dynamic>(response);

                if (titleApiResponseData == null)
                {
                    logger.LogError($"Parsing UmlautAdaptarr TitleQuery API response for mediaType {mediaType} with external id {externalId} resulted in null");
                    return (null, null);
                }

                if (titleApiResponseData.status == "success" && !string.IsNullOrEmpty((string)titleApiResponseData.germanTitle))
                {
                    // TODO add filter for german aliases only in API
                    // then also add if there is a "deu" alias to search for it via text
                    string[]? aliases = null;

                    if (titleApiResponseData.aliases != null)
                    {
                        // Parse the aliases as a JArray
                        JArray aliasesArray = JArray.FromObject(titleApiResponseData.aliases);

                        // Project the 'name' field from each object in the array
                        aliases = aliasesArray.Children<JObject>()
                            .Select(alias => alias["name"].ToString())
                            .ToArray();
                    }
                    return (titleApiResponseData.germanTitle, aliases);
                }
            }
            catch (Exception ex)
            {
                logger.LogError($"Error fetching German title for TVDB ID {externalId}: {ex.Message}");
            }

            return (null, null);
        }

        public async Task<Dictionary<string, (string? germanTitle, string[]? aliases)>> FetchGermanTitlesAndAliasesByExternalIdBulkAsync(IEnumerable<string> tvdbIds)
        {
            var ids = tvdbIds.Distinct(StringComparer.Ordinal).ToArray();
            var primaryResults = new ConcurrentDictionary<string, (string? germanTitle, string[]? aliases)>();
            if (!string.IsNullOrWhiteSpace(PrimaryHost))
            {
                await Parallel.ForEachAsync(ids, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (id, cancellationToken) =>
                {
                    if (await FetchPrimaryTitleAsync(id, cancellationToken) is { } primary)
                    {
                        primaryResults.TryAdd(id, primary);
                    }
                });
            }

            var missing = ids.Where(id => !primaryResults.ContainsKey(id)).ToArray();
            var results = missing.Length == 0 || !FallbackEnabled ? [] : await FetchLegacyBulkAsync(missing);
            foreach (var (id, title) in primaryResults)
            {
                results[id] = title;
            }
            if (!primaryResults.IsEmpty)
            {
                var translated = primaryResults.Values.Count(result => result.germanTitle != null);
                logger.LogInformation("Primary title backend provided {Count} TV titles and confirmed {Untranslated} without a German translation.",
                    translated, primaryResults.Count - translated);
            }
            return results;
        }

        private async Task<(string? germanTitle, string[]? aliases)?> FetchPrimaryTitleAsync(string externalId,
            CancellationToken cancellationToken = default)
        {
            var host = PrimaryHost;
            var failure = Volatile.Read(ref primaryFailure);
            if (string.IsNullOrWhiteSpace(host) ||
                (failure?.Host == host && failure.RetryAfter > DateTime.UtcNow) ||
                !int.TryParse(externalId, out var tvdbId) || tvdbId < 1)
            {
                return null;
            }

            try
            {
                var endpoint = $"{host.TrimEnd('/')}/tvshow_german.php?tvdbid={tvdbId}";
                if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                {
                    DelayPrimaryRetry(host, "invalid URL");
                    return null;
                }

                using var http = clientFactory.CreateClient(PrimaryClientName);
                using var response = await http.GetAsync(uri, cancellationToken);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }
                if (!response.IsSuccessStatusCode)
                {
                    DelayPrimaryRetry(host, $"HTTP {(int)response.StatusCode}");
                    return null;
                }

                var title = await response.Content.ReadFromJsonAsync<PrimaryTitleResponse>(cancellationToken);
                if (title == null || title.TvdbId != tvdbId)
                {
                    return null;
                }
                if (title.Status == "no_translation")
                {
                    // A resolved series without a translation uses the title already provided by Sonarr.
                    return (null, null);
                }
                if (title.Status != "success" || string.IsNullOrWhiteSpace(title.GermanTitle))
                {
                    return null;
                }

                logger.LogDebug("Primary title backend provided TVDB ID {TvdbId}.", tvdbId);
                var aliases = title.Aliases?.Select(alias => alias?.Name).OfType<string>()
                    .Where(name => !string.IsNullOrWhiteSpace(name)).ToArray();
                return (title.GermanTitle, aliases);
            }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or NotSupportedException ||
                (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                DelayPrimaryRetry(host, ex.GetType().Name);
                return null;
            }
        }

        private void DelayPrimaryRetry(string host, string reason)
        {
            var now = DateTime.UtcNow;
            var previous = Interlocked.Exchange(ref primaryFailure, new PrimaryFailure(host, now.AddMinutes(1)));
            if (previous?.Host != host || previous.RetryAfter <= now)
            {
                logger.LogWarning("Primary title backend unavailable ({Reason}).", reason);
            }
        }

        private async Task<Dictionary<string, (string? germanTitle, string[]? aliases)>> FetchLegacyBulkAsync(IEnumerable<string> tvdbIds)
        {
            try
            {
                await EnsureMinimumDelayAsync();

                var httpClient = clientFactory.CreateClient();
                var bulkApiUrl = $"{Options.UmlautAdaptarrApiHost}/tvshow_german.php?bulk=true";
                logger.LogInformation($"TitleApiService POST {UrlUtilities.RedactApiKey(bulkApiUrl)}");

                // Prepare POST request payload
                var payload = new { tvdbIds = tvdbIds.ToArray() };
                var jsonPayload = JsonConvert.SerializeObject(payload);
                var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                // Send POST request
                var response = await httpClient.PostAsync(bulkApiUrl, content);
                if (!response.IsSuccessStatusCode)
                {
                    logger.LogError($"Failed to fetch German titles via bulk API. Status Code: {response.StatusCode}");
                    return [];
                }

                var responseContent = await response.Content.ReadAsStringAsync();
                var bulkApiResponseData = JsonConvert.DeserializeObject<dynamic>(responseContent);

                if (bulkApiResponseData == null || bulkApiResponseData.status != "success")
                {
                    logger.LogError($"Parsing UmlautAdaptarr Bulk API response resulted in null or an error status.");
                    return [];
                }

                // Process response data
                var results = new Dictionary<string, (string? germanTitle, string[]? aliases)>();
                foreach (var entry in bulkApiResponseData.data)
                {
                    string tvdbId = entry.tvdbId;
                    string? germanTitle = entry.germanTitle;

                    string[]? aliases = null;
                    if (entry.aliases != null)
                    {
                        JArray aliasesArray = JArray.FromObject(entry.aliases);
                        aliases = aliasesArray.Children<JObject>()
                            .Select(alias => alias["name"].ToString())
                            .ToArray();
                    }

                    results[tvdbId] = (germanTitle, aliases);
                }

                logger.LogInformation($"Successfully fetched German titles for {results.Count} TVDB IDs via bulk API.");

                return results;
            }
            catch (Exception ex)
            {
                logger.LogError($"Error fetching German titles in bulk: {ex.Message}");
                return new Dictionary<string, (string? germanTitle, string[]? aliases)>();
            }
        }

        public async Task<(string? germanTitle, string? externalId, string[]? aliases)> FetchGermanTitleAndExternalIdAndAliasesByTitle(string mediaType, string title)
        {
            if (!FallbackEnabled)
            {
                return (null, null, null);
            }

            try
            {
                await EnsureMinimumDelayAsync();

                var httpClient = clientFactory.CreateClient();
                var tvdbCleanTitle = title.Replace("ß", "ss");
                var titleApiUrl = $"{Options.UmlautAdaptarrApiHost}/tvshow_german.php?title={tvdbCleanTitle}";
                logger.LogInformation($"TitleApiService GET {UrlUtilities.RedactApiKey(titleApiUrl)}");
                var titleApiResponse = await httpClient.GetStringAsync(titleApiUrl);
                var titleApiResponseData = JsonConvert.DeserializeObject<dynamic>(titleApiResponse);

                if (titleApiResponseData == null)
                {
                    logger.LogError($"Parsing UmlautAdaptarr TitleQuery API response for title {title} resulted in null");
                    return (null, null, null);
                }

                if (titleApiResponseData.status == "success" && !string.IsNullOrEmpty((string)titleApiResponseData.germanTitle))
                {
                    var tvdbId = (string?)titleApiResponseData.tvdbId;
                    if (tvdbId != null && await FetchPrimaryTitleAsync(tvdbId) is { germanTitle: not null } primary)
                    {
                        return (primary.germanTitle, tvdbId, primary.aliases);
                    }

                    string[]? aliases = (titleApiResponseData.aliases as JArray)?.Select(alias =>
                            alias is JObject aliasObject ? (string?)aliasObject["name"] : (string?)alias)
                        .OfType<string>().ToArray();
                    return (titleApiResponseData.germanTitle, tvdbId, aliases);
                }
            }
            catch (Exception ex)
            {
                logger.LogError($"Error fetching German title for {mediaType} with title {title}: {ex.Message}");
            }

            return (null, null, null);
        }

        private sealed record PrimaryTitleResponse(string? Status, int TvdbId, string? GermanTitle, TitleAlias?[]? Aliases);
        private sealed record TitleAlias(string? Name);
        private sealed record PrimaryFailure(string Host, DateTime RetryAfter);
    }
}
