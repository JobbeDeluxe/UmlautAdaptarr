using Microsoft.Extensions.Options;
using UmlautAdaptarr.Options;

namespace UmlautAdaptarr.Services;

internal sealed class SabnzbdScriptExport(SettingsStore settings, IOptions<GlobalOptions> options, ILogger<SabnzbdScriptExport> logger)
    : BackgroundService
{
    internal const string ScriptName = "sabnzbd-release-rename.py";
    internal const string RulesName = "release-renames.json";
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
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        do
        {
            try
            {
                Directory.CreateDirectory(directory);
                var script = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, ScriptName));
                var scriptChanged = ExportFile(Path.Combine(directory, ScriptName), script, ScriptMode);
                var rulesChanged = ExportFile(Path.Combine(directory, RulesName), settings.ExportRules(), RulesMode);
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
