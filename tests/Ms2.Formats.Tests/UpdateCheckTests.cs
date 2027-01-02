using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class UpdateCheckTests
{
    [Test]
    public void ParsesPublicRepoOwnerAndNameFromProjectReadme()
    {
        string readme = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "README.md"));
        Assert.That(File.Exists(readme), Is.True, "README.md present in repo root");
        string slug = UpdateCheck.ParseRepoFromReadme(File.ReadAllText(readme));
        Assert.That(slug, Is.Not.Null.And.Contains("/"));
        Assert.That(UpdateCheck.ReleasesApiUrl(slug), Does.StartWith("https://api.github.com/repos/").And.EndWith("/releases?per_page=10"));
    }

    [Test]
    public void ParsesClientPreReleaseAndIgnoresEngineAndDrafts()
    {
        const string json = """
        [
          {"tag_name":"engine-4.8-stable-ms2","draft":false,"prerelease":false,"published_at":"2026-12-15T20:00:00Z","html_url":"https://github.com/org/repo/releases/tag/engine-4.8-stable-ms2"},
          {"tag_name":"satori-10.0","draft":false,"prerelease":false,"published_at":"2026-12-15T21:00:00Z","html_url":"https://github.com/org/repo/releases/tag/satori-10.0"},
          {"tag_name":"client-fffffffff","draft":true,"prerelease":true,"published_at":"2026-12-16T00:00:00Z","html_url":"https://github.com/org/repo/releases/tag/client-fffffffff"},
          {"tag_name":"client-111111111","draft":false,"prerelease":true,"published_at":"2026-12-10T12:00:00Z","html_url":"https://github.com/org/repo/releases/tag/client-111111111"},
          {"tag_name":"client-abcdef123","draft":false,"prerelease":true,"published_at":"2026-12-15T18:00:00Z","html_url":"https://github.com/org/repo/releases/tag/client-abcdef123"}
        ]
        """;
        var latest = UpdateCheck.ParseLatestClientRelease(json);
        Assert.That(latest, Is.Not.Null);
        Assert.That(latest!.Value.Tag, Is.EqualTo("client-abcdef123"));
        Assert.That(latest.Value.Url, Is.EqualTo("https://github.com/org/repo/releases/tag/client-abcdef123"));
    }

    [Test]
    public void RejectsUnsafeReleaseUrlsAndMalformedJson()
    {
        Assert.That(UpdateCheck.ParseLatestClientRelease("not json"), Is.Null);
        Assert.That(UpdateCheck.ParseLatestClientRelease("""[{"tag_name":"client-abcdef123","draft":false,"html_url":"file:///etc/passwd"}]"""), Is.Null);
        Assert.That(UpdateCheck.ParseLatestClientRelease("""[{"tag_name":"client-abcdef123","draft":false,"html_url":"javascript:alert(1)"}]"""), Is.Null);
        Assert.That(UpdateCheck.ParseLatestClientRelease("""[{"tag_name":"client-abcdef123","draft":false,"html_url":"http://github.com/org/repo/releases/tag/client-abcdef123"}]"""), Is.Null, "plaintext http rejected");
        Assert.That(UpdateCheck.ParseLatestClientRelease("""[{"tag_name":"client-abcdef123","draft":false,"html_url":"https://evil.example/org/repo/releases/tag/client-abcdef123"}]"""), Is.Null, "non-github host rejected");
        Assert.That(UpdateCheck.ParseLatestClientRelease("""[{"tag_name":"client-abcdef123","draft":false,"html_url":"https://github.com/other/repo/releases/tag/client-abcdef123"}]""", "org/repo"), Is.Null, "mismatched repo slug rejected");
        Assert.That(UpdateCheck.ParseLatestClientRelease("""[{"tag_name":"client-abcdef123","draft":false,"html_url":"https://github.com/org/repo/issues/1"}]""", "org/repo"), Is.Null, "non-releases path rejected");

        Assert.That(UpdateCheck.IsSafeReleaseUrl("https://github.com/org/repo/releases/tag/client-abcdef123", "org/repo"), Is.True);
        Assert.That(UpdateCheck.IsSafeFeedUrl("https://api.github.com/repos/org/repo/releases?per_page=10", "org/repo"), Is.True);
        Assert.That(UpdateCheck.IsSafeFeedUrl("http://api.github.com/repos/org/repo/releases", "org/repo"), Is.False);
        Assert.That(UpdateCheck.IsSafeFeedUrl("https://evil.example/repos/org/repo/releases", "org/repo"), Is.False);
    }

    /// <summary>Owner and repository are compared whole, after the address is parsed.</summary>
    [TestCase("https://github.com/org/repo/releases/tag/client-a", true)]
    [TestCase("https://github.com/Org/Repo/releases/tag/client-a", true)]
    [TestCase("https://github.com/org/repo2/releases/tag/client-a", false)]
    [TestCase("https://github.com/org/repo-evil/releases/tag/client-a", false)]
    [TestCase("https://github.com/org2/repo/releases/tag/client-a", false)]
    [TestCase("https://github.com/other/org/repo/releases/tag/client-a", false)]
    [TestCase("https://github.com/org/repo/../../evil/repo/releases/tag/client-a", false)]
    [TestCase("https://github.com/org/repo/releases/../../../evil/repo/releases/tag/a", false)]
    [TestCase("https://github.com/org/repo/releases/%2e%2e/%2e%2e/%2e%2e/evil/repo", false)]
    [TestCase("https://github.com/org/repo/releases/%2E%2E%2F..%2Fevil", false)]
    [TestCase("https://github.com/org%2Frepo/x/releases/tag/client-a", false)]
    [TestCase("https://github.com//org/repo/releases/tag/client-a", false)]
    [TestCase("https://github.com/org/repo/releasesx/tag/client-a", false)]
    [TestCase("https://github.com/org/repo", false)]
    [TestCase("https://github.com/", false)]
    [TestCase("https://github.com@evil.example/org/repo/releases/tag/client-a", false)]
    [TestCase("https://user@github.com/org/repo/releases/tag/client-a", false)]
    [TestCase("https://github.com:444/org/repo/releases/tag/client-a", false)]
    [TestCase("https://github.com.evil.example/org/repo/releases/tag/client-a", false)]
    public void AReleasePageIsOneOfExactlyThisRepository(string url, bool safe)
    {
        Assert.That(UpdateCheck.IsSafeReleaseUrl(url, "org/repo"), Is.EqualTo(safe));
        if (!safe) return;
        Assert.That(UpdateCheck.IsSafeReleaseUrl(url, "org"), Is.False, "a name without a repository fits none");
        Assert.That(UpdateCheck.IsSafeReleaseUrl(url, "org/rep"), Is.False);
    }

    [Test]
    public async Task RejectsOversizedResponseBodyAndTamperedCacheUrl()
    {
        string tmpDir = Path.Combine(Path.GetTempPath(), "ms2-update-cap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        string cacheFile = Path.Combine(tmpDir, UpdateCheck.CacheFileName);
        try
        {
            long t0 = new DateTimeOffset(2026, 12, 15, 20, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
            long buildTime = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

            // A body over the cap is silently ignored
            string huge = "[{\"tag_name\":\"client-fedcba987\",\"draft\":false,\"prerelease\":true,\"published_at\":\"2026-12-15T18:00:00Z\",\"html_url\":\"https://github.com/org/repo/releases/tag/client-fedcba987\",\"body\":\""
                + new string('A', UpdateCheck.MaxResponseBytes + 4096) + "\"}]";
            var handler = new FakeHandler { Body = huge };
            using var client = new HttpClient(handler);
            var over = await UpdateCheck.CheckAsync("https://api.github.com/repos/org/repo/releases", cacheFile, "1.0.0+000000000000", buildTime, t0, client, repoSlug: "org/repo");
            Assert.That(over, Is.Null, "oversized response must be rejected silently");

            // Tampered cache with non-GitHub URL is ignored even within TTL
            UpdateCheck.SaveCache(cacheFile, new UpdateCache(t0, "client-fedcba987", "https://evil.example/stealer", "2026-12-15T18:00:00Z"));
            var tampered = await UpdateCheck.CheckAsync("https://api.github.com/repos/org/repo/releases", cacheFile, "1.0.0+000000000000", buildTime, t0 + 60, client, repoSlug: "org/repo");
            Assert.That(tampered, Is.Null, "tampered non-GitHub cached URL must be rejected");
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
        }
    }

    [Test]
    public void ComparesReleasesByCommitAndByNumber()
    {
        var clientRel = new UpdateNotice("client-abcdef123", "https://github.com/org/repo/releases/tag/client-abcdef123", "2026-12-15T18:00:00Z");
        long olderCommit = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        long newerCommit = new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

        // Same commit (with or without -dirty) is never newer
        Assert.That(UpdateCheck.IsNewer(clientRel, "1.0.0+abcdef123456", olderCommit), Is.False);
        Assert.That(UpdateCheck.IsNewer(clientRel, "1.0.0+abcdef123456-dirty", olderCommit), Is.False);
        // Older local build sees the newer pre-release
        Assert.That(UpdateCheck.IsNewer(clientRel, "1.0.0+000000000000", olderCommit), Is.True);
        // Newer local build does not nag for an older release
        Assert.That(UpdateCheck.IsNewer(clientRel, "1.0.0+999999999999", newerCommit), Is.False);

        // a release by its number: the number first, then the times
        UpdateNotice At(string tag, string time = "2026-12-15T18:00:00Z") => new(tag, "https://github.com/org/repo/releases/tag/" + tag, time);
        Assert.That(UpdateCheck.IsNewer(At("version-0.827"), "0.826+000000000000", olderCommit), Is.True);
        Assert.That(UpdateCheck.IsNewer(At("version-0.1000"), "0.999+000000000000", olderCommit), Is.True);
        Assert.That(UpdateCheck.IsNewer(At("version-1.0"), "0.1000+000000000000", olderCommit), Is.True);
        // a lower number is none, whatever its time says
        Assert.That(UpdateCheck.IsNewer(At("version-0.826"), "0.827+000000000000", olderCommit), Is.False);
        Assert.That(UpdateCheck.IsNewer(At("version-0.999"), "1.0+000000000000", olderCommit), Is.False);
        // a source build behind the release of its number is told, one ahead of it is not
        Assert.That(UpdateCheck.IsNewer(At("version-0.826"), "0.826+000000000000", olderCommit), Is.True);
        Assert.That(UpdateCheck.IsNewer(At("version-0.826"), "0.826+999999999999", newerCommit), Is.False);
        // the release a game was made as: its tag does not say the commit, the feed gives that commit's own time
        Assert.That(UpdateCheck.IsNewer(At("version-0.826") with { CommitUnix = newerCommit }, "0.826+999999999999", newerCommit), Is.False);
        // the kept release by commit is older than any game with a number after it
        Assert.That(UpdateCheck.IsNewer(clientRel, "0.827+999999999999", newerCommit), Is.False);
        // a game without a known commit time goes by the number
        Assert.That(UpdateCheck.IsNewer(At("version-0.827"), "0.826", 0), Is.True);
        Assert.That(UpdateCheck.IsNewer(At("version-0.826"), "0.827", 0), Is.False);
    }

    /// <summary>A game from before the numbers, one that is the kept release by commit, and one with a number, each before the releases that are out: the
    /// first two are told of the number, the last is not told of the kept release, in whatever order the page lists them.</summary>
    [Test]
    public void AGameFromBeforeTheNumbersSeesThemAndNotTheOtherWayRound()
    {
        static string One(string tag, string time) => JsonSerializer.Serialize(new { tag_name = tag, html_url = "https://github.com/o/r/releases/tag/" + tag, created_at = time, published_at = time });
        static long Unix(int day) => new DateTimeOffset(2026, 12, day, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        string kept = One("client-bbbbbbbbb", "2026-12-12T00:00:00Z"), number = One("version-0.829", "2026-12-14T00:00:00Z");
        foreach (string feed in new[] { $"[{kept},{number}]", $"[{number},{kept}]" })
        {
            var latest = UpdateCheck.ParseLatestClientRelease(feed, "o/r")!.Value;
            Assert.That(latest.Tag, Is.EqualTo("version-0.829"));
            Assert.That(UpdateCheck.IsNewer(latest, "1.0.0+aaaaaaaaa", Unix(10), "o/r"), Is.True, "before the numbers");
            Assert.That(UpdateCheck.IsNewer(latest, "1.0.0+aaaaaaaaa", 0, "o/r"), Is.True, "before the numbers, its time not known");
            Assert.That(UpdateCheck.IsNewer(latest, "0.827+bbbbbbbbb", Unix(12), "o/r"), Is.True, "the kept release");
            Assert.That(UpdateCheck.IsNewer(latest, "0.829+ccccccccc", Unix(14), "o/r"), Is.False, "itself");
        }
        var alone = UpdateCheck.ParseLatestClientRelease($"[{kept}]", "o/r")!.Value;
        Assert.That(UpdateCheck.IsNewer(alone, "1.0.0+aaaaaaaaa", Unix(10), "o/r"), Is.True);
        Assert.That(UpdateCheck.IsNewer(alone, "1.0.0+aaaaaaaaa", 0, "o/r"), Is.True);
        Assert.That(UpdateCheck.IsNewer(alone, "1.0.0+aaaaaaaaa", Unix(13), "o/r"), Is.False, "a source build without a number goes by the times");
        foreach (int day in new[] { 13, 12, 10 })
            Assert.That(UpdateCheck.IsNewer(alone, "0.828+ccccccccc", Unix(day), "o/r"), Is.False, "a number, committed on day " + day);
        Assert.That(UpdateCheck.IsNewer(alone, "0.828+ccccccccc", 0, "o/r"), Is.False, "a number, its time not known");

        // one without a number that was committed later does not hide the one with a number
        string late = One("client-ddddddddd", "2026-12-20T00:00:00Z");
        foreach (string feed in new[] { $"[{late},{number}]", $"[{number},{late}]" })
        {
            var latest = UpdateCheck.ParseLatestClientRelease(feed, "o/r")!.Value;
            Assert.That(latest.Tag, Is.EqualTo("version-0.829"));
            Assert.That(UpdateCheck.IsNewer(latest, "0.828+ccccccccc", Unix(13), "o/r"), Is.True);
        }
    }

    sealed class FakeHandler : HttpMessageHandler
    {
        public int Calls;
        public string LastUserAgent;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public string Body = "[]";
        public Exception ThrowError;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastUserAgent = request.Headers.UserAgent.ToString();
            if (ThrowError != null) throw ThrowError;
            return Task.FromResult(new HttpResponseMessage(Status)
            {
                Content = new StringContent(Body, Encoding.UTF8, "application/json"),
            });
        }
    }

    [Test]
    public async Task DailyCacheRateLimitAndOfflineAreHandledSilently()
    {
        string tmpDir = Path.Combine(Path.GetTempPath(), "ms2-update-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        string cacheFile = Path.Combine(tmpDir, UpdateCheck.CacheFileName);
        try
        {
            const string feedJson = """[{"tag_name":"client-fedcba987","draft":false,"prerelease":true,"published_at":"2026-12-15T18:00:00Z","html_url":"https://github.com/org/repo/releases/tag/client-fedcba987"}]""";
            var handler = new FakeHandler { Body = feedJson };
            using var client = new HttpClient(handler);
            long t0 = new DateTimeOffset(2026, 12, 15, 20, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
            long buildTime = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

            // First check fetches once with generic User-Agent and caches result
            var first = await UpdateCheck.CheckAsync("https://api.github.com/repos/org/repo/releases", cacheFile, "1.0.0+000000000000", buildTime, t0, client);
            Assert.That(first, Is.Not.Null);
            Assert.That(first!.Value.Tag, Is.EqualTo("client-fedcba987"));
            Assert.That(handler.Calls, Is.EqualTo(1));
            Assert.That(handler.LastUserAgent, Is.EqualTo(UpdateCheck.UserAgent));

            // Second check within 24 hours uses cache (no HTTP request)
            var cached = await UpdateCheck.CheckAsync("https://api.github.com/repos/org/repo/releases", cacheFile, "1.0.0+000000000000", buildTime, t0 + 3600, client);
            Assert.That(cached, Is.EqualTo(first));
            Assert.That(handler.Calls, Is.EqualTo(1));

            // After 24 hours, fetches again
            var refreshed = await UpdateCheck.CheckAsync("https://api.github.com/repos/org/repo/releases", cacheFile, "1.0.0+000000000000", buildTime, t0 + UpdateCheck.CacheTtlSeconds, client);
            Assert.That(refreshed, Is.EqualTo(first));
            Assert.That(handler.Calls, Is.EqualTo(2));

            // Rate limited (403) is silent and records cache so it does not hammer the API
            File.Delete(cacheFile);
            handler.Status = HttpStatusCode.Forbidden;
            var rl = await UpdateCheck.CheckAsync("https://api.github.com/repos/org/repo/releases", cacheFile, "1.0.0+000000000000", buildTime, t0, client);
            Assert.That(rl, Is.Null);
            Assert.That(File.Exists(cacheFile), Is.True);

            // Offline (HttpRequestException) is silent and does not throw
            File.Delete(cacheFile);
            handler.ThrowError = new HttpRequestException("offline");
            var offline = await UpdateCheck.CheckAsync("https://api.github.com/repos/org/repo/releases", cacheFile, "1.0.0+000000000000", buildTime, t0, client);
            Assert.That(offline, Is.Null);
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
        }
    }

    /// <summary>A releases feed as the API pages it: newest first, <c>per_page</c> releases from <c>page</c>.</summary>
    sealed class PagedFeed : HttpMessageHandler
    {
        public readonly List<string> Tags = new();
        public readonly List<string> Asked = new();
        /// <summary>The status of a page (from 1); null is OK.</summary>
        public Func<int, HttpStatusCode?> StatusOf = _ => null;
        /// <summary>Releases left out of their page, which is so many shorter.</summary>
        public readonly HashSet<string> Withheld = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.PathAndQuery);
            var query = request.RequestUri.Query.TrimStart('?').Split('&').Select(p => p.Split('=')).ToDictionary(p => p[0], p => int.Parse(p[1]));
            int per = query["per_page"], page = query.GetValueOrDefault("page", 1);
            if (StatusOf(page) is { } status) return Task.FromResult(new HttpResponseMessage(status));
            var newest = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
            var items = Tags.Select((tag, i) => (tag, json: $"{{\"tag_name\":\"{tag}\",\"draft\":false,\"published_at\":\"{newest.AddHours(-i):yyyy-MM-ddTHH:mm:ssZ}\","
                + $"\"html_url\":\"https://github.com/org/repo/releases/tag/{tag}\"}}")).Skip((page - 1) * per).Take(per).Where(r => !Withheld.Contains(r.tag)).Select(r => r.json);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[" + string.Join(",", items) + "]", Encoding.UTF8, "application/json"),
            });
        }
    }

    [TestCase(0, 1)]
    [TestCase(9, 1)]
    [TestCase(10, 2)]
    [TestCase(37, 4)]
    public async Task NewestClientReleaseIsFoundBehindEngineReleases(int engineReleases, int requests)
    {
        var feed = new PagedFeed();
        for (int i = 0; i < engineReleases; i++) feed.Tags.Add($"engine-4.8-ms2.{engineReleases - i}");
        feed.Tags.Add("client-abcdef123");
        for (int i = 0; i < 25; i++) feed.Tags.Add($"client-{i:x9}");
        using var client = new HttpClient(feed);
        var (latest, ok) = await UpdateCheck.FetchAsync(UpdateCheck.ReleasesApiUrl("org/repo"), client, "org/repo");
        Assert.That(latest?.Tag, Is.EqualTo("client-abcdef123"));
        Assert.That(ok, Is.True);
        Assert.That(feed.Asked, Has.Count.EqualTo(requests), string.Join(" ", feed.Asked));
    }

    [Test]
    public async Task AShortPageDoesNotEndTheSearch()
    {
        var feed = new PagedFeed();
        for (int i = 0; i < UpdateCheck.ReleasesPerPage; i++) feed.Tags.Add($"engine-{i}");
        feed.Tags.Add("client-abcdef123");
        feed.Withheld.Add("engine-3");
        using var client = new HttpClient(feed);
        var (latest, ok) = await UpdateCheck.FetchAsync(UpdateCheck.ReleasesApiUrl("org/repo"), client, "org/repo");
        Assert.That(latest?.Tag, Is.EqualTo("client-abcdef123"));
        Assert.That(ok, Is.True);
        Assert.That(feed.Asked, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task FeedWithoutClientReleasesEndsTheCheck()
    {
        var feed = new PagedFeed();
        using var client = new HttpClient(feed);
        string url = UpdateCheck.ReleasesApiUrl("org/repo");
        // the feed ends at its first empty page
        for (int i = 0; i < 12; i++) feed.Tags.Add($"engine-{i}");
        Assert.That(await UpdateCheck.FetchAsync(url, client, "org/repo"), Is.EqualTo(((UpdateNotice?)null, true)));
        Assert.That(feed.Asked, Has.Count.EqualTo(3));
        // a feed that goes on: a bounded number of requests
        for (int i = 0; i < 500; i++) feed.Tags.Add($"satori-{i}");
        feed.Asked.Clear();
        Assert.That(await UpdateCheck.FetchAsync(url, client, "org/repo"), Is.EqualTo(((UpdateNotice?)null, true)));
        Assert.That(feed.Asked, Has.Count.EqualTo(UpdateCheck.MaxPages));
        // a later page rate limited is recorded like a first one, one that fails is asked again at the next start
        feed.StatusOf = page => page == 2 ? HttpStatusCode.Forbidden : null;
        Assert.That(await UpdateCheck.FetchAsync(url, client, "org/repo"), Is.EqualTo(((UpdateNotice?)null, true)));
        feed.StatusOf = page => page == 2 ? HttpStatusCode.BadGateway : null;
        Assert.That(await UpdateCheck.FetchAsync(url, client, "org/repo"), Is.EqualTo(((UpdateNotice?)null, false)));
    }

    /// <summary>A build of an older commit that is published after a newer one (GitHub's created_at is the commit's time).</summary>
    [Test]
    public void AnOlderCommitPublishedLaterIsNotNewer()
    {
        static string One(string sha, string commit, string published) => JsonSerializer.Serialize(new { tag_name = "client-" + sha, html_url = "https://github.com/o/r/releases/tag/client-" + sha, created_at = commit, published_at = published });
        string old = One("aaaaaaaaa", "2026-12-10T00:00:00Z", "2026-12-20T00:00:00Z"), now = One("bbbbbbbbb", "2026-12-12T00:00:00Z", "2026-12-12T02:00:00Z");
        long mine = new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        foreach (string feed in new[] { $"[{old},{now}]", $"[{now},{old}]" })
            Assert.That(UpdateCheck.ParseLatestClientRelease(feed, "o/r")?.Tag, Is.EqualTo("client-bbbbbbbbb"));
        var late = UpdateCheck.ParseLatestClientRelease($"[{old}]", "o/r")!.Value;
        Assert.That(UpdateCheck.IsNewer(late, "1.0.0+ccccccccc", mine, "o/r"), Is.False);
        Assert.That(UpdateCheck.IsNewer(late, "1.0.0+ccccccccc", mine - 3 * 86400, "o/r"), Is.True);

        string path = Path.Combine(Path.GetTempPath(), "ms2-older-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            UpdateCheck.SaveCache(path, new UpdateCache(5, late.Tag, late.Url, late.PublishedAt, "", late.CommitUnix));
            Assert.That(UpdateCheck.LoadCache(path)?.LatestCommitUnix, Is.EqualTo(late.CommitUnix));
        }
        finally { File.Delete(path); }
    }

    /// <summary>The game offers to fetch only a release that has the signed text; also when the answer comes from the day's cache.</summary>
    [Test]
    public void ASignedReleaseIsToldFromOneThatIsNot()
    {
        static string One(string assets) => $$"""[{"tag_name":"client-bbbbbbbbb","html_url":"https://github.com/o/r/releases/tag/client-bbbbbbbbb","created_at":"2026-12-12T00:00:00Z","assets":{{assets}}}]""";
        foreach (string none in new[] { "[]", "null", "7", "[null,\"MS2Godot-update.txt\"]", """[{"name":"SHA256SUMS.txt","state":"uploaded"}]""", """[{"name":"MS2Godot-update.txt","state":"starter"}]""", """[{"name":"MS2Godot-update.txt"}]""", """[{"name":7}]""" })
            Assert.That(UpdateCheck.ParseLatestClientRelease(One(none), "o/r"), Is.Not.Null.And.Property("Signed").False, none);
        var signed = UpdateCheck.ParseLatestClientRelease(One("""[{"name":"SHA256SUMS.txt","state":"uploaded"},{"name":"MS2Godot-update.txt","state":"uploaded"}]"""), "o/r")!.Value;
        Assert.That(signed.Signed, Is.True);
        // files a game does not know change nothing: the tool for server data
        var more = UpdateCheck.ParseLatestClientRelease(One("""[{"name":"server-data-0.826-linux-x86_64.tar.xz","state":"uploaded"},{"name":"SHA256SUMS.txt","state":"uploaded"},{"name":"MS2Godot-update.txt","state":"uploaded"},{"name":"server-data-0.826-windows-x86_64.zip","state":"uploaded"}]"""), "o/r")!.Value;
        Assert.That(more, Is.EqualTo(signed));

        string path = Path.Combine(Path.GetTempPath(), "ms2-signed-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            foreach (bool yes in new[] { true, false })
            {
                UpdateCheck.SaveCache(path, new UpdateCache(5, signed.Tag, signed.Url, "", "", signed.CommitUnix, yes));
                Assert.That(UpdateCheck.LoadCache(path)?.LatestSigned, Is.EqualTo(yes));
            }
            File.WriteAllText(path, """{"checked_unix":5,"tag":"client-bbbbbbbbb"}""");
            Assert.That(UpdateCheck.LoadCache(path)?.LatestSigned, Is.False);
        }
        finally { File.Delete(path); }
    }

    /// <summary>The most a release has: 100 changes, the players' notes, seven files with GitHub's own words about each.</summary>
    [Test]
    public async Task APageOfTheLongestReleasesIsRead()
    {
        string One(int i) => JsonSerializer.Serialize(new
        {
            tag_name = $"client-{i:x9}", html_url = $"https://github.com/org/repo/releases/tag/client-{i:x9}", published_at = $"2026-12-{10 + i}T18:00:00Z",
            body = new string('x', 15_000) + "\n<!-- whats-new\n" + new string('n', 7_000) + "\n-->", assets = new string('a', 13_000),
        });
        string page = "[" + string.Join(",", Enumerable.Range(0, UpdateCheck.ReleasesPerPage).Select(One)) + "]";
        Assert.That(page.Length, Is.GreaterThan(340_000));
        using var client = new HttpClient(new FakeHandler { Body = page });
        var (latest, _) = await UpdateCheck.FetchAsync(UpdateCheck.ReleasesApiUrl("org/repo"), client, "org/repo");
        Assert.That(latest?.Tag, Is.EqualTo("client-000000009"));
        Assert.That(latest?.Notes, Has.Length.EqualTo(7_000));
    }

    [Test]
    public void NotesComeHiddenInTheReleaseText()
    {
        const string notes = "[2026-03-01] 3 March\nen: third\nko: c";
        Assert.That(UpdateCheck.NotesIn("Text\n\n<!-- whats-new\n" + notes + "\n-->\n"), Is.EqualTo(notes));
        Assert.That(UpdateCheck.NotesIn("Text\r\n<!-- whats-new\r\n" + notes.Replace("\n", "\r\n") + "\r\n-->\r\n"), Is.EqualTo(notes));
        foreach (string none in new[] { null, "", "Text", "<!-- whats-new\nno end", "<!-- whats-new\n" + new string('x', 13 * 1024) + "\n-->" })
            Assert.That(UpdateCheck.NotesIn(none), Is.Empty);

        string json = "[" + JsonSerializer.Serialize(new { tag_name = "client-abc1234", html_url = "https://github.com/o/r/releases/tag/client-abc1234", published_at = "2026-03-01T00:00:00Z",
            body = "Text\n<!-- whats-new\n" + notes + "\n-->" }) + "]";
        var found = UpdateCheck.ParseLatestClientRelease(json, "o/r");
        Assert.That(found?.Notes, Is.EqualTo(notes));

        string path = Path.Combine(Path.GetTempPath(), "ms2-notes-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            UpdateCheck.SaveCache(path, new UpdateCache(5, "client-abc1234", found!.Value.Url, "", notes));
            Assert.That(UpdateCheck.LoadCache(path)?.LatestNotes, Is.EqualTo(notes));
        }
        finally { File.Delete(path); }
    }

    [Test]
    public void ExperimentalOptionPageDefaultsUpdateCheckOff()
    {
        Assert.That(ExperimentalOptionPage.DefaultOf("update_check"), Is.False);
    }
}
