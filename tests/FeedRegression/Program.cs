using System.Net;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UmlautAdaptarr.Controllers;
using UmlautAdaptarr.Models;
using UmlautAdaptarr.Options;
using UmlautAdaptarr.Services;

const string brokenAudio = "Defekter Interpret - Defektes Album - FLAC";
const string validAudio = "Die.Aerzte.Album.FLAC";
const string validTv = "Ueber.Den.Wolken.S01E02.1080p";
const string beetRelease = "Ab.ins.Beet.Die.Garten-Soap.2014.S2026E10.German.1080p.RTLP.WEB-DL.AAC2.0.H.264-GLOTZE";
const string correctedBeetRelease = "Ab.ins.Beet.Die.Garten-Soap.S22E10.German.1080p.RTLP.WEB-DL.AAC2.0.H.264-GLOTZE";
const string privateLink = "https://indexer.example/download?apikey=private-marker";

using var memory = new MemoryCache(new MemoryCacheOptions());
var cache = new CacheService(memory);
var options = Options.Create(new GlobalOptions { UserAgent = "", EnableChangedTitleCache = true });
var searchLogger = new RecordingLogger<SearchControllerBase>();
var rules = new ReleaseRenameRules(Path.Combine(AppContext.BaseDirectory, "release-renames.json"));
BundledRulesRegression.Run();
await YearMatchingRegression.Run(args.Contains("--check-sabnzbd"));
ReleaseUpdates.Release[] releases =
[
    new("v0.9.9", false, false), new("v0.9.10", false, false),
    new("v0.9.24-dev", true, false), new("v0.10.0-dev", true, false),
    new("v0.11.0", false, true), new("v0.7.7-jobbe.12", false, false)
];
if (ReleaseUpdates.Compare("0.9.9", releases) != new ReleaseUpdates.UpdateStatus("0.9.10", true) ||
    ReleaseUpdates.Compare("0.9.10", releases) != new ReleaseUpdates.UpdateStatus("0.9.10", false) ||
    ReleaseUpdates.Compare("0.9.24-dev", releases) != new ReleaseUpdates.UpdateStatus("0.10.0-dev", true) ||
    ReleaseUpdates.Compare("0.11.0-dev", releases)?.Available != false ||
    ReleaseUpdates.Compare("0.0.0-local", releases) != null || ReleaseUpdates.Compare("0.9.1", []) != null)
{
    throw new Exception("Release channel or version comparison failed.");
}
var clock = new TestClock();
var statistics = new SearchStatistics(clock);
clock.Advance(TimeSpan.FromSeconds(1));
var matcher = new TitleMatchingService(cache, NullLogger<TitleMatchingService>.Instance, options, rules, statistics);
cache.CacheSearchItem(new SearchItem(22, "161441", "Ab ins Beet Die Garten Soap",
    "Ab ins Beet! Die Garten-Soap", "Ab ins Beet Die Garten Soap", "tv", null));
var malformedItem = new SearchItem(1, "1", "Defektes Album", "Defektes Album", null, "audio", null, "Defekter Interpret");
cache.CacheSearchItem(malformedItem);
malformedItem.TitleMatchVariations = [null!];
cache.CacheSearchItem(new SearchItem(2, "2", "Album", "Album", null, "audio", null, "Die Ärzte"));
cache.CacheSearchItem(new SearchItem(3, "3", "Über den Wolken", "Über den Wolken", "Über den Wolken", "tv", null));
var brokenTv = new SearchItem(4, "4", "Kaputte Serie", "Kaputte Serie", "Kaputte Serie", "tv", null);
cache.CacheSearchItem(brokenTv);
brokenTv.ExpectedTitle = null!;

var audioFeed = Feed(("Audio > Lossless", brokenAudio), ("Audio > Lossless", validAudio));
var audioResult = await Search(audioFeed, "audio.example");
Check(Titles(audioResult), brokenAudio, "Die Ärzte - Album-[FLAC]");

var mixedFeed = Feed(("Audio > MP3", brokenAudio), ("TV > HD", "Kaputte.Serie.S01E01"),
    ("TV > HD", validTv), ("5040", beetRelease), ("5040", beetRelease.Replace("E10", "E11")),
    ("5040", beetRelease.Replace("2026E10", "2025E01")), ("5040", beetRelease.Replace("2026E10", "2027E02")));
var mixedResult = await Search(mixedFeed, "mixed.example");
Check(Titles(mixedResult), brokenAudio, "Kaputte.Serie.S01E01", "Über.den.Wolken.S01E02.1080p",
    correctedBeetRelease, correctedBeetRelease.Replace("E10", "E11"),
    correctedBeetRelease.Replace("22E10", "21E01"), correctedBeetRelease.Replace("22E10", "23E02"));
if (mixedResult.Descendants("link").Count(link => link.Value == privateLink) != 7 ||
    cache.GetOriginalTitleFromRenamed(correctedBeetRelease) != beetRelease)
{
    throw new Exception("Download URLs or the original title were lost.");
}

foreach (string token in new[] { "2026E10E11", "2026E10-E11", "2026E10.E11", "2004E10", "2026E00" })
{
    if (rules.CorrectTitle(beetRelease.Replace("2026E10", token)) != null)
    {
        throw new Exception($"Unexpected correction for {token}.");
    }
}

if (rules.CorrectTitle(beetRelease.Replace("2026E10", "2005E01")) != correctedBeetRelease.Replace("22E10", "01E01") ||
    rules.CorrectTitle(beetRelease.Replace("2026E10", "2015E08")) != correctedBeetRelease.Replace("22E10", "11E08") ||
    rules.CorrectTitle(beetRelease.Replace("2026E10", "2028E20")) != correctedBeetRelease.Replace("22E10", "24E20") ||
    rules.CorrectTitle(correctedBeetRelease) != null)
{
    throw new Exception("Continuous Ab ins Beet season rules did not preserve the expected sequence.");
}

for (int episode = 1; episode <= 16; episode++)
{
    var title = beetRelease.Replace("E10", $"E{episode:D2}");
    if (rules.CorrectTitle(title) != correctedBeetRelease.Replace("E10", $"E{episode:D2}"))
    {
        throw new Exception($"Missing correction for episode {episode}.");
    }
}

var customRulesPath = Path.GetTempFileName();
try
{
    File.WriteAllText(customRulesPath, """
        [
          {"from":"Andere.Serie.S01E04","to":"Andere.Serie.S02E10"},
          {"from":"Andere.Serie.S2024E{episode}","to":"Andere.Serie.S04E{episode}"},
          {
            "from":"Andere.Serie.S{season}E{episode}",
            "to":"Andere.Serie.S{season}E{episode}",
            "seasonAnchors":[{"from":100,"to":3},{"from":101,"to":4}]
          }
        ]
        """);
    var customRules = new ReleaseRenameRules(customRulesPath);
    if (customRules.CorrectTitle("Andere.Serie.S01E04.1080p-GRP") != "Andere.Serie.S02E10.1080p-GRP" ||
        customRules.CorrectTitle("Andere.Serie.S2024E1.1080p-GRP") != "Andere.Serie.S04E01.1080p-GRP" ||
        customRules.CorrectTitle("Andere.Serie.S102E07.1080p-GRP") != "Andere.Serie.S05E07.1080p-GRP" ||
        customRules.CorrectTitle("Andere.Serie.S99E07.1080p-GRP") != null)
    {
        throw new Exception("Custom exact-episode or season rules failed.");
    }

    foreach (var invalidAnchors in new[]
    {
        """[{"from":100,"to":3}]""",
        """[{"from":100,"to":3},{"from":100,"to":3}]""",
        """[{"from":100,"to":3},{"from":101,"to":5}]"""
    })
    {
        File.WriteAllText(customRulesPath, $$"""
            [{"from":"Andere.Serie.S{season}E{episode}","to":"Andere.Serie.S{season}E{episode}","seasonAnchors":{{invalidAnchors}}}]
            """);
        try
        {
            _ = new ReleaseRenameRules(customRulesPath);
            throw new Exception("An invalid set of season anchors was accepted.");
        }
        catch (InvalidDataException)
        {
        }
    }
}
finally
{
    File.Delete(customRulesPath);
}

var unparseable = "<rss><channel>" + privateLink;
var response = await RunSearch(unparseable, "malformed.example");
if (response.Content != unparseable || searchLogger.Messages.Any(message => message.Contains("private-marker")) ||
    !searchLogger.Messages.Any(message => message.Contains("XmlException") && message.Contains("RenameTitlesInContent")))
{
    throw new Exception("The feed fallback or diagnostic logging failed.");
}

const string nativeRelease = "Ab.ins.Beet!.Die.Garten-Soap.S22E10.GERMAN.DOKU.1080p.WEB.x264-enJOY";
var requested = new List<Dictionary<string, Microsoft.Extensions.Primitives.StringValues>>();
var tvResponse = await RunSearchWithQuery(uri =>
{
    var query = QueryHelpers.ParseQuery(uri.Query);
    requested.Add(query);
    if (query["t"] == "search" && query["q"] == "Ab ins Beet Die Garten Soap S2026E10")
    {
        return Feed(("", beetRelease), ("5040", beetRelease.Replace("E10", "E11")),
            ("5040", beetRelease.Replace("Ab.ins.Beet", "Andere.Serie")));
    }

    return query["season"] == "22" ? Feed(("5040", nativeRelease)) : Feed();
}, "season-text.example", "?t=tvsearch&apikey=mock-key&cat=5040&season=22&ep=10&q=Ab+ins+Beet+Die+Garten+Soap&tvdbid=161441");
Check(Titles(XDocument.Parse(tvResponse.Content!)), nativeRelease, correctedBeetRelease);
if (requested[0]["season"] != "22" || requested[0]["tvdbid"] != "161441" ||
    requested.Count(q => q["t"] == "tvsearch" && q["season"] == "2026" && q["ep"] == "10" && !q.ContainsKey("tvdbid")) != 1 ||
    requested.Count(q => q["t"] == "search" && !q.ContainsKey("season") && !q.ContainsKey("ep")) != 1 ||
    requested.Any(q => q["apikey"] != "mock-key" || q["cat"] != "5040"))
{
    throw new Exception("The mapped search lost filters or did not use the correct season.");
}

var structuredResponse = await RunSearchWithQuery(uri =>
{
    var query = QueryHelpers.ParseQuery(uri.Query);
    if (query["t"] == "search")
    {
        throw new Exception("The text fallback must not run when the mapped structured search finds a release.");
    }
    return query["season"] == "2026" ? Feed(("5040", beetRelease)) : Feed();
}, "season-structured.example", "?t=tvsearch&season=22&ep=10&q=Ab+ins+Beet+Die+Garten+Soap");
Check(Titles(XDocument.Parse(structuredResponse.Content!)), correctedBeetRelease);

var unmappedResponse = await RunSearchWithQuery(uri =>
{
    var query = QueryHelpers.ParseQuery(uri.Query);
    if (query["season"] != "22" || query["t"] != "tvsearch")
    {
        throw new Exception("An unmapped series triggered an alternate search.");
    }
    return Feed();
}, "unmapped.example", "?t=tvsearch&season=22&ep=10");
Check(Titles(XDocument.Parse(unmappedResponse.Content!)));
await StatusRegression.Run(clock, statistics);

using var titleFixture = new TitleBackendFixture();
var titleOptions = Options.Create(new GlobalOptions
{
    TitleApiPrimaryHost = "http://backend.example/api/v1",
    UmlautAdaptarrApiHost = "https://legacy.example/api/v1"
});
var titleApi = new TitleApiService(titleFixture, NullLogger<TitleApiService>.Instance, titleOptions);
var titles = await titleApi.FetchGermanTitlesAndAliasesByExternalIdBulkAsync(["161441", "2345", "435047", "161441"]);
if (titles["161441"].germanTitle != "Ab ins Beet! Die Garten-Soap" || titles["2345"].germanTitle != "Legacy title" ||
    titles["435047"] != (null, null) ||
    titleFixture.LegacyBatch != """{"tvdbIds":["2345"]}""")
{
    throw new Exception("Primary lookup or the per-ID bulk fallback failed.");
}
Check(titles["161441"].aliases!, "Ab ins Beet");
var untranslated = await titleApi.FetchGermanTitleAndAliasesByExternalIdAsync("tv", "435047");
if (untranslated != (null, null))
{
    throw new Exception("A confirmed missing translation triggered the single-title fallback.");
}
titleFixture.PrimaryUnavailable = true;
var failing = await titleApi.FetchGermanTitleAndAliasesByExternalIdAsync("tv", "161441");
var coolingDown = await titleApi.FetchGermanTitleAndAliasesByExternalIdAsync("tv", "161441");
if (failing.germanTitle != "Legacy title" || coolingDown.germanTitle != "Legacy title" || titleFixture.PrimaryRequests != 5)
{
    throw new Exception("An unavailable primary backend did not fall back correctly.");
}

var settingsDirectory = Directory.CreateTempSubdirectory("ua-fallback-");
try
{
    titleOptions.Value.SettingsDataDirectory = settingsDirectory.FullName;
    var store = new SettingsStore(rules, titleOptions);
    var service = new TitleApiService(titleFixture, NullLogger<TitleApiService>.Instance, titleOptions, store);
    store.Save(store.Current with { FallbackEnabled = false });
    store.Save(store.Current with { FallbackEnabled = null });
    var reloaded = new SettingsStore(rules, titleOptions);
    titleFixture.PrimaryUnavailable = false;
    var legacyRequests = titleFixture.LegacyRequests;
    var batch = await service.FetchGermanTitlesAndAliasesByExternalIdBulkAsync(["161441", "2345"]);
    var single = await service.FetchGermanTitleAndAliasesByExternalIdAsync("tv", "2345");
    var byName = await service.FetchGermanTitleAndExternalIdAndAliasesByTitle("tv", "Test");
    if (reloaded.Current.FallbackEnabled != false || titleFixture.LegacyRequests != legacyRequests ||
        batch.Count != 1 || batch["161441"].germanTitle != "Ab ins Beet! Die Garten-Soap" ||
        single != (null, null) || byName != (null, null, null))
    {
        throw new Exception("The disabled fallback was used or the primary lookup was lost.");
    }
}
finally
{
    settingsDirectory.Delete(recursive: true);
}

foreach (var type in new[] { "audio", "book" })
{
    var missingAuthor = new SearchItem(901, type + "-missing-author", "Shared Title", "Shared Title",
        null, type, null, "writer") { AuthorMatchVariations = [null!, " ", "..."] };
    cache.CacheSearchItem(missingAuthor);
    if (cache.SearchItemByTitle(type, "Unrelated Author Shared Title") != null)
        throw new Exception($"Invalid {type} author produced a match.");

    var missingTitle = new SearchItem(902, type + "-missing-title", "Unusable Title", "Unusable Title",
        null, type, null, "Specific Writer") { TitleMatchVariations = [null!, " ", "..."] };
    cache.CacheSearchItem(missingTitle);
    if (cache.SearchItemByTitle(type, "Specific Writer Unrelated Title") != null)
        throw new Exception($"Invalid {type} title produced a match.");

    var stable = new SearchItem(903, type + "-stable", "Sample Volume", "Sample Volume",
        null, type, null, "Stable Author");
    cache.CacheSearchItem(stable);
    var workers = Enumerable.Range(0, 4).Select(worker => Task.Run(() =>
    {
        for (var n = 0; n < 350; n++)
        {
            if (worker % 2 == 0)
            {
                var id = $"{type}-{worker}-{n}";
                cache.CacheSearchItem(new SearchItem(n, id, "Other Volume", "Other Volume",
                    null, type, null, $"Other Writer {worker} {n}"));
            }
            else if (!ReferenceEquals(cache.SearchItemByTitle(type, "Stable Author Sample Volume"), stable))
                throw new Exception($"Concurrent {type} lookup lost the known match.");
        }
    }));
    await Task.WhenAll(workers);
}

Console.WriteLine("Passed audio-only, mixed, bidirectional Ab ins Beet, malformed-feed, and title provider regression checks.");

async Task<XDocument> Search(string feed, string domain) => XDocument.Parse((await RunSearch(feed, domain)).Content!);

Task<ContentResult> RunSearch(string feed, string domain) => RunSearchWithQuery(_ => feed, domain);

async Task<ContentResult> RunSearchWithQuery(Func<Uri, string> feed, string domain, string? query = null)
{
    using var factory = new FeedClientFactory(feed);
    var proxy = new ProxyRequestService(factory, NullLogger<ProxyRequestService>.Instance, memory, options);
    var controller = new SearchController(proxy, matcher, rules, new SearchItemLookupService(cache, null!), options, searchLogger)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
    };
    controller.Request.Method = HttpMethods.Get;
    if (query != null)
    {
        controller.Request.QueryString = new QueryString(query);
        return (ContentResult)await controller.TVSearch("_", domain);
    }
    return (ContentResult)await controller.GenericSearch("_", domain);
}

string Feed(params (string category, string title)[] items) =>
    new XElement("rss", new XElement("channel", items.Select(item =>
        new XElement("item", new XElement("category", item.category), new XElement("title", item.title),
            new XElement("link", privateLink))))).ToString();

static IEnumerable<string> Titles(XDocument result) => result.Descendants("title").Select(title => title.Value);

static void Check(IEnumerable<string> actual, params string[] expected)
{
    var titles = actual.ToArray();
    if (!titles.SequenceEqual(expected))
    {
        throw new Exception($"Expected {string.Join(" | ", expected)}, received {string.Join(" | ", titles)}");
    }
}

sealed class FeedClientFactory(Func<Uri, string> feed) : IHttpClientFactory, IDisposable
{
    private readonly HttpClient client = new(new FeedHandler(feed));

    public HttpClient CreateClient(string name) => client;
    public void Dispose() => client.Dispose();

    private sealed class FeedHandler(Func<Uri, string> feed) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(feed(request.RequestUri!)) });
    }
}

sealed class RecordingLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
}

sealed class TitleBackendFixture : HttpMessageHandler, IHttpClientFactory
{
    private int primaryRequests;
    public int PrimaryRequests => Volatile.Read(ref primaryRequests);
    public int LegacyRequests { get; private set; }
    public string? LegacyBatch { get; private set; }
    public bool PrimaryUnavailable { get; set; }

    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        if (uri.Host == "backend.example")
        {
            Interlocked.Increment(ref primaryRequests);
            if (PrimaryUnavailable)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }
            return uri.Query switch
            {
                "?tvdbid=161441" => Json("""{"status":"success","tvdbId":161441,"germanTitle":"Ab ins Beet! Die Garten-Soap","aliases":[{"name":"Ab ins Beet"}]}"""),
                "?tvdbid=435047" => Json("""{"status":"no_translation","tvdbId":435047}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound)
            };
        }

        LegacyRequests++;
        if (request.Method == HttpMethod.Post)
        {
            LegacyBatch = await request.Content!.ReadAsStringAsync(cancellationToken);
            return Json("""{"status":"success","data":[{"tvdbId":2345,"germanTitle":"Legacy title","aliases":[]}]}""");
        }
        return Json("""{"status":"success","germanTitle":"Legacy title","aliases":[]}""");
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
}
