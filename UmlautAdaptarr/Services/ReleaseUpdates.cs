using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;

namespace UmlautAdaptarr.Services;

internal sealed class ReleaseUpdates(IHttpClientFactory clients, IMemoryCache cache)
{
    private const string ReleasesUrl = "https://api.github.com/repos/JobbeDeluxe/UmlautAdaptarr-Deluxe/releases";
    internal static string Installed { get; } = typeof(ReleaseUpdates).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    internal Task<UpdateStatus?> CheckAsync() =>
        cache.GetOrCreateAsync(nameof(ReleaseUpdates), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            try
            {
                using var client = clients.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(4);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("UmlautAdaptarr");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                var releases = await client.GetFromJsonAsync<Release[]>(ReleasesUrl);
                var status = Compare(Installed, releases ?? []);
                if (status != null)
                {
                    entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
                }
                return status;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException)
            {
                return null;
            }
        });

    internal static UpdateStatus? Compare(string installed, IEnumerable<Release> releases)
    {
        var dev = installed.EndsWith("-dev", StringComparison.Ordinal);
        var suffix = dev ? "-dev" : "";
        if (!Version.TryParse(installed[..^suffix.Length], out var current) || current.Build < 0 ||
            current.Revision >= 0 || current == new Version(0, 0, 0))
        {
            return null;
        }

        Version? newest = null;
        foreach (var release in releases)
        {
            if (release.Draft || release.Prerelease != dev || release.Tag is not { } tag ||
                !tag.StartsWith('v') || !tag.EndsWith(suffix, StringComparison.Ordinal) ||
                !Version.TryParse(tag[1..^suffix.Length], out var number) ||
                number.Build < 0 || number.Revision >= 0)
            {
                continue;
            }
            if (newest == null || number > newest)
            {
                newest = number;
            }
        }
        return newest == null ? null : new UpdateStatus(newest + suffix, newest > current);
    }

    internal sealed record Release([property: JsonPropertyName("tag_name")] string? Tag, bool Prerelease, bool Draft);
    internal sealed record UpdateStatus(string Latest, bool Available);
}
