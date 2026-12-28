using System.Text.RegularExpressions;
using UmlautAdaptarr.Models;
using UmlautAdaptarr.Utilities;

namespace UmlautAdaptarr.Services;

internal sealed partial record YearMatch(string Source, string Target, string Release)
{
    internal static YearMatch? TryMatch(string release, SearchItem? series, CacheService cache, bool confirmedId)
    {
        var match = EpisodePrefix().Match(release);
        if (!match.Success) return null;
        var name = match.Groups["name"].Value;
        if (YearSuffix().IsMatch(name)) return null;
        var clean = name.Replace('_', ' ').GetCleanTitle();
        if (!confirmedId) series = cache.GetUniqueSeries(clean, series);
        if (series?.MediaType != "tv" || series.TitleYear == null ||
            !int.TryParse(series.ExternalId, out var id) || id <= 0 ||
            !series.YearlessTitles.Contains(clean, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        var separator = match.Groups["separator"].Value[0];
        var episode = match.Groups["episode"].Value;
        var target = series.ExpectedTitle.Replace(' ', separator) + separator + episode;
        return new YearMatch(match.Value, target, target + release[match.Length..]);
    }

    [GeneratedRegex(@"(?:^|[. _])\(?[0-9]{4}\)?$")]
    private static partial Regex YearSuffix();

    [GeneratedRegex(@"^(?<name>.+?)(?<separator>[._ ]+)(?<episode>S[0-9]{1,4}E[0-9]{1,3})(?=$|[._ ]+(?!E?[0-9]+(?:$|[._ -])))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EpisodePrefix();
}
