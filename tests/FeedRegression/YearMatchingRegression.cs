using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UmlautAdaptarr.Models;
using UmlautAdaptarr.Options;
using UmlautAdaptarr.Services;

internal static class YearMatchingRegression
{
    private const string Original = "Human.Target.S02E09.Imbroglio.GERMAN.DUBBED.DL.720p.HDTV.x264-euHD";
    private const string Corrected = "Human.Target.(2010).S02E09.Imbroglio.GERMAN.DUBBED.DL.720p.HDTV.x264-euHD";

    internal static async Task Run(bool checkSabnzbd)
    {
        var directory = Directory.CreateTempSubdirectory("ua-year-");
        try
        {
            var options = Options.Create(new GlobalOptions
            {
                SettingsDataDirectory = directory.FullName,
                SabnzbdScriptsDirectory = directory.FullName
            });
            var runtime = new ReleaseRenameRules(Path.Combine(AppContext.BaseDirectory, "release-renames.json"));
            var store = new SettingsStore(runtime, options);
            using var memory = new MemoryCache(new MemoryCacheOptions());
            var cache = new CacheService(memory);
            var matcher = new TitleMatchingService(cache, NullLogger<TitleMatchingService>.Instance, options, runtime,
                new SearchStatistics(TimeProvider.System));
            var series = new SearchItem(1, "94801", "Human Target (2010)", "Human Target (2010)", null, "tv", ["Zielperson"]);
            cache.CacheSearchItem(series);

            void Check(string input, string expected, string? id = null, bool useSearch = true)
            {
                var item = new XElement("item", new XElement("category", "5040"), new XElement("title", input));
                if (id != null)
                    item.Add(new XElement("attr", new XAttribute("name", "tvdbid"), new XAttribute("value", id)));
                var result = matcher.RenameTitlesInContent(new XElement("rss", item).ToString(), useSearch ? series : null);
                if (XDocument.Parse(result).Descendants("title").Single().Value != expected)
                    throw new Exception($"Year matching failed for {input}, ID {id}: {result}");
            }

            using var exporter = new SabnzbdScriptExport(store, options, NullLogger<SabnzbdScriptExport>.Instance);
            await exporter.StartAsync(CancellationToken.None);
            var flag = Path.Combine(options.Value.SabnzbdScriptsDirectory!, "year-matches", "enabled");
            for (var attempt = 0; attempt < 100 && !File.Exists(flag); attempt++) await Task.Delay(20);
            await exporter.StopAsync(CancellationToken.None);
            if (File.ReadAllText(flag) != "1") throw new Exception("SABnzbd did not receive the year switch.");
            Check(Original, Corrected);
            Check(Original, Corrected, useSearch: false);
            Check(Original, Corrected, "94801", false);
            Check("Zielperson.S01E02.German", "Human.Target.(2010).S01E02.German");
            Check(Original, Original, "76857");
            foreach (var input in new[] { Corrected, "Human.Target.1992.S02E09", "Human.Target.(1992).S02E09",
                "Human.Target.Reborn.S02E09", "Human.Target.S02E09E10", "Human.Target.S02E09.E10" })
                Check(input, input);
            cache.CacheSearchItem(new SearchItem(2, "76857", "Human Target (1992)", "Human Target (1992)", null, "tv", null));
            Check(Original, Original);
            Check(Original, Original, useSearch: false);
            Check(Original, Corrected, "94801");
            if (checkSabnzbd)
            {
                var test = new System.Diagnostics.ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
                    { UseShellExecute = false };
                test.ArgumentList.Add("tests/check_year_matching.py");
                test.ArgumentList.Add(directory.FullName);
                using var process = System.Diagnostics.Process.Start(test)!;
                await process.WaitForExitAsync();
                if (process.ExitCode != 0) throw new Exception("SABnzbd year matching failed.");
            }
            var custom = JsonSerializer.Deserialize<JsonElement>("""[{"from":"Human.Target.S02E09","to":"Special.S02E09"}]""");
            store.Save(store.Current with { Rules = custom });
            Check(Original, Original.Replace("Human.Target", "Special"), "94801");
            store.Save(store.Current with { YearMatchingEnabled = false, Rules = JsonSerializer.Deserialize<JsonElement>("[]") });
            store.Save(store.Current with { YearMatchingEnabled = null });
            _ = new SettingsStore(runtime, options);
            Check(Original, Original, "94801");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
        Console.WriteLine("Passed year matching, TVDB disambiguation, custom precedence and settings persistence.");
    }
}
