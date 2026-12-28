using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using UmlautAdaptarr.Options;

namespace UmlautAdaptarr.Services;

internal sealed class SabnzbdScriptExport(SettingsStore settings, IOptions<GlobalOptions> options, ILogger<SabnzbdScriptExport> logger)
    : BackgroundService
{
    internal const string ScriptName = "sabnzbd-release-rename.py";
    internal const string RulesName = "release-renames.json";
    private const string MatchesDirectory = "year-matches";
    private static readonly TimeSpan MatchLifetime = TimeSpan.FromDays(30);
    private const UnixFileMode ScriptMode = UnixFileMode.UserRead | UnixFileMode.UserWrite |
        UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
    private const UnixFileMode RulesMode = UnixFileMode.UserRead | UnixFileMode.UserWrite |
        UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var directory = options.Value.SabnzbdScriptsDirectory;
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        var exportFailed = false;
        var nextCleanup = DateTime.MinValue;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        do
        {
            try
            {
                Directory.CreateDirectory(directory);
                var script = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, ScriptName));
                var scriptChanged = ExportFile(Path.Combine(directory, ScriptName), script, ScriptMode);
                var rulesChanged = ExportFile(Path.Combine(directory, RulesName), settings.ExportRules(), RulesMode);
                var matches = Path.Combine(directory, MatchesDirectory);
                Directory.CreateDirectory(matches);
                ExportFile(Path.Combine(matches, "enabled"), settings.Current.YearMatchingEnabled == true ? "1"u8.ToArray() : "0"u8.ToArray(), RulesMode);
                if (DateTime.UtcNow >= nextCleanup)
                {
                    foreach (var file in Directory.EnumerateFiles(matches, "*.json"))
                    {
                        if (Path.GetFileNameWithoutExtension(file) is { Length: 64 } hash && hash.All(Uri.IsHexDigit) &&
                            File.GetLastWriteTimeUtc(file) < DateTime.UtcNow - MatchLifetime)
                        {
                            File.Delete(file);
                        }
                    }
                    nextCleanup = DateTime.UtcNow.AddHours(12);
                }
                if (scriptChanged || rulesChanged || exportFailed)
                {
                    logger.LogInformation("SABnzbd script and rules exported to {Directory}.", directory);
                }
                exportFailed = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!exportFailed)
                {
                    logger.LogWarning("SABnzbd export to {Directory} failed ({ExceptionType}); retrying shortly.",
                        directory, ex.GetType().Name);
                }
                exportFailed = true;
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal static void RecordYearMatch(string? directory, YearMatch match, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(directory)) return;
        try
        {
            var matches = Path.Combine(directory, MatchesDirectory);
            Directory.CreateDirectory(matches);
            // The corrected release is the NZB name Sonarr sends to SABnzbd.
            var name = Regex.Replace(match.Release.Trim(), @"[. _]+", ".").ToLowerInvariant();
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
            var path = Path.Combine(matches, hash + ".json");
            var data = JsonSerializer.SerializeToUtf8Bytes(new { from = match.Source, to = match.Target });
            if (!ExportFile(path, data, RulesMode) && File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddDays(-1))
            {
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Unable to export the SABnzbd year match.");
        }
    }

    private static bool ExportFile(string path, byte[] content, UnixFileMode mode)
    {
        var file = new FileInfo(path);
        if (file.Exists && file.LinkTarget == null && file.Length == content.Length &&
            File.ReadAllBytes(path).AsSpan().SequenceEqual(content) &&
            (OperatingSystem.IsWindows() || File.GetUnixFileMode(path) == mode))
        {
            return false;
        }

        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(content);
            }
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temporary, mode);
            }
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
