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

    internal static ReleaseRenameRules Parse(string json, bool yearMatchingEnabled = false) =>
        new(ReadDefinitions(json)) { YearMatchingEnabled = yearMatchingEnabled };

    internal void UseSavedRules(ReleaseRenameRules settings) => Volatile.Write(ref savedRules, settings);

    internal bool YearMatchingEnabled { get; init; }
    internal bool UseYearMatching => Volatile.Read(ref savedRules)?.YearMatchingEnabled ?? YearMatchingEnabled;

    private static Rule[] ReadDefinitions(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Rule[]>(json)
                ?? throw new InvalidDataException("Die Serienregeln müssen ein JSON-Array sein.");
        }
        catch (JsonException ex)
        {
            var match = Regex.Match(ex.Path ?? "", @"^\$\[(\d+)\]");
            var rule = match.Success ? $"Regel {int.Parse(match.Groups[1].Value) + 1} – " : "";
            throw new InvalidDataException($"{rule}Prüfe die Werte in der importierten JSON-Datei.", ex);
        }
    }

    private List<CompiledRule> ActiveRules => Volatile.Read(ref savedRules)?.rules ?? rules;

    private ReleaseRenameRules(Rule[] definitions)
    {
        foreach (var rule in definitions)
        {
            var number = rules.Count + 1;
            if (rule is null || !IsValidStem(rule.From) || !IsValidStem(rule.To))
            {
                throw new InvalidDataException($"Regel {number} – Gib ein gültiges Release-Muster und Sonarr-Muster ein. Verwende keine Zeichen wie /, : oder *.");
            }
            if (rule.MaxEpisode is < 1 or > 999)
            {
                throw new InvalidDataException($"Regel {number} – Die höchste Folgennummer muss zwischen 1 und 999 liegen.");
            }

            var from = rule.From!.Split(EpisodeToken);
            var to = rule.To!.Split(EpisodeToken);
            if (from.Length > 2 || to.Length > from.Length)
            {
                throw new InvalidDataException($"Regel {number} – Verwende {{episode}} höchstens einmal pro Muster. Wenn es im Sonarr-Muster steht, muss es auch im Release-Muster stehen.");
            }

            var season = CreateSeasonMapping(rule, number);
            if (rule.SearchTitle != null &&
                (string.IsNullOrWhiteSpace(rule.SearchTitle) || season == null || from.Length != 2 || to.Length != 2))
            {
                throw new InvalidDataException($"Regel {number} – Für einen Suchnamen brauchst du Staffelpaare und die Platzhalter {{season}} und {{episode}} in beiden Mustern.");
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

    private static SeasonMapping? CreateSeasonMapping(Rule rule, int number)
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
            throw new InvalidDataException($"Regel {number} – Verwende {{season}} einmal pro Muster und gib mindestens zwei Staffelpaare ein, etwa 2025 = 21 und 2026 = 22.");
        }

        var offset = anchors[0].To - anchors[0].From;
        if (anchors.Select(anchor => anchor.From).Distinct().Count() != anchors.Length ||
            anchors.Any(anchor => anchor.To - anchor.From != offset))
        {
            throw new InvalidDataException($"Regel {number} – Jede Ausgangsstaffel darf nur einmal vorkommen. Der Abstand zwischen den Staffelnummern muss in allen Paaren gleich sein.");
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
