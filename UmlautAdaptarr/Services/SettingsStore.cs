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

    public SettingsStore(ReleaseRenameRules runtimeRules, IOptions<GlobalOptions> options)
    {
        this.runtimeRules = runtimeRules;
        this.options = options.Value;
        var directory = this.options.SettingsDataDirectory ?? Path.Combine(AppContext.BaseDirectory, "settings-data");
        path = Path.Combine(directory, "settings.json");
        if (File.Exists(path))
        {
            current = Validate(JsonSerializer.Deserialize<SettingsDraft>(File.ReadAllText(path), JsonOptions)
                ?? throw new InvalidDataException("Invalid settings file."), out var rules);
            runtimeRules.UseSavedRules(rules);
        }
        else
        {
            current = new SettingsDraft(null, JsonSerializer.Deserialize<JsonElement>(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "release-renames.json"))));
        }
    }

    public SettingsDraft Current => Volatile.Read(ref current);
    public string? PrimaryHost => Current.PrimaryTitleApiHost ?? options.TitleApiPrimaryHost;

    public byte[] ExportRules() => JsonSerializer.SerializeToUtf8Bytes(Current.Rules, JsonOptions);

    public void Save(SettingsDraft draft)
    {
        var validated = Validate(draft, out var updatedRules);
        lock (saveLock)
        {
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

    internal static SettingsDraft Validate(SettingsDraft draft, out ReleaseRenameRules rules)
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
        rules = ReleaseRenameRules.Parse(draft.Rules.GetRawText());
        return draft with { PrimaryTitleApiHost = string.IsNullOrEmpty(host) ? null : host };
    }
}

public sealed record SettingsDraft(string? PrimaryTitleApiHost, JsonElement Rules);
