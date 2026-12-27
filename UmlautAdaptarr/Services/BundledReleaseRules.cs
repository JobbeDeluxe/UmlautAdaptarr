using System.Text.Json;

namespace UmlautAdaptarr.Services;

public sealed record BundledReleaseRule(string Id, string Name, string Source, JsonElement Rule);

public sealed record BundledReleaseRules(int Version, IReadOnlyList<BundledReleaseRule> Rules)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Keep this fingerprint stable even if the corresponding catalog rule changes in a later release.
    private static readonly JsonElement LegacyAbInsBeet = JsonSerializer.Deserialize<JsonElement>("""
        {"from":"Ab.ins.Beet.Die.Garten-Soap.2014.S{season}E{episode}",
         "to":"Ab.ins.Beet.Die.Garten-Soap.S{season}E{episode}",
         "searchTitle":"Ab ins Beet Die Garten Soap","tvdbId":"161441",
         "seasonAnchors":[{"from":2005,"to":1},{"from":2025,"to":21},{"from":2026,"to":22}]}
        """);

    internal static BundledReleaseRules Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "bundled-release-rules.json");
        var catalog = JsonSerializer.Deserialize<BundledReleaseRules>(File.ReadAllText(path), JsonOptions)
            ?? throw new InvalidDataException("Invalid bundled rule catalog.");
        if (catalog.Version < 1 || catalog.Rules == null ||
            catalog.Rules.Any(r => r == null || string.IsNullOrWhiteSpace(r.Id) || string.IsNullOrWhiteSpace(r.Name)) ||
            catalog.Rules.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != catalog.Rules.Count)
        {
            throw new InvalidDataException("The bundled rule catalog requires a version and unique rule IDs.");
        }
        foreach (var entry in catalog.Rules)
        {
            if (entry.Rule.ValueKind != JsonValueKind.Object ||
                !entry.Rule.TryGetProperty("tvdbId", out var id) || id.ValueKind != JsonValueKind.String ||
                !int.TryParse(id.GetString(), out var number) || number < 1)
            {
                throw new InvalidDataException("Every bundled release rule requires a valid TVDB ID.");
            }
        }
        _ = ReleaseRenameRules.Parse(JsonSerializer.Serialize(catalog.Rules.Select(r => r.Rule)));
        return catalog;
    }

    internal JsonElement RemoveLegacyCopies(JsonElement userRules) =>
        JsonSerializer.SerializeToElement(userRules.EnumerateArray().Where(rule =>
            !JsonElement.DeepEquals(rule, LegacyAbInsBeet)));

    internal JsonElement EffectiveRules(SettingsDraft settings)
    {
        IEnumerable<JsonElement> rules = settings.Rules.EnumerateArray();
        if (settings.BundledRulesEnabled != false)
        {
            var disabled = new HashSet<string>(settings.DisabledBundledRuleIds ?? [], StringComparer.Ordinal);
            var custom = rules.ToArray();
            rules = custom.Concat(Rules.Where(entry => !disabled.Contains(entry.Id) &&
                !custom.Any(rule => JsonElement.DeepEquals(rule, entry.Rule))).Select(entry => entry.Rule));
        }
        return JsonSerializer.SerializeToElement(rules);
    }
}
