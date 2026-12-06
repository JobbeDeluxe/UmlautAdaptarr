using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace UmlautAdaptarr.Services;

public sealed class ReleaseRenameRules
{
    private const string EpisodeToken = "{episode}";
    private const string SuffixBoundary = @"(?=\z|[. _]+(?![. _]|EP?[0-9]|[0-9]+(?:\z|[. _-])))";
    private readonly List<(Regex Pattern, string Replacement, int MaxEpisode)> rules = [];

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

            var pattern = string.Join(@"(?<episode>[0-9]{1,3})", from.Select(Regex.Escape));
            rules.Add((new Regex(@"\A" + pattern + SuffixBoundary, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                rule.To, rule.MaxEpisode));
        }
    }

    public string? CorrectTitle(string title)
    {
        foreach (var (pattern, replacement, maxEpisode) in rules)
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
            return replacement.Replace(EpisodeToken, episode.Value.PadLeft(2, '0')) + title[match.Length..];
        }
        return null;
    }

    private static bool IsValidStem(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value == value.Trim() && value is not "." and not ".." &&
        value.IndexOfAny(['/', '\\', '<', '>', ':', '"', '|', '?', '*']) < 0 && !value.Any(char.IsControl);

    private sealed record Rule(
        [property: JsonPropertyName("from")] string? From,
        [property: JsonPropertyName("to")] string? To,
        [property: JsonPropertyName("maxEpisode")] int MaxEpisode = 999);
}
