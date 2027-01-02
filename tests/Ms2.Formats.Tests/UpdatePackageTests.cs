using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Ms2.Formats.Update;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>What comes from outside for an update: names, archives, sums, redirects.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class UpdatePackageTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("ms2-package-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    static string Sum(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    static string Line(string name, string text, string mode = "-") => $"file {Sum(Encoding.UTF8.GetBytes(text))} {Encoding.UTF8.GetByteCount(text)} {mode} {name}\n";

    [TestCase("a.dll"), TestCase("data_MS2Godot_linuxbsd_x86_64/System.Linq.dll"), TestCase("nifxml/LICENSE"), TestCase("d/pt-BR/x y.dll"), TestCase("consoles/com10.txt")]
    public void PlainNamesPass(string name) => Assert.IsNull(PackageNames.Problem(name));

    [TestCase(""), TestCase("/etc/passwd"), TestCase("../a"), TestCase("a/../../b"), TestCase("a/./b"), TestCase("a//b"), TestCase("a/"), TestCase("C:/a"), TestCase("C:a"),
     TestCase("a\\b"), TestCase("..\\a"), TestCase("a:stream"), TestCase("nul"), TestCase("NUL.txt"), TestCase("a/con"), TestCase("a/Com1.dll"), TestCase("lpt9.a.b"), TestCase("a. "),
     TestCase("a."), TestCase("a "), TestCase(" a"), TestCase("a\nb"), TestCase("\u00e4"), TestCase("a?"), TestCase("DATA~1/x"), TestCase("Data/Xml.m2d"), TestCase("data/x"), TestCase("DENOISER/x"),
     TestCase(".ms2-update/new/x"), TestCase("a/b/c/d/e/f/g/h/i/j/k")]
    public void OtherNamesDoNot(string name)
    {
        Assert.IsNotNull(PackageNames.Problem(name));
        Assert.Throws<InvalidDataException>(() => PackageNames.In(root, name));
    }

    [Test]
    public void AListReadsInFullOrNotAtAll()
    {
        string good = "# head\ntag client-0123abcde\nrepository a/b\n" + Line("x/a.dll", "1") + Line("b", "22", "x");
        var list = PackageList.Parse(good.Replace("\n", "\r\n"));
        Assert.AreEqual(("client-0123abcde", "a/b", 2, 3L), (list.Tag, list.Repository, list.Files.Count, list.Bytes));
        Assert.AreEqual((0L, 77L), (list.Time, PackageList.Parse(good + "time 77\n").Time));
        Assert.IsTrue(list.TryGet("X/A.dll", out _));
        CollectionAssert.AreEquivalent(new[] { "b", PackageList.FileName, "x" }, list.Top);
        foreach (string more in new[] { "junk\n", Line("X/A.DLL", "1"), Line("x", "1"), Line("../a", "1"), Line("x/a.dll/c", "1"), "tag client-0123abcdf\n", "time 0\n", "time x\n", "time 5\ntime 6\n", Line(PackageList.FileName, "1"),
            $"file {new string('A', 64)} 1 - c\n", $"file {new string('a', 64)} -1 - c\n", $"file {new string('a', 64)} {long.MaxValue} - c\n", $"file {new string('a', 64)} 1 l c\n" })
            Assert.IsTrue(PackageList.Parse(good + more) == null, more);
        Assert.IsNull(PackageList.Parse(""));
        Assert.IsNull(PackageList.Parse("tag client-0123abcde\n"));
        Assert.IsNull(PackageList.Parse(Line("b", "22")));
    }

    string Zip(params (string Name, string Text)[] entries)
    {
        string path = Path.Combine(root, Guid.NewGuid() + ".zip");
        using var z = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            var e = z.CreateEntry(name);
            if (text == "->") e.ExternalAttributes = unchecked((int)0xA1FF0000);
            using var s = e.Open();
            s.Write(Encoding.UTF8.GetBytes(text));
        }
        return path;
    }

    string Into() => Path.Combine(root, "into" + Guid.NewGuid());

    static readonly string List = "tag client-0123abcde\n" + Line("a.dll", "one") + Line("sub/b", "two", "x");

    [Test]
    public void AZipOfOursUnpacks()
    {
        string into = Into();
        var list = PackageArchive.Unpack(Zip(("P/", ""), ("P/a.dll", "one"), ("P/sub/", ""), ("P/sub/b", "two"), ("P/" + PackageList.FileName, List)), into);
        Assert.AreEqual("client-0123abcde", list.Tag);
        Assert.AreEqual("two", File.ReadAllText(Path.Combine(into, "sub", "b")));
        if (!OperatingSystem.IsWindows()) Assert.IsTrue((File.GetUnixFileMode(Path.Combine(into, "sub", "b")) & UnixFileMode.UserExecute) != 0);
    }

    [TestCase("P/../../x"), TestCase("../x"), TestCase("/x"), TestCase("Q/x"), TestCase("x"), TestCase("P/nul"), TestCase("P/c:x"), TestCase("P/A.DLL"), TestCase("P/..\\x"), TestCase("P/Data/x"), TestCase("P/extra")]
    public void AZipWithAnythingElseDoesNot(string name)
    {
        string into = Into();
        Assert.Throws<InvalidDataException>(() => PackageArchive.Unpack(Zip(("P/a.dll", "one"), ("P/sub/b", "two"), ("P/" + PackageList.FileName, List), (name, "x")), into));
        foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".zip"))) StringAssert.StartsWith(into, f);
    }

    [Test]
    public void ALinkAChangedFileAMissingOneAndNoListAreRefused()
    {
        var list = ("P/" + PackageList.FileName, List);
        Assert.Throws<InvalidDataException>(() => PackageArchive.Unpack(Zip(("P/a.dll", "one"), ("P/sub/b", "->"), list), Into()));
        Assert.Throws<InvalidDataException>(() => PackageArchive.Unpack(Zip(("P/a.dll", "eno"), ("P/sub/b", "two"), list), Into()));
        Assert.Throws<InvalidDataException>(() => PackageArchive.Unpack(Zip(("P/a.dll", "one"), list), Into()));
        Assert.Throws<InvalidDataException>(() => PackageArchive.Unpack(Zip(("P/a.dll", "one"), ("P/sub/b", "two")), Into()));
    }

    string TarXz(Action<TarWriter> fill)
    {
        string tar = Path.Combine(root, Guid.NewGuid() + ".tar");
        using (var w = new TarWriter(File.Create(tar), TarEntryFormat.Pax)) fill(w);
        using var p = Process.Start(PackageArchive.FindXz(), ["-0", tar]);
        p.WaitForExit();
        return tar + ".xz";
    }

    static void Add(TarWriter w, string name, string text, TarEntryType type = TarEntryType.RegularFile, string link = null)
    {
        var e = new PaxTarEntry(type, name);
        if (link != null) e.LinkName = link; else if (type == TarEntryType.RegularFile) e.DataStream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        w.WriteEntry(e);
    }

    [Test]
    public void ATarOfOursUnpacksAndLinksAreRefused()
    {
        if (OperatingSystem.IsWindows() || PackageArchive.FindXz() == null) return;
        void Ours(TarWriter w) { Add(w, "P/a.dll", "one"); Add(w, "P/sub/b", "two"); Add(w, "P/" + PackageList.FileName, List); }
        string into = Into();
        Assert.AreEqual(2, PackageArchive.Unpack(TarXz(Ours), into).Files.Count);
        Assert.AreEqual("one", File.ReadAllText(Path.Combine(into, "a.dll")));
        foreach (var type in new[] { TarEntryType.SymbolicLink, TarEntryType.HardLink })
            Assert.Throws<InvalidDataException>(() => PackageArchive.Unpack(TarXz(w => { Ours(w); Add(w, "P/l", null, type, "/etc/passwd"); }), Into()));
        Assert.Throws<InvalidDataException>(() => PackageArchive.Unpack(TarXz(w => { Ours(w); Add(w, "P/../../y", "x"); }), Into()));
        string whole = TarXz(Ours), half = Path.Combine(root, "half.tar.xz");
        File.WriteAllBytes(half, File.ReadAllBytes(whole)[..^40]);
        Assert.Catch<Exception>(() => PackageArchive.Unpack(half, Into()));
        Assert.Catch<OperationCanceledException>(() => PackageArchive.Unpack(whole, Into(), stop: new CancellationToken(true)));
    }

    // ---- the download

    const string Repo = "someone/game", Tag = "client-0123abcde", Name = "MS2Godot-0123abcde-linux-x86_64.tar.xz";
    static readonly byte[] Archive = Encoding.UTF8.GetBytes("the archive");

    sealed class Net(Func<Uri, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Asked = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken stop) { Asked.Add(ask); return Task.FromResult(answer(ask.RequestUri)); }
    }

    static HttpResponseMessage Ok(byte[] b) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(b) };
    static HttpResponseMessage To(string at) { var r = new HttpResponseMessage(HttpStatusCode.Found); r.Headers.TryAddWithoutValidation("Location", at); return r; }
    static Func<Uri, HttpResponseMessage> GitHub(string onward = "https://release-assets.githubusercontent.com/x?sig=1", byte[] signed = null, byte[] archive = null) => at =>
        at.Host != "github.com" ? Ok(archive ?? Archive) : at.AbsolutePath.EndsWith(SignedUpdate.AssetName) ? Ok(signed ?? Signed()) : To(onward);

    static readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    static byte[] Signed(ECDsa key = null, string name = Name, long size = 11) =>
        SignedUpdateTests.Sign($"{SignedUpdate.Head}\nrepository {Repo}\ntag {Tag}\ncommit 0123abcde0123456789012345678901234567890\ntime 2000\nfile {Sum(Archive)} {size} {name}\n", key ?? Key);

    Net asked;
    async Task<(string Path, Net Net)> Fetch(Func<Uri, HttpResponseMessage> answer)
    {
        var net = new Net(answer);
        string path = Path.Combine(root, "got");
        asked = net;
        var from = new UpdateDownload(new HttpClient(net), Repo);
        await from.FetchAsync(await from.AskAsync(Tag, [Key.ExportSubjectPublicKeyInfoPem()], 1000, Ms2.Formats.Update.ReleaseName.None, default), Name, path, null, default);
        return (path, net);
    }

    [Test]
    public async Task TheArchiveComesFromTheReleaseAndTellsNothing()
    {
        var (path, net) = await Fetch(GitHub());
        Assert.AreEqual(Archive, File.ReadAllBytes(path));
        CollectionAssert.AreEqual(new[] { $"https://github.com/{Repo}/releases/download/{Tag}/MS2Godot-update.txt", $"https://github.com/{Repo}/releases/download/{Tag}/{Name}", "https://release-assets.githubusercontent.com/x?sig=1" }, net.Asked.Select(a => a.RequestUri.ToString()));
        foreach (var a in net.Asked)
        {
            CollectionAssert.AreEqual(new[] { "User-Agent" }, a.Headers.Select(h => h.Key));
            Assert.AreEqual(Options.UpdateCheck.UserAgent, a.Headers.UserAgent.ToString());
        }
    }

    [TestCase("https://evil.example/x"), TestCase("http://github.com/x"), TestCase("https://github.com.evil.example/x"), TestCase("https://github.com:444/x"), TestCase("https://me@github.com/x"), TestCase("file:///etc/passwd"), TestCase("http://127.0.0.1/x"), TestCase("https://github.com/again")]
    public void ARedirectElsewhereIsRefused(string onward)
    {
        Assert.ThrowsAsync<InvalidDataException>(() => Fetch(GitHub(onward)));
        Assert.IsFalse(File.Exists(Path.Combine(root, "got")));
    }

    /// <summary>The archive is not asked for before the signed text is found right.</summary>
    [Test]
    public void NothingIsDownloadedWithoutARightSignature()
    {
        using var foreign = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        foreach (var text in new[] { Signed(foreign), Signed()[..100], [], new byte[100_000], Encoding.ASCII.GetBytes($"{Sum(Archive)}  {Name}\n") })
        {
            Assert.ThrowsAsync<UnsignedUpdateException>(() => Fetch(GitHub(signed: text)));
            Assert.AreEqual(1, asked.Asked.Count);
        }
        Assert.ThrowsAsync<UnsignedUpdateException>(() => Fetch(GitHub(signed: Signed(name: "MS2Godot-0123abcde-windows-x86_64.zip"))));
        Assert.AreEqual(1, asked.Asked.Count);
        Assert.ThrowsAsync<HttpRequestException>(() => Fetch(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        Assert.AreEqual(1, asked.Asked.Count);
        Assert.IsFalse(File.Exists(Path.Combine(root, "got")));
    }

    [Test]
    public void AnArchiveThatIsNotTheSignedOneIsRefused()
    {
        Assert.ThrowsAsync<InvalidDataException>(() => Fetch(GitHub(archive: Encoding.UTF8.GetBytes("the archivf"))));
        Assert.ThrowsAsync<InvalidDataException>(() => Fetch(GitHub(archive: Encoding.UTF8.GetBytes("the archive and more"))));
        Assert.ThrowsAsync<InvalidDataException>(() => Fetch(GitHub(archive: Encoding.UTF8.GetBytes("the arch"))));
        Assert.IsFalse(File.Exists(Path.Combine(root, "got")));
    }

    [Test]
    public void TheArchiveIsNamedByTheTag()
    {
        Assert.AreEqual(Name, UpdateDownload.ArchiveName(Tag, false));
        Assert.AreEqual("MS2Godot-0123abcde-windows-x86_64.zip", UpdateDownload.ArchiveName(Tag, true));
        Assert.AreEqual("MS2Godot-0.826-linux-x86_64.tar.xz", UpdateDownload.ArchiveName("version-0.826", false));
        Assert.AreEqual("MS2Godot-1.0-windows-x86_64.zip", UpdateDownload.ArchiveName("version-1.0", true));
        Assert.IsNull(UpdateDownload.ArchiveName("version-0.0826", false));
        Assert.IsNull(UpdateDownload.ArchiveName("engine-4.8-stable-ms19", false));
        Assert.IsNull(UpdateDownload.ArchiveName("client-../../x", false));
    }

    [Test]
    public void AStartInItsPlaceKeepsTheArgumentsButNoSecret()
    {
        string[] own = ["--rendering-driver", "vulkan", "--", "--ip", "127.0.0.1", "--port=20001", "--ticket", "-abc", "--Password=x", "--token", "t", "--server-start", "--pw", "p", "--last"];
        Assert.That(UpdateArguments.Kept(own), Is.EqualTo(new[] { "--rendering-driver", "vulkan", "--", "--ip", "127.0.0.1", "--port=20001", "--last" }));
        Assert.That(UpdateArguments.HasOnce(own), Is.True);
        Assert.That(UpdateArguments.HasOnce(["--ip", "ticket", "--ticketed"]), Is.False);
    }

    [Test]
    public void TheEnginesOwnArgumentsAreThoseItNamesToNobody()
    {
        string[] own = ["--rendering-driver", "d3d12", "1234", "--ip=127.0.0.1", "--log-file", "a b.txt", "--port=1", "--", "--rendering-driver", "x"];
        Assert.That(UpdateArguments.OfTheEngine(own, ["1234", "--ip=127.0.0.1", "--port=1"]), Is.EqualTo(new[] { "--rendering-driver", "d3d12", "--log-file", "a b.txt" }));
        Assert.That(UpdateArguments.OfTheEngine(["1234"], ["1234"]), Is.Empty);
    }
}
