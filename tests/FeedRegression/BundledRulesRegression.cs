using System.Text.Json;
using Microsoft.Extensions.Options;
using UmlautAdaptarr.Options;
using UmlautAdaptarr.Services;

internal static class BundledRulesRegression
{
    private const string BeetId = "tvdb-161441-calendar-seasons";
    private const string Human = "Human.Target.S02E09.Imbroglio.GERMAN.DUBBED.DL.720p.HDTV.x264-euHD";
    private const string Beet = "Ab.ins.Beet.Die.Garten-Soap.2014.S2026E10.German";
    private const string BeetFixed = "Ab.ins.Beet.Die.Garten-Soap.S22E10.German";

    public static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("ua-bundled-rules-");
        try
        {
            var defaultPath = Path.Combine(AppContext.BaseDirectory, "release-renames.json");
            var options = Options.Create(new GlobalOptions { SettingsDataDirectory = directory.FullName });
            var runtime = new ReleaseRenameRules(defaultPath);
            // Old settings contain a copy of the bundled Ab ins Beet rule.
            File.WriteAllText(Path.Combine(directory.FullName, "settings.json"),
                "{\"rules\":" + File.ReadAllText(defaultPath) + "}");
            var store = new SettingsStore(runtime, options);
            Require(store.Current.Rules.GetArrayLength() == 0, "Legacy Ab ins Beet should migrate, not duplicate");
            Require(ExportCount(store) == 1, "Only the Ab ins Beet rule should be bundled");
            CheckParity(store, runtime, Human, null);
            CheckParity(store, runtime, Beet, BeetFixed);

            // New settings writes retain unrelated opt-outs, including IDs absent in this image.
            var custom = JsonSerializer.Deserialize<JsonElement>(
                """[{"from":"Other.Show.S01E01","to":"Other.Show.S01E02"}]""");
            store.Save(new SettingsDraft(null, custom, true, [BeetId, "unknown-future-rule"]));
            store.Save(new SettingsDraft(null, custom)); // Older client omitted the switches.
            Require(store.Current.DisabledBundledRuleIds!.Contains("unknown-future-rule"), "Unknown opt-out lost");
            CheckParity(store, runtime, Beet, null);

            // Emulate an upgraded catalog: the existing stable ID changes and another rule is added.
            var updated = store.Catalog with
            {
                Version = store.Catalog.Version + 1,
                Rules = store.Catalog.Rules.Select(entry => entry.Id == BeetId
                    ? entry with { Name = "Updated Ab ins Beet suggestion" }
                    : entry).Append(new BundledReleaseRule("new-test-rule", "New suggestion", "",
                        JsonSerializer.Deserialize<JsonElement>(
                            """{"tvdbId":"123","from":"New.Show.S01E01","to":"New.Show.S01E02"}"""))).ToArray()
            };
            var updatedRuntime = new ReleaseRenameRules(defaultPath);
            store = new SettingsStore(updatedRuntime, options, updated);
            CheckParity(store, updatedRuntime, Beet, null);
            CheckParity(store, updatedRuntime, "New.Show.S01E01", "New.Show.S01E02");

            store.Save(store.Current with { BundledRulesEnabled = false });
            store = new SettingsStore(updatedRuntime, options, updated);
            Require(ExportCount(store) == 1, "Global opt-out didn't persist across restart");
            CheckParity(store, updatedRuntime, Beet, null);
            CheckParity(store, updatedRuntime, "New.Show.S01E01", null);
            CheckParity(store, updatedRuntime, "Other.Show.S01E01", "Other.Show.S01E02");

            var overrideRule = JsonSerializer.Deserialize<JsonElement>(
                """[{"from":"Ab.ins.Beet.Die.Garten-Soap.2014.S2026E10","to":"My.Show.S01E10"}]""");
            store.Save(new SettingsDraft(null, overrideRule, true, []));
            CheckParity(store, updatedRuntime, Beet, "My.Show.S01E10.German");
            Require(store.PreviewRules(store.Current with { Rules = JsonSerializer.Deserialize<JsonElement>("[]") })
                .CorrectTitle(Beet, "161441") == BeetFixed, "Preview didn't use the effective draft");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
        Console.WriteLine("Passed bundled rule migration, precedence, durable opt-outs and SABnzbd export checks.");
    }

    private static int ExportCount(SettingsStore store) =>
        JsonSerializer.Deserialize<JsonElement>(store.ExportRules()).GetArrayLength();

    private static void CheckParity(SettingsStore store, ReleaseRenameRules runtime, string source, string? expected)
    {
        var exported = ReleaseRenameRules.Parse(System.Text.Encoding.UTF8.GetString(store.ExportRules()));
        Require(runtime.CorrectTitle(source) == expected && exported.CorrectTitle(source) == expected,
            "Effective and exported rules disagree or returned the wrong result for " + source);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }
}
