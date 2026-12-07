using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The names that come from outside (the server's profile and guild mark keys, the movies' Custom urls) stay plain
/// file names under the Custom folder (UgcPaths); each refusal is "" (no file).</summary>
public class UgcPathsTests
{
    [Test]
    public void CustomPathsMapUnderTheRoot()
    {
        Assert.That(UgcPaths.Local(@".\Custom\Image\Pic.png"), Is.EqualTo("user://ugc/image/Pic.png"));
        Assert.That(UgcPaths.Local("./custom/Thumbnail/", true), Is.EqualTo("user://ugc/thumbnail/"));
        Assert.That(UgcPaths.Local(@"C:\Users\x\pic.png"), Is.EqualTo(@"C:\Users\x\pic.png"));
        Assert.That(UgcPaths.Local(""), Is.EqualTo(""));
    }

    [TestCase(@".\Custom\..\..\secret.txt")]
    [TestCase("./Custom/Image/../../x.png")]
    [TestCase("./Custom/./x.png")]
    [TestCase("./Custom/Image//x.png")]
    [TestCase("./Custom//x.png")]
    public void ACustomPathThatLeavesTheFolderIsRefused(string path)
    {
        Assert.That(UgcPaths.Local(path), Is.EqualTo(""));
        Assert.That(UgcPaths.Local(path, true), Is.EqualTo(""));
    }

    [TestCase("./Custom/Image/C:x.png")]
    [TestCase("./Custom/Image/x.png:stream")]
    [TestCase("./Custom/Image/x\u0001.png")]
    public void ACustomPathWithADriveStreamOrControlCharacterIsRefused(string path) =>
        Assert.That(UgcPaths.Local(path), Is.EqualTo(""));

    [TestCase("CON")]
    [TestCase("nul.png")]
    [TestCase("com1.jpg")]
    [TestCase("LPT9")]
    [TestCase("aux .txt")]
    public void AWindowsDeviceNameIsNotAFileName(string name)
    {
        Assert.That(UgcPaths.SafeFileName(name), Is.False);
        Assert.That(UgcPaths.Local("./Custom/Image/" + name), Is.EqualTo(""));
    }

    [TestCase("")]
    [TestCase(".")]
    [TestCase("..")]
    [TestCase(@"..\x.png")]
    [TestCase("a/b.png")]
    [TestCase("C:x.png")]
    [TestCase("x\n.png")]
    public void APathPartIsNotAFileName(string name)
    {
        Assert.That(UgcPaths.SafeFileName(name), Is.False);
        Assert.That(UgcPaths.FileUnder("user://ugc/download/profile/", name), Is.Null);
    }

    [Test]
    public void ALongNameIsNotAFileName()
    {
        Assert.That(UgcPaths.SafeFileName(new string('a', 200)), Is.True);
        Assert.That(UgcPaths.SafeFileName(new string('a', 201)), Is.False);
        Assert.That(UgcPaths.SafeFileName("profilesavatar_12345_abc.png"), Is.True);
        Assert.That(UgcPaths.SafeFileName("console.png"), Is.True);
        Assert.That(UgcPaths.SafeFileName("com10.png"), Is.True);
    }

    /// <summary>FUN_141027490 joins the key's parts as they come: a part with '\' or ':' made a name that leaves the download
    /// folder on Windows.</summary>
    [TestCase(@"data/profiles/avatar/..\..\..\x/y.png")]
    [TestCase(@"data/profiles/avatar/12345/..\..\evil.png")]
    [TestCase("data/profiles/avatar/12345/C:x.png")]
    [TestCase("data/nul./x/12345/abc.png")]
    [TestCase("data/profiles/avatar/12345/a\u0000b.png")]
    public void AServerKeyThatIsNotAPlainNameGivesNoFile(string key)
    {
        Assert.That(ProfileImages.FileName(key), Is.EqualTo(""));
        Assert.That(GuildMarks.FileName(key), Is.EqualTo(""));
    }

    /// <summary>A path under user://ugc/ already is held to the Custom rules too: before, only "custom/" was checked and
    /// "user://ugc/../../etc" passed the callers' StartsWith(Root) check.</summary>
    [TestCase("user://ugc/../../etc")]
    [TestCase(@"user://ugc/..\..\a.png")]
    [TestCase("USER://UGC/image/../../a.png")]
    [TestCase("user://ugc/image//a.png")]
    [TestCase("user://ugc/C:a.png")]
    public void AUserUgcPathThatLeavesTheFolderIsRefused(string path)
    {
        Assert.That(UgcPaths.Local(path), Is.EqualTo(""));
        Assert.That(UgcPaths.Local(path, true), Is.EqualTo(""));
    }

    [Test]
    public void AUserUgcPathMapsLikeACustomOne()
    {
        Assert.That(UgcPaths.Local("user://ugc/Image/Pic.png"), Is.EqualTo("user://ugc/image/Pic.png"));
        Assert.That(UgcPaths.Local("user://ugc/thumbnail/", true), Is.EqualTo("user://ugc/thumbnail/"));
    }

    /// <summary>Other user:// and res:// paths stay as they are unless they climb out (a ".." part) or carry a '\'.</summary>
    [Test]
    public void OtherEnginePathsWithAClimbAreRefused()
    {
        Assert.That(UgcPaths.Local("user://settings/x.cfg"), Is.EqualTo("user://settings/x.cfg"));
        Assert.That(UgcPaths.Local("user://../x"), Is.EqualTo(""));
        Assert.That(UgcPaths.Local("res://a/../../x"), Is.EqualTo(""));
        Assert.That(UgcPaths.Local(@"user://a\b"), Is.EqualTo(""));
    }

    /// <summary>The Custom folder itself is a folder, not a file: a file path must end in a file name.</summary>
    [Test]
    public void TheFolderItselfIsNoFile()
    {
        Assert.That(UgcPaths.Local("./Custom/"), Is.EqualTo(""));
        Assert.That(UgcPaths.Local("./Custom/", true), Is.EqualTo("user://ugc/"));
        Assert.That(UgcPaths.Local("./Custom/Image/"), Is.EqualTo(""));
        Assert.That(UgcPaths.Local("./Custom/Image/", true), Is.EqualTo("user://ugc/image/"));
        Assert.That(UgcPaths.SafeRelative(""), Is.False);
        Assert.That(UgcPaths.SafeRelative("", allowEmpty: true), Is.True);
    }

    [Test]
    public void ResolveUnderKeepsPlainPathsUnderTheRoot()
    {
        string root = TempRoot();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "image"));
            File.WriteAllText(Path.Combine(root, "image", "a.png"), "x");
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "image", "a.png")), Is.EqualTo(Path.Combine(root, "image", "a.png")));
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "image", "new.png")), Is.EqualTo(Path.Combine(root, "image", "new.png")), "a file not written yet");
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "later", "b.png")), Is.Not.Null, "a folder not made yet");
            Assert.That(UgcPaths.ResolveUnder(root, root + Path.DirectorySeparatorChar), Is.Not.Null, "the root itself");
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "..", "x.png")), Is.Null, "a climb out");
            Assert.That(UgcPaths.ResolveUnder(root, root + "-other" + Path.DirectorySeparatorChar + "x.png"), Is.Null, "a sibling with the root's name as prefix");
            Assert.That(UgcPaths.ResolveUnder(root, Path.GetTempPath()), Is.Null);
            Assert.That(UgcPaths.ResolveUnder(root, ""), Is.Null);
            if (!OperatingSystem.IsWindows())
                Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root.ToUpperInvariant(), "image", "a.png")), Is.Null, "case counts where the file system's does");
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>A link inside the folder (to a file or a folder, a dangling one included) could point anywhere: refused.</summary>
    [Test]
    public void ResolveUnderRefusesLinksInsideTheRoot()
    {
        string root = TempRoot(), outside = TempRoot();
        try
        {
            File.WriteAllText(Path.Combine(outside, "secret.txt"), "x");
            Directory.CreateDirectory(Path.Combine(root, "image"));
            try
            {
                File.CreateSymbolicLink(Path.Combine(root, "image", "escape.png"), Path.Combine(outside, "secret.txt"));
                Directory.CreateSymbolicLink(Path.Combine(root, "profile"), outside);
                File.CreateSymbolicLink(Path.Combine(root, "image", "dangling.png"), Path.Combine(outside, "none.png"));
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { Assert.Ignore("no symbolic links here: " + e.Message); }
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "image", "escape.png")), Is.Null, "a file link");
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "profile")), Is.Null, "a folder link");
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "profile", "secret.txt")), Is.Null, "a file under a folder link");
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "profile", "new.png")), Is.Null, "a new file under a folder link");
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "image", "dangling.png")), Is.Null, "a dangling link");
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "image", "plain.png")), Is.Not.Null);
        }
        finally { Directory.Delete(root, true); Directory.Delete(outside, true); }
    }

    /// <summary>The root itself may be a link (where the user keeps the data folder): the paths under it are checked from there.</summary>
    [Test]
    public void ALinkedRootIsTheUsersChoice()
    {
        string real = TempRoot(), parent = TempRoot();
        string root = Path.Combine(parent, "ugc");
        try
        {
            try { Directory.CreateSymbolicLink(root, real); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { Assert.Ignore("no symbolic links here: " + e.Message); }
            Assert.That(UgcPaths.ResolveUnder(root, Path.Combine(root, "image", "a.png")), Is.EqualTo(Path.Combine(root, "image", "a.png")));
        }
        finally { Directory.Delete(parent, true); Directory.Delete(real, true); }
    }

    [Test]
    public void PartFileUnderProducesUniqueSafeTempPaths()
    {
        string a = UgcPaths.PartFileUnder("user://ugc/profile/", "profilesavatar_12345_abc.png", 1001, 1);
        string b = UgcPaths.PartFileUnder("user://ugc/profile/", "profilesavatar_12345_abc.png", 1001, 2);
        string c = UgcPaths.PartFileUnder("user://ugc/profile/", "profilesavatar_12345_abc.png", 1002, 1);
        Assert.That(a, Is.EqualTo("user://ugc/profile/profilesavatar_12345_abc.png.1001.1.part"));
        Assert.That(new[] { a, b, c }, Is.Unique);
        Assert.That(UgcPaths.PartFileUnder("user://ugc/profile/", "../evil.png", 1001, 1), Is.Null);
        Assert.That(UgcPaths.PartFileUnder("user://ugc/profile/", "CON", 1001, 1), Is.Null);
        Assert.That(UgcPaths.PartFileUnder("user://ugc/profile/", new string('a', 195), 1001, 1), Is.Null, "part suffix pushing past 200 chars is refused");
    }

    [Test]
    public void IsValidCachedFileAcceptsOnlyNonEmptyRegularFilesWithinCap()
    {
        string root = TempRoot();
        try
        {
            string empty = Path.Combine(root, "empty.png");
            string ok = Path.Combine(root, "ok.png");
            string exact = Path.Combine(root, "exact.png");
            string big = Path.Combine(root, "big.png");
            string sub = Path.Combine(root, "dir.png");
            File.WriteAllBytes(empty, Array.Empty<byte>());
            File.WriteAllBytes(ok, new byte[] { 1, 2, 3, 4 });
            File.WriteAllBytes(exact, new byte[64]);
            File.WriteAllBytes(big, new byte[65]);
            Directory.CreateDirectory(sub);

            Assert.That(UgcPaths.IsValidCachedFile(null, 64), Is.False);
            Assert.That(UgcPaths.IsValidCachedFile("", 64), Is.False);
            Assert.That(UgcPaths.IsValidCachedFile(Path.Combine(root, "missing.png"), 64), Is.False);
            Assert.That(UgcPaths.IsValidCachedFile(empty, 64), Is.False, "0-byte target rejected");
            Assert.That(UgcPaths.IsValidCachedFile(ok, 64), Is.True);
            Assert.That(UgcPaths.IsValidCachedFile(exact, 64), Is.True, "exact cap accepted");
            Assert.That(UgcPaths.IsValidCachedFile(big, 64), Is.False, "oversized target rejected");
            Assert.That(UgcPaths.IsValidCachedFile(ok, 0), Is.False);
            Assert.That(UgcPaths.IsValidCachedFile(sub, 64), Is.False, "directory rejected");

            string link = Path.Combine(root, "link.png");
            try
            {
                File.CreateSymbolicLink(link, ok);
                Assert.That(UgcPaths.IsValidCachedFile(link, 64), Is.False, "symlink target rejected");
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { }
        }
        finally { Directory.Delete(root, true); }
    }

    static string TempRoot()
    {
        string d = Path.Combine(Path.GetTempPath(), "ugcpaths-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }
}
