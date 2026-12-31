using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using UmlautAdaptarr.Options;
using UmlautAdaptarr.Services;

namespace UmlautAdaptarr.Controllers;

internal static class SettingsEndpoints
{
    private const int MaxRequestBytes = 256 * 1024;

    public static void MapSettings(this WebApplication app, GlobalOptions options)
    {
        var adminKey = string.IsNullOrWhiteSpace(options.SettingsAdminKey) ? options.ApiKey : options.SettingsAdminKey;
        async ValueTask<object?> Authorize(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
        {
            var context = invocation.HttpContext;
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            if (string.IsNullOrWhiteSpace(adminKey))
            {
                return Results.NotFound();
            }
            if (!IsAuthorized(context.Request.Headers.Authorization.ToString(), adminKey))
            {
                context.Response.Headers.WWWAuthenticate = "Basic realm=\"UmlautAdaptarr settings\", charset=\"UTF-8\"";
                return Results.Unauthorized();
            }
            if (!HttpMethods.IsGet(context.Request.Method) &&
                context.Request.Headers["X-UmlautAdaptarr-Settings"] != "1")
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }
            return await next(invocation);
        }

        app.MapGet("/api/v1/status", (SearchStatistics statistics) =>
        {
            var (corrections, errors) = statistics.Last24Hours();
            return Results.Ok(new
            {
                version = ReleaseUpdates.Installed,
                corrections24h = corrections,
                errors24h = errors
            });
        }).AddEndpointFilter(Authorize);

        var group = app.MapGroup("/settings").AddEndpointFilter(Authorize);
        group.MapGet("", () => UiFile("index.html", "text/html; charset=utf-8"));
        group.MapGet("/ui.css", () => UiFile("ui.css", "text/css; charset=utf-8"));
        group.MapGet("/ui.js", () => UiFile("ui.js", "text/javascript; charset=utf-8"));
        group.MapGet("/logo.png", () => UiFile("logo.png", "image/png"));
        group.MapGet("/favicon.ico", () => UiFile("favicon.ico", "image/x-icon"));
        group.MapGet("/api", (SettingsStore store) => Results.Ok(new
        {
            version = ReleaseUpdates.Installed,
            settings = store.Current,
            bundledRuleCatalog = store.Catalog,
            effectivePrimaryHost = store.PrimaryHost,
            configuredPrimaryHost = options.TitleApiPrimaryHost,
            fallbackHost = Uri.TryCreate(options.UmlautAdaptarrApiHost, UriKind.Absolute, out var fallback) &&
                fallback.Scheme is "http" or "https"
                ? fallback.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped)
                : null,
            sabnzbdAutoExport = !string.IsNullOrWhiteSpace(options.SabnzbdScriptsDirectory),
            sabnzbdScriptsDirectory = options.SabnzbdScriptsDirectory
        }));
        group.MapGet("/update", async (ReleaseUpdates updates) => Results.Ok(await updates.CheckAsync()));
        group.MapPut("/api", Save).WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes));
        group.MapPost("/preview", Preview).WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes));
        group.MapGet("/release-renames.json", (SettingsStore store) =>
            Results.File(store.ExportRules(), "application/json", SabnzbdScriptExport.RulesName));
        group.MapGet("/sabnzbd-release-rename.py", () => Results.File(
            Path.Combine(AppContext.BaseDirectory, SabnzbdScriptExport.ScriptName),
            "text/x-python", SabnzbdScriptExport.ScriptName));
    }

    private static IResult UiFile(string name, string contentType) =>
        Results.File(Path.Combine(AppContext.BaseDirectory, "SettingsUi", name), contentType);

    private static IResult Save(SettingsDraft draft, SettingsStore store, ILogger<SettingsStore> logger)
    {
        try
        {
            store.Save(draft);
            return Results.Ok(new { effectivePrimaryHost = store.PrimaryHost });
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Unable to write the settings data directory.");
            return Results.Problem("Das Settings-Verzeichnis ist nicht beschreibbar.", statusCode: 500);
        }
    }

    private static IResult Preview(PreviewRequest request, SettingsStore store, CacheService cache)
    {
        try
        {
            var rules = store.PreviewRules(request.Settings);
            var query = new Dictionary<string, string>
            {
                ["t"] = "tvsearch",
                ["q"] = request.SearchTitle ?? "",
                ["season"] = request.Season?.ToString() ?? "",
                ["ep"] = request.Episode?.ToString() ?? ""
            };
            if (!string.IsNullOrWhiteSpace(request.TvdbId))
            {
                query["tvdbid"] = request.TvdbId;
            }
            var search = rules.GetReleaseSeasonSearch(query, null);
            var episode = search?.Episode is int number ? $"E{number:D2}" : "";
            string? release = null;
            if (!string.IsNullOrWhiteSpace(request.ReleaseTitle))
            {
                release = rules.CorrectTitle(request.ReleaseTitle, request.TvdbId);
                if (release == null && rules.UseYearMatching && !string.IsNullOrWhiteSpace(request.TvdbId))
                {
                    var series = cache.GetSearchItemByExternalId("tv", request.TvdbId);
                    release = YearMatch.TryMatch(request.ReleaseTitle, series, cache, confirmedId: true)?.Release;
                }
            }
            return Results.Ok(new
            {
                search = search == null ? null : $"{search.Title} S{search.Season:D2}{episode}",
                release
            });
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    private static bool IsAuthorized(string header, string key)
    {
        if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        Span<byte> decoded = stackalloc byte[1024];
        if (!Convert.TryFromBase64String(header[6..], decoded, out var bytes))
        {
            return false;
        }
        var expected = Encoding.UTF8.GetBytes($"admin:{key}");
        return CryptographicOperations.FixedTimeEquals(decoded[..bytes], expected);
    }

    private sealed record PreviewRequest(SettingsDraft Settings, string? SearchTitle, string? TvdbId,
        int? Season, int? Episode, string? ReleaseTitle);
}
