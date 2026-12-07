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
}
