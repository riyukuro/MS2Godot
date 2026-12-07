using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Character create: the preview items carry the request's appearance floats (the pony's parts and the cap read them), and the
/// skin colour picker takes its palette from the skin owner, since GMS2 has no avatar colour item 10100001 (CreateLook.SkinOwner).</summary>
public class CreateLookSiteTests
{
    [Test]
    public void ThePreviewItemsCarryTheAppearance()
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), "ui", "create", "CreateLook.cs"));
        Assert.That(text, Does.Match(@"new EquipItem \{ Id = id, Slot = slot, Color = ColorOf\(slot\), Appearance = ValuesOf\(id\)\.Appearance\(slot\) \}"));
    }

    [Test]
    public void TheSkinPickerReadsTheSkinOwnersPalette()
    {
        var game = GameDir();
        var look = File.ReadAllText(Path.Combine(game, "ui", "create", "CreateLook.cs"));
        Assert.That(look, Does.Contain("public int PaletteOwner(int id) => id == SkinItem ? SkinOwner : id;"));
        var ctl = File.ReadAllText(Path.Combine(game, "ui", "create", "CharacterCreateController.cs"));
        Assert.That(ctl, Does.Not.Contain("Look.Palette(CreateLook.SkinItem)"), "the skin item has no palette on GMS2");
        Assert.That(ctl, Does.Contain("Look.Palette(Look.PaletteOwner(id))"));
        Assert.That(ctl, Does.Contain("Look.Palette(Look.SkinOwner).Palette"));
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        Assert.Ignore("source tree not found");
        return null!;
    }
}
