using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Source census of the HUD's live session events (game/ui/HudScene*.cs): the session outlives the HUD across a server
/// change, so every event the HUD adds a handler to is also taken off somewhere in the HUD (its leave-tree or a dialog's
/// close). A handler left on keeps the old HUD and what it captured alive and runs it on the next session event.
/// </summary>
public class HudLiveEventUnbindTests
{
    [Test]
    public void EveryLiveEventTheHudJoinsIsLeft()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MS2Godot.sln"))) dir = dir.Parent;
        Assert.That(dir, Is.Not.Null);
        var files = Directory.GetFiles(Path.Combine(dir.FullName, "game", "ui"), "HudScene*.cs");
        Assert.That(files, Is.Not.Empty);
        string all = string.Join("\n", files.Select(File.ReadAllText));
        var joined = Regex.Matches(all, @"\blive\.(\w+)\s*\+=").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.That(joined.Count, Is.GreaterThan(50), "the census finds the HUD's live events");
        var left = Regex.Matches(all, @"\.(\w+)\s*-=").Select(m => m.Groups[1].Value).ToHashSet();
        Assert.That(joined.Where(e => !left.Contains(e)), Is.Empty, "live events the HUD joins and never leaves");
    }
}
