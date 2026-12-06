using System.IO;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Source census of what the UI shares per pack set (game/ui/UiAssets.cs and the session layers); the engine side is
/// checked by the headless scene res://tests/ui_assets_share.tscn.
/// </summary>
public class UiAssetsSharingTests
{
    static string Source(params string[] path)
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MS2Godot.sln"))) dir = dir.Parent;
        Assert.That(dir, Is.Not.Null);
        return File.ReadAllText(Path.Combine(dir.FullName, Path.Combine(path)));
    }

    [TestCase("MessageBoxLayer.cs")]
    [TestCase("TooltipLayer.cs")]
    [TestCase("MouseCursorLayer.cs")]
    [TestCase("HudScene.cs")]
    public void TheSessionLayersShareOneUiAssets(string file)
    {
        string src = Source("game", "ui", file);
        Assert.That(src, Does.Contain("UiAssets.Shared("), $"{file} takes the pack set's shared UiAssets");
        Assert.That(src, Does.Not.Contain("new UiAssets("), $"{file} makes no UiAssets of its own");
    }

    [Test]
    public void TheFieldUiUsesTheSharedUiAssets()
    {
        Assert.That(Source("game", "scripts", "world", "FieldContents.cs"), Does.Contain("UiAssets.Shared(packs)"));
    }

    [Test]
    public void FontsAreBuiltOncePerPackSetAndTheirBytesLetGo()
    {
        string src = Source("game", "ui", "UiAssets.cs");
        Assert.That(src, Does.Contain("static readonly PackCache<FontSet> fontSets"));
        Assert.That(src, Does.Contain("(FontFile)b.Duplicate()"), "a font of a class shares the class's TTF");
        Assert.That(src, Does.Contain("bytes.TryRemove(fontClass, out _)"), "the managed TTF goes once the engine holds it");
        Assert.That(src, Does.Contain("PackCache<System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Dictionary<string, string>>>> stringTables"),
            "one string table per pack set and language");
    }
}
