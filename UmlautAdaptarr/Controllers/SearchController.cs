using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using UmlautAdaptarr.Models;
using UmlautAdaptarr.Options;
using UmlautAdaptarr.Services;
using UmlautAdaptarr.Utilities;

namespace UmlautAdaptarr.Controllers
{
    public abstract class SearchControllerBase(ProxyRequestService proxyRequestService, TitleMatchingService titleMatchingService, ReleaseRenameRules releaseRenameRules, IOptions<GlobalOptions> options, ILogger<SearchControllerBase> logger) : ControllerBase
    {
        private static readonly string[] SeriesIdentifiers = ["tvdbid", "tvmazeid", "imdbid", "rid", "tmdbid"];
        // TODO evaluate if this should be set to true by default
        private readonly bool TODO_FORCE_TEXT_SEARCH_ORIGINAL_TITLE = true;
        private readonly bool TODO_FORCE_TEXT_SEARCH_GERMAN_TITLE = false;
        protected async Task<IActionResult?> BaseSearch(string apiKey,
                                                       string domain,
                                                       IDictionary<string, string> queryParameters,
                                                       SearchItem? searchItem = null)
        {
            try
            {
                if (!AssureApiKey(apiKey))
                {
                    return Unauthorized("Unauthorized: Invalid or missing API key.");
                }

                if (!UrlUtilities.IsValidDomain(domain))
                {
                    return NotFound($"{domain} is not a valid URL.");
                }

                var releaseSearch = releaseRenameRules.GetReleaseSeasonSearch(queryParameters, searchItem);
                var initialSearchResult = await PerformSingleSearchRequest(domain, queryParameters);
                var initialContent = string.IsNullOrEmpty(initialSearchResult.Content)
                    ? string.Empty
                    : ProcessContent(initialSearchResult.Content, searchItem);
                AggregatedSearchResult? aggregatedResult = null;

                var additionalTextSearch = searchItem != null
                                           && !string.IsNullOrEmpty(searchItem.ExpectedTitle)
                                           && (TODO_FORCE_TEXT_SEARCH_GERMAN_TITLE || TODO_FORCE_TEXT_SEARCH_ORIGINAL_TITLE || 
                                           // TODO check if this is a good idea
                                           (searchItem.TitleSearchVariations.Length > 0 && !(searchItem.TitleSearchVariations.Length == 1 && searchItem.TitleSearchVariations[0] == searchItem.ExpectedTitle)));

                if (additionalTextSearch)
                {
                    // Aggregate the initial search result with additional results
                    // Remove identifiers for subsequent searches
                    // TODO rework this
                    RemoveSeriesIdentifiers(queryParameters);

                    var titleSearchVariations = new List<string>(searchItem?.TitleSearchVariations);
                    if (releaseRenameRules.UseYearMatching && searchItem?.TitleYear != null)
                    {
                        var withoutYear = searchItem.ExpectedTitle[..^searchItem.TitleYear.Length].TrimEnd();
                        if (!titleSearchVariations.Contains(withoutYear, StringComparer.OrdinalIgnoreCase))
                        {
                            titleSearchVariations.Add(withoutYear);
                        }
                    }

                    var searchQuery = string.Empty;
                    if (queryParameters.TryGetValue("q", out string? q))
                    {
                        searchQuery = q ?? string.Empty;
                        // Add original search query to title variations
                        if (!titleSearchVariations.Remove(searchQuery))
                        {
                            titleSearchVariations.Add(searchQuery);
                        }
                    }

                    var expectedTitle = searchItem.ExpectedTitle;

                    if (TODO_FORCE_TEXT_SEARCH_ORIGINAL_TITLE)
                    {
                        if (expectedTitle != searchQuery && !titleSearchVariations.Contains(expectedTitle))
                        {
                            titleSearchVariations.Add(expectedTitle);
                        }
                    }

                    // Handle multiple search requests based on German title variations
                    aggregatedResult = await AggregateSearchResults(domain, queryParameters, titleSearchVariations, searchItem);
                    if (!TryAggregateItems(aggregatedResult, initialContent) && releaseSearch == null)
                    {
                        return initialSearchResult;
                    }
                }

                if (releaseSearch != null)
                {
                    var target = aggregatedResult ?? new AggregatedSearchResult("application/xml", Encoding.UTF8);
                    if (aggregatedResult == null)
                    {
                        TryAggregateItems(target, initialContent);
                    }
                    if (await AddReleaseSeasonResults(domain, queryParameters, releaseSearch, target))
                    {
                        aggregatedResult = target;
                    }
                }

                if (aggregatedResult != null)
                {
                    return Content(aggregatedResult.Content, aggregatedResult.ContentType, aggregatedResult.ContentEncoding);
                }

                initialSearchResult.Content = initialContent;
                return initialSearchResult;
            }
            catch (Exception ex)
            {
                titleMatchingService.Statistics.RecordError();
                logger.LogError("Search failed ({ExceptionType}). {StackTrace}", ex.GetType().Name, ex.StackTrace);
                return StatusCode(StatusCodes.Status502BadGateway);
            }
        }


        private async Task<HttpResponseMessage> FetchFeed(string domain, IDictionary<string, string> queryParameters)
        {
            var requestUrl = UrlUtilities.BuildUrl(domain, queryParameters);
            var responseMessage = await proxyRequestService.ProxyRequestAsync(HttpContext, requestUrl);
            if (!responseMessage.IsSuccessStatusCode)
            {
                titleMatchingService.Statistics.RecordError();
            }
            return responseMessage;
        }

        private async Task<ContentResult> PerformSingleSearchRequest(string domain, IDictionary<string, string> queryParameters)
        {
            var responseMessage = await FetchFeed(domain, queryParameters);
            var content = await responseMessage.Content.ReadAsStringAsync();

            var encoding = responseMessage.Content.Headers.ContentType?.CharSet != null ?
                Encoding.GetEncoding(responseMessage.Content.Headers.ContentType.CharSet) :
                Encoding.UTF8;
            string contentType = responseMessage.Content.Headers.ContentType?.MediaType ?? "application/xml";
            
            return Content(content, contentType, encoding);
        }

        private async Task<bool> AddReleaseSeasonResults(string domain, IDictionary<string, string> queryParameters,
            ReleaseRenameRules.ReleaseSeasonSearch search, AggregatedSearchResult result)
        {
            var query = new Dictionary<string, string>(queryParameters)
            {
                ["season"] = search.Season.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["q"] = search.Title
            };
            RemoveSeriesIdentifiers(query);
            if (await AddMatchingReleases(query))
            {
                return true;
            }

            var episodeToken = search.Episode is int episode ? $"E{episode:D2}" : "";
            query["t"] = "search";
            query["q"] = $"{search.Title} S{search.Season:D2}{episodeToken}";
            query.Remove("season");
            query.Remove("ep");
            return await AddMatchingReleases(query);

            async Task<bool> AddMatchingReleases(Dictionary<string, string> parameters)
            {
                var response = await PerformSingleSearchRequest(domain, parameters);
                try
                {
                    var matches = new List<XElement>();
                    foreach (var item in XDocument.Parse(response.Content ?? "").Descendants("item"))
                    {
                        var title = item.Element("title");
                        if (title == null || !search.Matches(title.Value) ||
                            releaseRenameRules.CorrectTitle(title.Value) is not string corrected)
                        {
                            continue;
                        }

                        titleMatchingService.ApplyReleaseRename(title, corrected);
                        matches.Add(item);
                    }
                    result.AggregateItems(matches);
                    return matches.Count > 0;
                }
                catch (XmlException)
                {
                    titleMatchingService.Statistics.RecordError();
                    return false;
                }
            }
        }

        private static void RemoveSeriesIdentifiers(IDictionary<string, string> query)
        {
            foreach (var identifier in SeriesIdentifiers)
            {
                query.Remove(identifier);
            }
        }

        private string ProcessContent(string content, SearchItem? searchItem)
        {
            try
            {
                return titleMatchingService.RenameTitlesInContent(content, searchItem);
            }
            catch (Exception ex)
            {
                titleMatchingService.Statistics.RecordError();
                logger.LogError("Title processing failed; forwarding the original response ({ExceptionType}). {StackTrace}",
                    ex.GetType().Name, ex.StackTrace);
                return content;
            }
        }

        public async Task<AggregatedSearchResult> AggregateSearchResults(
            string domain,
            IDictionary<string, string> queryParameters,
            IEnumerable<string> titleSearchVariations,
            SearchItem? searchItem
            )
        {
            string defaultContentType = "application/xml";
            Encoding defaultEncoding = Encoding.UTF8;
            bool encodingSet = false;

            var aggregatedResult = new AggregatedSearchResult(defaultContentType, defaultEncoding);

            foreach (var titleVariation in titleSearchVariations)
            {
                queryParameters["q"] = titleVariation; // Replace the "q" parameter for each variation
                var responseMessage = await FetchFeed(domain, queryParameters);
                var content = await responseMessage.Content.ReadAsStringAsync();

                // Only update encoding from the first response
                if (!encodingSet && responseMessage.Content.Headers.ContentType?.CharSet != null)
                {
                    aggregatedResult.ContentEncoding = Encoding.GetEncoding(responseMessage.Content.Headers.ContentType.CharSet);
                    aggregatedResult.ContentType = responseMessage.Content.Headers.ContentType?.MediaType ?? defaultContentType;
                    encodingSet = true;
                }

                // Process and rename titles in the content
                content = ProcessContent(content, searchItem);

                // Aggregate the items into a single document
                TryAggregateItems(aggregatedResult, content);
            }

            return aggregatedResult;
        }

        private static bool TryAggregateItems(AggregatedSearchResult result, string content)
        {
            try
            {
                result.AggregateItems(content);
                return true;
            }
            catch (XmlException)
            {
                return false;
            }
        }

        internal bool AssureApiKey(string apiKey)
        {
            if (!string.IsNullOrEmpty(options.Value.ApiKey) && !apiKey.Equals(options.Value.ApiKey))
            {
                logger.LogWarning("Invalid or missing API key for request.");
                return false;
            }
            return true;
        }
    }

    public class SearchController(ProxyRequestService proxyRequestService,
                                  TitleMatchingService titleMatchingService,
                                  ReleaseRenameRules releaseRenameRules,
                                  SearchItemLookupService searchItemLookupService,
                                  IOptions<GlobalOptions> options,
                                  ILogger<SearchControllerBase> logger) : SearchControllerBase(proxyRequestService, titleMatchingService, releaseRenameRules, options, logger)
    {
        public readonly string[] LIDARR_CATEGORY_IDS = ["3000", "3010", "3020", "3040", "3050"];
        public readonly string[] READARR_CATEGORY_IDS = ["3030", "3130", "7000", "7010", "7020", "7030", "7100", "7110", "7120", "7130"];

        [HttpGet]
        public async Task<IActionResult> MovieSearch([FromRoute] string apiKey, [FromRoute] string domain)
        {
            if (!AssureApiKey(apiKey))
            {
                return Unauthorized("Unauthorized: Invalid or missing API key.");
            }

            var queryParameters = HttpContext.Request.Query.ToDictionary(
                 q => q.Key,
                 q => string.Join(",", q.Value));
            return await BaseSearch(apiKey, domain, queryParameters);
        }

        [HttpGet]
        public async Task<IActionResult> GenericSearch([FromRoute] string apiKey, [FromRoute] string domain)
        {
            if (!AssureApiKey(apiKey))
            {
                return Unauthorized("Unauthorized: Invalid or missing API key.");
            }

            var queryParameters = HttpContext.Request.Query.ToDictionary(
                 q => q.Key,
                 q => string.Join(",", q.Value));

            SearchItem? searchItem = null;

            if (queryParameters.TryGetValue("q", out string? title) && !string.IsNullOrEmpty(title))
            {
                if (queryParameters.TryGetValue("cat", out string? categories) && !string.IsNullOrEmpty(categories))
                {
                    // look for (audio-)book
                    if (categories.Split(',').Any(category => READARR_CATEGORY_IDS.Contains(category)))
                    {
                        var mediaType = "book";
                        searchItem = await searchItemLookupService.GetOrFetchSearchItemByExternalId(mediaType, title.GetReadarrTitleForExternalId());
                    }

                    // look for audio (lidarr)
                    if (searchItem == null && categories.Split(',').Any(category => LIDARR_CATEGORY_IDS.Contains(category)))
                    {
                        var mediaType = "audio";
                        searchItem = await searchItemLookupService.GetOrFetchSearchItemByExternalId(mediaType, title.GetLidarrTitleForExternalId());
                    }
                }
            }

            return await BaseSearch(apiKey, domain, queryParameters, searchItem);
        }

        [HttpGet]
        public async Task<IActionResult> BookSearch([FromRoute] string apiKey, [FromRoute] string domain)
        {
            if (!AssureApiKey(apiKey))
            {
                return Unauthorized("Unauthorized: Invalid or missing API key.");
            }

            var queryParameters = HttpContext.Request.Query.ToDictionary(
                 q => q.Key,
                 q => string.Join(",", q.Value));
            return await BaseSearch(apiKey, domain, queryParameters);
        }

        [HttpGet]
        public async Task<IActionResult> TVSearch([FromRoute] string apiKey, [FromRoute] string domain)
        {
            if (!AssureApiKey(apiKey))
            {
               return Unauthorized("Unauthorized: Invalid or missing API key.");
            }

            var queryParameters = HttpContext.Request.Query.ToDictionary(
                 q => q.Key,
                 q => string.Join(",", q.Value));

            SearchItem? searchItem = null;
            var mediaType = "tv";

            if (queryParameters.TryGetValue("tvdbid", out string? tvdbId) && !string.IsNullOrEmpty(tvdbId))
            {
                searchItem = await searchItemLookupService.GetOrFetchSearchItemByExternalId(mediaType, tvdbId);
            }
            else if (queryParameters.TryGetValue("q", out string? title) && !string.IsNullOrEmpty(title))
            {
                searchItem = await searchItemLookupService.GetOrFetchSearchItemByTitle(mediaType, title);
            }

            return await BaseSearch(apiKey, domain, queryParameters, searchItem);
        }

        [HttpGet]
        public async Task<IActionResult> MusicSearch([FromRoute] string apiKey, [FromRoute] string domain)
        {
            if (!AssureApiKey(apiKey))
            {
                return Unauthorized("Unauthorized: Invalid or missing API key.");
            }

            var queryParameters = HttpContext.Request.Query.ToDictionary(
                 q => q.Key,
                 q => string.Join(",", q.Value));
            return await BaseSearch(apiKey, domain, queryParameters);
        }
    }
}
