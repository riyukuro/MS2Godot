using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>FUN_14125bd20 (gameoptionstruct.cpp:1321-1328): saving the interface option applies CMouseController::SetEnabled at once, not
/// at the next field. The host's switch must reach the field and the upper HUD's mode indicator.</summary>
public class MouseControlOptionSiteTests
{
    [Test]
    public void TheOptionSwitchReachesTheFieldAndTheUpperHud()
    {
        var game = GameDir();
        var host = File.ReadAllText(Path.Combine(game, "ui", "GameOptionHost.cs"));
        Assert.That(host, Does.Contain("public void SetMouseControl(bool on) => MouseControlApplied?.Invoke(on);"));
        Assert.That(host, Does.Not.Contain("CMouseController is not ported"));
        var hud = File.ReadAllText(Path.Combine(game, "ui", "HudScene.cs"));
        Assert.That(hud, Does.Match(@"MouseControlApplied = on => \{[^}]*SetMouseControl\(on\)[^}]*SetMouseMode\(on\)"));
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
