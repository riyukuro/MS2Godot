using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Navigation.Tests;

/// <summary>
/// The setup step builds the start field's navmesh so the first session loads it from the cache. The cache files carry the
/// xblock name's casing; a live load names the xblock from the field table ("02000001_TW_Tria"), the start-field constant is
/// lower case, so on a case-sensitive file system the setup's file was never found and the first login built the field again
/// (about 10 s of CPU and 1.2 GB of allocations). The setup build takes the table's casing.
/// </summary>
[DataFixture]
public class StartFieldCacheNameTests
{
    [Test]
    public void SetupBuildUsesTheTablesCasing()
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), "scripts", "NavDebug.cs"));
        int body = text.IndexOf("public static double BuildStart(", StringComparison.Ordinal);
        Assert.That(body, Is.GreaterThanOrEqualTo(0), "NavDebug.cs: no BuildStart");
        int end = text.IndexOf("\n    }", body, StringComparison.Ordinal);
        var method = text[body..end];
        Assert.That(method, Does.Contain("FieldData.FindByXBlock(packs, Field.StartField)?.XBlock"),
            "the setup build names the start field as the field table does");
        Assert.That(method, Does.Not.Contain("Current(Field.StartField").And.Not.Contain("Field.StartField, dir"),
            "the cache is checked and written under the table's name, not the lower-case constant");
    }

    [Test]
    [GameData]
    public void TheTableNamesTheStartFieldAsALiveLoadDoes()
    {
        var data = DataSets.Dir();
        if (string.IsNullOrEmpty(data)) Assert.Ignore("MS2_DATA is not set");
        var packs = new PackSet(data);
        var live = FieldData.XBlockOf(packs, 2000001);
        Assert.That(live, Is.Not.Null);
        Assert.That(FieldData.FindByXBlock(packs, "02000001_tw_tria")?.XBlock, Is.EqualTo(live));
        TestContext.Out.WriteLine($"field 2000001 xblock {live}");
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Navigation")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        Assert.Ignore("source tree not found");
        return null;
    }
}
