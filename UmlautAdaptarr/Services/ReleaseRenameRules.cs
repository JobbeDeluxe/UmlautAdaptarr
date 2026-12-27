using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using UmlautAdaptarr.Models;

namespace UmlautAdaptarr.Services;

public sealed class ReleaseRenameRules
{
    private const string EpisodeToken = "{episode}";
    private const string SeasonToken = "{season}";
    private const string SuffixBoundary = @"(?=\z|[. _]+(?![. _]|EP?[0-9]|[0-9]+(?:\z|[. _-])))";
    private readonly List<CompiledRule> rules = [];
    private ReleaseRenameRules? savedRules;

    public ReleaseRenameRules(string path) : this(ReadDefinitions(File.ReadAllText(path)))
    {
    }

    internal static ReleaseRenameRules Parse(string json) => new(ReadDefinitions(json));

    internal void UseSavedRules(ReleaseRenameRules settings) => Volatile.Write(ref savedRules, settings);

    private static Rule[] ReadDefinitions(string json) => JsonSerializer.Deserialize<Rule[]>(json)
        ?? throw new InvalidDataException("Release rename rules must be a JSON array.");

    private List<CompiledRule> ActiveRules => Volatile.Read(ref savedRules)?.rules ?? rules;

    private ReleaseRenameRules(Rule[] definitions)
    {
        foreach (var rule in definitions)
        {
            if (rule is null || !IsValidStem(rule.From) || !IsValidStem(rule.To) || rule.MaxEpisode is < 1 or > 999)
            {
                throw new InvalidDataException("Each release rename rule requires a valid from, to and optional maxEpisode.");
            }

            var from = rule.From!.Split(EpisodeToken);
            var to = rule.To!.Split(EpisodeToken);
            if (from.Length > 2 || to.Length > from.Length)
            {
                throw new InvalidDataException("Use {episode} at most once in from and only reuse it in to if captured in from.");
            }

            var season = CreateSeasonMapping(rule);
            if (rule.SearchTitle != null &&
                (string.IsNullOrWhiteSpace(rule.SearchTitle) || season == null || from.Length != 2 || to.Length != 2))
            {
                throw new InvalidDataException("A searchTitle requires a continuous season rule that preserves {episode}.");
            }
            var pattern = string.Concat(Regex.Split(rule.From!, @"(\{episode\}|\{season\})").Select(part => part switch
            {
                EpisodeToken => @"(?<episode>[0-9]{1,3})",
                SeasonToken => @"(?<season>[0-9]{1,4})",
                _ => Regex.Escape(part)
            }));
            rules.Add(new CompiledRule(new Regex(@"\A" + pattern + SuffixBoundary, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                rule.To, rule.MaxEpisode, season, rule.SearchTitle, rule.TvdbId));
        }
    }

    public string? CorrectTitle(string title, string? tvdbId = null)
    {
        foreach (var (pattern, replacement, maxEpisode, season, _, configuredId) in ActiveRules)
        {
            if (!string.IsNullOrWhiteSpace(tvdbId) && configuredId != null && tvdbId != configuredId)
            {
                continue;
            }
            var match = pattern.Match(title);
            if (!match.Success)
            {
                continue;
            }
            var episode = match.Groups["episode"];
            var number = episode.Success ? int.Parse(episode.Value) : 1;
            if (number < 1 || number > maxEpisode)
            {
                continue;
            }
            var corrected = replacement.Replace(EpisodeToken, episode.Value.PadLeft(2, '0'));
            if (season != null)
            {
                var source = int.Parse(match.Groups["season"].Value);
                var target = source + season.Offset;
                if (source < season.FirstSource || target is < 1 or > 9999)
                {
                    continue;
                }
                corrected = corrected.Replace(SeasonToken, target.ToString("D2"));
            }
            return corrected + title[match.Length..];
        }
        return null;
    }

    internal ReleaseSeasonSearch? GetReleaseSeasonSearch(IDictionary<string, string> query, SearchItem? item)
    {
        if (!query.TryGetValue("t", out var type) || type != "tvsearch" ||
            !query.TryGetValue("season", out var seasonNumber) || !int.TryParse(seasonNumber, out var target) || target < 1)
        {
            return null;
        }

        int? episode = null;
        if (query.TryGetValue("ep", out var ep) && !string.IsNullOrEmpty(ep))
        {
            if (!int.TryParse(ep, out var number) || number is < 1 or > 999)
            {
                return null;
            }
            episode = number;
        }

        query.TryGetValue("q", out var title);
        query.TryGetValue("tvdbid", out var tvdbId);
        tvdbId = string.IsNullOrEmpty(tvdbId) ? item?.ExternalId : tvdbId;
        foreach (var (pattern, _, maxEpisode, season, searchTitle, configuredId) in ActiveRules)
        {
            if (searchTitle == null || season == null || episode > maxEpisode)
            {
                continue;
            }

            var titleKey = SearchKey(searchTitle);
            var sameSeries = !string.IsNullOrEmpty(tvdbId) && configuredId != null
                ? tvdbId == configuredId
                : titleKey == SearchKey(title) || titleKey == SearchKey(item?.ExpectedTitle);
            var source = (long)target - season.Offset;
            if (sameSeries && source >= season.FirstSource && source <= 9999 && source != target)
            {
                return new ReleaseSeasonSearch(searchTitle, (int)source, episode, maxEpisode, pattern);
            }
        }
        return null;
    }

    private static string SearchKey(string? title) =>
        string.Concat((title ?? "").Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private static SeasonMapping? CreateSeasonMapping(Rule rule)
    {
        var fromParts = rule.From!.Split(SeasonToken).Length;
        var toParts = rule.To!.Split(SeasonToken).Length;
        var anchors = rule.SeasonAnchors;
        if (anchors == null && fromParts == 1 && toParts == 1)
        {
            return null;
        }
        if (anchors == null || fromParts != 2 || toParts != 2 || anchors.Length < 2 ||
            anchors.Any(anchor => anchor is null || anchor.From is < 1 or > 9999 || anchor.To is < 1 or > 9999))
        {
            throw new InvalidDataException("A continuous season rule requires {season} once in both templates and at least two valid season anchors.");
        }

        var offset = anchors[0].To - anchors[0].From;
        if (anchors.Select(anchor => anchor.From).Distinct().Count() != anchors.Length ||
            anchors.Any(anchor => anchor.To - anchor.From != offset))
        {
            throw new InvalidDataException("Season anchors must have distinct source seasons and the same offset.");
        }
        return new SeasonMapping(anchors.Min(anchor => anchor.From), offset);
    }

    private static bool IsValidStem(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value == value.Trim() && value is not "." and not ".." &&
        value.IndexOfAny(['/', '\\', '<', '>', ':', '"', '|', '?', '*']) < 0 && !value.Any(char.IsControl);

    private sealed record Rule(
        [property: JsonPropertyName("from")] string? From,
        [property: JsonPropertyName("to")] string? To,
        [property: JsonPropertyName("maxEpisode")] int MaxEpisode = 999,
        [property: JsonPropertyName("seasonAnchors")] SeasonAnchor[]? SeasonAnchors = null,
        [property: JsonPropertyName("searchTitle")] string? SearchTitle = null,
        [property: JsonPropertyName("tvdbId")] string? TvdbId = null);

    private sealed record SeasonAnchor(
        [property: JsonPropertyName("from")] int From,
        [property: JsonPropertyName("to")] int To);

    private sealed record SeasonMapping(int FirstSource, int Offset);

    private sealed record CompiledRule(Regex Pattern, string Replacement, int MaxEpisode, SeasonMapping? Season,
        string? SearchTitle, string? TvdbId);

    internal sealed record ReleaseSeasonSearch(string Title, int Season, int? Episode, int MaxEpisode, Regex Pattern)
    {
        public bool Matches(string? releaseTitle)
        {
            if (releaseTitle == null)
            {
                return false;
            }
            var match = Pattern.Match(releaseTitle);
            if (!match.Success || int.Parse(match.Groups["season"].Value) != Season)
            {
                return false;
            }
            var number = int.Parse(match.Groups["episode"].Value);
            return number >= 1 && number <= MaxEpisode && (Episode == null || Episode == number);
        }
    }
}
