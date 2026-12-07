using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The downloads and decodes of other players' pictures in game/ (ProfileImageService) and the movies' Custom images
/// (UgcFileService): the limits themselves are unit tested in Ms2.Ui.Tests (PictureLimitsTests); these checks keep the
/// game side on them.
/// </summary>
public class PictureDownloadSiteTests
{
    static string Read(string file) => File.ReadAllText(Path.Combine(GameDir(), "net", file)).Replace("\r\n", "\n");

    [Test]
    public void EveryRequestHasABodyLimitAndItsOwnThread()
    {
        var svc = Read("ProfileImageService.cs");
        var requests = Regex.Matches(svc, @"new HttpRequest \{[^}]*\}");
        Assert.That(requests, Has.Count.EqualTo(2));
        foreach (Match r in requests)
        {
            Assert.That(r.Value, Does.Contain("BodySizeLimit = "), r.Value);
            Assert.That(r.Value, Does.Contain("UseThreads = true"), r.Value);
        }
        Assert.That(svc, Does.Contain("BodySizeLimit = ProfileImages.MaxDownloadSize"));
    }

    [Test]
    public void ADownloadIsDecodedOffTheMainThreadUnderTheCap()
    {
        var svc = Read("ProfileImageService.cs");
        Assert.That(svc, Does.Not.Contain("Image.LoadFromFile"), "a download is decoded by its header's kind, not its name");
        Assert.That(svc, Does.Contain("Task.Run(() => DecodeOffThread(g))"));
        Assert.That(svc, Does.Contain("lock (EngineCalls.Gate) return EngineCalls.Closed ? null : Decode(bytes);"),
            "the worker builds the image only under the engine gate, before the quit closes it");
        Assert.That(svc, Does.Not.Contain("ContinueWith"), "the main thread takes the image in _Process, no deferred call from a worker");
        Assert.That(svc, Does.Contain("UgcImageInfo.Decodable(bytes, ProfileImages.MaxPictureSide)"));
        Assert.That(svc, Does.Contain("f.Length <= ProfileImages.MaxDownloadSize"));
    }

    [Test]
    public void TheTextureCachesAreBounded()
    {
        foreach (var file in new[] { "ProfileImageService.cs", "UgcFileService.cs" })
        {
            var text = Read(file);
            Assert.That(Regex.IsMatch(text, @"static readonly Dictionary<string, [^>]*ImageTexture"), Is.False, file);
            Assert.That(text, Does.Contain("LruCache<string,"), file);
        }
    }

    [Test]
    public void DecodedImagesAreDisposed()
    {
        foreach (var file in new[] { "ProfileImageService.cs", "UgcFileService.cs" })
        {
            var text = Read(file);
            foreach (Match m in Regex.Matches(text, @"(?<lhs>[^\n]*)Image\.LoadFromFile\("))
                Assert.That(m.Groups["lhs"].Value, Does.Contain("using var"), file + ": " + m.Value.Trim());
            Assert.That(Regex.Matches(text, @"\bDecodable\(").Count, Is.GreaterThan(0), file + ": no header check before the decode");
        }
    }

    [Test]
    public void TheUploadRetryChecksTheServiceIsStillThere()
    {
        var svc = Read("ProfileImageService.cs");
        int timer = svc.IndexOf("CreateTimer(0.5", StringComparison.Ordinal);
        Assert.That(timer, Is.GreaterThan(0));
        int retry = svc.IndexOf("Post(url, body, tries - 1", timer, StringComparison.Ordinal);
        Assert.That(retry, Is.GreaterThan(timer));
        Assert.That(svc[timer..retry], Does.Contain("IsInstanceValid(this)"), "the next try on a freed service");
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Net")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        throw new DirectoryNotFoundException("game/ not found above " + AppContext.BaseDirectory);
    }
}
