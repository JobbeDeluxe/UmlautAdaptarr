using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using UmlautAdaptarr.Controllers;
using UmlautAdaptarr.Options;
using UmlautAdaptarr.Services;

internal sealed class TestClock : TimeProvider
{
    private long ticks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => ticks;
    public void Advance(TimeSpan duration) => ticks += duration.Ticks;
}

internal static class StatusRegression
{
    private const string StatusPath = "/api/v1/status";

    internal static async Task Run(TestClock clock, SearchStatistics statistics)
    {
        await using var app = Build(statistics, new GlobalOptions { SettingsAdminKey = "admin-key", ApiKey = "proxy-key" });
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        await Expect(client, HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", "invalid");
        await Expect(client, HttpStatusCode.Unauthorized);
        Login(client, "proxy-key");
        await Expect(client, HttpStatusCode.Unauthorized);
        Login(client, "admin-key");
        using var post = await client.PostAsync(StatusPath, null);
        if (post.StatusCode != HttpStatusCode.MethodNotAllowed)
            throw new Exception("Status must be read-only.");

        // The mixed feed has one processing exception. The malformed feed adds one XML error.
        await Check(client, 8, 2);
        clock.Advance(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(2));
        await Check(client, 8, 2);
        clock.Advance(TimeSpan.FromSeconds(1));
        await Check(client, 8, 2);
        Parallel.For(0, 100, _ => statistics.RecordCorrection());
        statistics.RecordError();
        clock.Advance(TimeSpan.FromSeconds(1));
        await Check(client, 100, 1);
        clock.Advance(TimeSpan.FromDays(1));
        await Check(client, 0, 0);
        await app.StopAsync();

        foreach (var key in new string?[] { null, "proxy-key" })
        {
            var fresh = new SearchStatistics(clock);
            await using var server = Build(fresh, new GlobalOptions { ApiKey = key });
            await server.StartAsync();
            using var other = new HttpClient { BaseAddress = new Uri(server.Urls.Single()) };
            Login(other, "proxy-key");
            if (key == null)
                await Expect(other, HttpStatusCode.NotFound);
            else
            {
                await Check(other, null, null);
                fresh.RecordCorrection();
                await Check(other, 1, 0);
                fresh.RecordError();
                await Check(other, 1, 1);
            }
            await server.StopAsync();
        }

        var idle = new SearchStatistics(clock);
        clock.Advance(TimeSpan.FromDays(1));
        if (idle.Last24Hours() != (0L, 0L))
            throw new Exception("An idle day should report zero corrections and errors.");
    }

    private static WebApplication Build(SearchStatistics statistics, GlobalOptions options)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(statistics);
        builder.Services.AddSingleton<SettingsStore>();
        builder.Services.AddSingleton<ReleaseUpdates>();
        builder.Services.AddSingleton<CacheService>();
        builder.Services.AddSingleton(new ReleaseRenameRules(Path.Combine(AppContext.BaseDirectory, "release-renames.json")));
        builder.Services.AddMemoryCache();
        builder.Services.AddHttpClient();
        var app = builder.Build();
        app.MapSettings(options);
        return app;
    }

    private static void Login(HttpClient client, string key) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"admin:{key}")));

    private static async Task Expect(HttpClient client, HttpStatusCode expected)
    {
        using var response = await client.GetAsync(StatusPath);
        if (response.StatusCode != expected)
            throw new Exception($"Expected {expected} for status, got {response.StatusCode}.");
    }

    private static async Task Check(HttpClient client, long? corrections, long? errors)
    {
        using var response = await client.GetAsync(StatusPath);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        if (response.Headers.CacheControl?.NoStore != true ||
            response.Content.Headers.ContentType?.MediaType != "application/json" ||
            root.EnumerateObject().Count() != 3 || root.GetProperty("version").GetString() != ReleaseUpdates.Installed ||
            root.GetProperty("corrections24h").Deserialize<long?>() != corrections ||
            root.GetProperty("errors24h").Deserialize<long?>() != errors)
            throw new Exception($"Unexpected status response: {root}");
    }
}
