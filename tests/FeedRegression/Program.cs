using System.Net;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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
var matcher = new TitleMatchingService(cache, NullLogger<TitleMatchingService>.Instance, options, rules);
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

Console.WriteLine("Passed audio-only, mixed, Ab ins Beet, and malformed-feed regression checks.");

async Task<XDocument> Search(string feed, string domain) => XDocument.Parse((await RunSearch(feed, domain)).Content!);

async Task<ContentResult> RunSearch(string feed, string domain)
{
    using var factory = new FeedClientFactory(feed);
    var proxy = new ProxyRequestService(factory, NullLogger<ProxyRequestService>.Instance, memory, options);
    var controller = new SearchController(proxy, matcher, null!, options, searchLogger)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
    };
    controller.Request.Method = HttpMethods.Get;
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

sealed class FeedClientFactory(string feed) : IHttpClientFactory, IDisposable
{
    private readonly HttpClient client = new(new FeedHandler(feed));

    public HttpClient CreateClient(string name) => client;
    public void Dispose() => client.Dispose();

    private sealed class FeedHandler(string feed) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(feed) });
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
