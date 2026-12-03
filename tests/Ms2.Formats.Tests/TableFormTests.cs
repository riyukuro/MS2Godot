using System.Text.RegularExpressions;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Two per-install table caches are keyed by their data and a form version, not by the build of Ms2.Formats (every game update
/// touches that library, and each such update built these again at every player's setup): the movies' layouts
/// (game/scripts/LayoutCache.cs; 27 to 47 s at setup, Debug build) and the archives' file lists (PackIndex; 2 to 4 s). The
/// version is what says "what the files hold changed", and these tests keep that honest: the code the files' bytes come from is
/// hashed here, and an edit to it fails until the version is bumped (the bytes changed) or the new hash is recorded (they did
/// not), either way on purpose.
/// The other table caches (quests, game tables, guide, per-file rows, asset catalog) stay on the module version ids: their
/// bytes come from parsers spread over Ms2.Formats, Ms2.Quest and Ms2.Ui (PackXml, FeatureElements, GameStrings, ...), so
/// a guard over them is either the whole assemblies (it would fire on every edit, no saving) or marked regions that a missed
/// edit leaves stale in a player's folder.
/// </summary>
public class TableFormTests
{
    // ---- layouts: all of Ms2.Swf (it names no other library of ours), keyed by Ms2.Swf.LayoutCodec.Version ----
    const int LayoutRecordedVersion = 1;
    const string LayoutRecordedHash = "e9af60fe26d58295";
    const string LayoutCacheFile = "game/scripts/LayoutCache.cs";

    [Test]
    public void LayoutCodeIsHashedAtItsVersion()
    {
        var hash = FormGuard.Hash(FormGuard.ReadFolder("src/Ms2.Swf"));
        var m = Regex.Match(FormGuard.Read("src/Ms2.Swf/LayoutCodec.cs"), @"public const int Version = (\d+);");
        Assert.That(m.Success, "LayoutCodec.Version not found");
        var version = int.Parse(m.Groups[1].Value);
        Assert.That(version, Is.GreaterThanOrEqualTo(LayoutRecordedVersion), "LayoutCodec.Version went down");
        Assert.That(hash == LayoutRecordedHash && version == LayoutRecordedVersion, Is.True,
            $"Ms2.Swf or LayoutCodec.Version changed (Version {version}, hash {hash}; recorded: Version {LayoutRecordedVersion}, hash {LayoutRecordedHash}). " +
            "The layout cache is not keyed by the game build, so an edit that alters what a layout file holds MUST bump LayoutCodec.Version " +
            "(every player's layouts are then built again once, about 30 to 50 s). If the edit leaves the bytes as they were (a rename, a comment, " +
            "a speed-up with the same values), record the new hash here without a bump; if you bumped, record both.");
    }

    [Test]
    public void LayoutSwfNamesNoOtherLibraryOfOurs()
    {
        // the guard above hashes Ms2.Swf alone: a reference to another of our libraries would put code outside it into the files
        var csproj = FormGuard.Read("src/Ms2.Swf/Ms2.Swf.csproj");
        Assert.That(csproj, Does.Not.Contain("ProjectReference"), "Ms2.Swf references a library: the layout guard must hash it too");
        Assert.That(Regex.IsMatch(FormGuard.ReadFolder("src/Ms2.Swf"), @"^\s*(global )?using Ms2\.(?!Swf)", RegexOptions.Multiline), Is.False, "Ms2.Swf uses another Ms2 namespace");
    }

    [Test]
    public void LayoutKeyHasNoAssemblyIds()
    {
        var code = Regex.Replace(Regex.Replace(FormGuard.Read(LayoutCacheFile), @"///.*", ""), @"//.*", "");
        Assert.That(code, Does.Not.Contain("CacheStore.Build("), "LayoutCache keys on module version ids again");
        Assert.That(code, Does.Not.Contain("ModuleVersionId"));
        Assert.That(code, Does.Contain("\"form\" + LayoutCodec.Version"), "the layouts' build part is the format version");
    }

    // ---- pack indexes: PackIndex.cs and the archive reader package (its build id is in the key), keyed by PackIndex.FormVersion ----
    const int IndexRecordedVersion = 1;
    const string IndexRecordedHash = "690f0daacc6580bb";
    const string PackIndexFile = "src/Ms2.Formats/Pack/PackIndex.cs";

    [Test]
    public void PackIndexCodeIsHashedAtItsVersion()
    {
        var hash = FormGuard.Hash(FormGuard.Read(PackIndexFile));
        var version = PackIndex.FormVersion;
        Assert.That(version, Is.GreaterThanOrEqualTo(IndexRecordedVersion), "PackIndex.FormVersion went down");
        Assert.That(hash == IndexRecordedHash && version == IndexRecordedVersion, Is.True,
            $"PackIndex.cs or PackIndex.FormVersion changed (Version {version}, hash {hash}; recorded: Version {IndexRecordedVersion}, hash {IndexRecordedHash}). " +
            "The archive index cache is not keyed by the game build, so an edit that alters what an index file holds MUST bump PackIndex.FormVersion " +
            "(every player's indexes are then built again once, 2 to 4 s). If the edit leaves the bytes as they were, record the new hash here without a bump.");
    }

    /// <summary>The key's build part holds the form version and the reader package's build id, and not Ms2.Formats' own.</summary>
    [Test]
    public void PackIndexKeyHasNoFormatsBuildId()
    {
        var formats = typeof(PackIndex).Assembly.ManifestModule.ModuleVersionId.ToString("N")[..12];
        Assert.That(PackIndex.Build, Does.StartWith("form" + PackIndex.FormVersion + ","));
        Assert.That(PackIndex.Build, Does.Not.Contain(formats), "the index key names the Ms2.Formats build again");
        Assert.That(PackIndex.Build.Split(',').Length, Is.EqualTo(2), "form version + the reader package's build id");
    }
}
