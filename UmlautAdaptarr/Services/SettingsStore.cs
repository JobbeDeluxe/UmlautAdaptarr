using System.Text.Json;
using Microsoft.Extensions.Options;
using UmlautAdaptarr.Options;

namespace UmlautAdaptarr.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly ReleaseRenameRules runtimeRules;
    private readonly GlobalOptions options;
    private readonly string path;
    private readonly object saveLock = new();
    private SettingsDraft current;

    public BundledReleaseRules Catalog { get; }

    public SettingsStore(ReleaseRenameRules runtimeRules, IOptions<GlobalOptions> options)
        : this(runtimeRules, options, BundledReleaseRules.Load())
    {
    }

    internal SettingsStore(ReleaseRenameRules runtimeRules, IOptions<GlobalOptions> options, BundledReleaseRules catalog)
    {
        Catalog = catalog;
        this.runtimeRules = runtimeRules;
        this.options = options.Value;
        var directory = this.options.SettingsDataDirectory ?? Path.Combine(AppContext.BaseDirectory, "settings-data");
        path = Path.Combine(directory, "settings.json");
        var draft = File.Exists(path)
            ? JsonSerializer.Deserialize<SettingsDraft>(File.ReadAllText(path), JsonOptions)
                ?? throw new InvalidDataException("Invalid settings file.")
            : new SettingsDraft(null, JsonSerializer.Deserialize<JsonElement>(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "release-renames.json"))));
        current = Validate(draft, null, out var rules);
        runtimeRules.UseSavedRules(rules);
    }

    public SettingsDraft Current => Volatile.Read(ref current);
    public string? PrimaryHost => Current.PrimaryTitleApiHost ?? options.TitleApiPrimaryHost;

    public byte[] ExportRules() => JsonSerializer.SerializeToUtf8Bytes(Catalog.EffectiveRules(Current), JsonOptions);

    public void Save(SettingsDraft draft)
    {
        lock (saveLock)
        {
            var validated = Validate(draft, Current, out var updatedRules);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var temporary = path + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(validated, JsonOptions));
                File.Move(temporary, path, overwrite: true);
                runtimeRules.UseSavedRules(updatedRules);
                Volatile.Write(ref current, validated);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }

    internal ReleaseRenameRules PreviewRules(SettingsDraft draft)
    {
        _ = Validate(draft, Current, out var rules);
        return rules;
    }

    private SettingsDraft Validate(SettingsDraft draft, SettingsDraft? previous, out ReleaseRenameRules rules)
    {
        var host = draft.PrimaryTitleApiHost?.Trim().TrimEnd('/');
        if (!string.IsNullOrEmpty(host) && (!Uri.TryCreate(host, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)))
        {
            throw new InvalidDataException("Die Backend-Adresse muss eine HTTP- oder HTTPS-Basis-URL ohne Zugangsdaten, Query oder Fragment sein.");
        }
        if (draft.Rules.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Die Serienregeln müssen ein JSON-Array sein.");
        }
        // Old clients that don't send the new fields must not reactivate an opted-out rule.
        var disabled = draft.DisabledBundledRuleIds ?? previous?.DisabledBundledRuleIds ?? [];
        if (disabled.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 120))
        {
            throw new InvalidDataException("Ungültige ID in den deaktivierten Vorschlägen.");
        }
        var normalized = draft with
        {
            PrimaryTitleApiHost = string.IsNullOrEmpty(host) ? null : host,
            FallbackEnabled = draft.FallbackEnabled ?? previous?.FallbackEnabled ?? true,
            YearMatchingEnabled = draft.YearMatchingEnabled ?? previous?.YearMatchingEnabled ?? true,
            Rules = previous is null && draft.BundledRulesEnabled is null && draft.DisabledBundledRuleIds is null
                ? Catalog.RemoveLegacyCopies(draft.Rules)
                : draft.Rules,
            BundledRulesEnabled = draft.BundledRulesEnabled ?? previous?.BundledRulesEnabled ?? true,
            // Keep unknown IDs: a rule may come back in a later release.
            DisabledBundledRuleIds = disabled.Distinct(StringComparer.Ordinal).ToArray()
        };
        rules = ReleaseRenameRules.Parse(Catalog.EffectiveRules(normalized).GetRawText(), normalized.YearMatchingEnabled == true);
        return normalized;
    }
}

public sealed record SettingsDraft(string? PrimaryTitleApiHost, JsonElement Rules,
    bool? BundledRulesEnabled = null, string[]? DisabledBundledRuleIds = null, bool? FallbackEnabled = null,
    bool? YearMatchingEnabled = null);
