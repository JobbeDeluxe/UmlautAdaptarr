using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace UmlautAdaptarr.Services;

public sealed class ReleaseRenameRules
{
    private const string EpisodeToken = "{episode}";
    private const string SeasonToken = "{season}";
    private const string SuffixBoundary = @"(?=\z|[. _]+(?![. _]|EP?[0-9]|[0-9]+(?:\z|[. _-])))";
    private readonly List<(Regex Pattern, string Replacement, int MaxEpisode, SeasonMapping? Season)> rules = [];

    public ReleaseRenameRules(string path)
    {
        var definitions = JsonSerializer.Deserialize<Rule[]>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Release rename rules must be a JSON array.");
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
            var pattern = string.Concat(Regex.Split(rule.From!, @"(\{episode\}|\{season\})").Select(part => part switch
            {
                EpisodeToken => @"(?<episode>[0-9]{1,3})",
                SeasonToken => @"(?<season>[0-9]{1,4})",
                _ => Regex.Escape(part)
            }));
            rules.Add((new Regex(@"\A" + pattern + SuffixBoundary, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                rule.To, rule.MaxEpisode, season));
        }
    }

    public string? CorrectTitle(string title)
    {
        foreach (var (pattern, replacement, maxEpisode, season) in rules)
        {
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
        [property: JsonPropertyName("seasonAnchors")] SeasonAnchor[]? SeasonAnchors = null);

    private sealed record SeasonAnchor(
        [property: JsonPropertyName("from")] int From,
        [property: JsonPropertyName("to")] int To);

    private sealed record SeasonMapping(int FirstSource, int Offset);
}
