using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// HudScene.ItemEventOpenBox.cs wires GameEventItemBox::OnStart (@0x1403caad0, commonfiles/gameevent.cpp:4238-4243)
/// through ItemEventOpenBoxWatcher (Attach on watch, Detach on teardown) so an ItemBox Add packet while already in
/// the event field opens UIItemEventOpenBoxDialog immediately, not only on field entry.
/// </summary>
public class ItemEventOpenBoxHudSiteTests
{
    [Test]
    public void WatchItemEventBoxAttachesAndDetachesWatcher()
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), "ui/HudScene.ItemEventOpenBox.cs")).Replace("\r\n", "\n");
        Assert.That(text, Does.Contain("new ItemEventOpenBoxWatcher("));
        Assert.That(text, Does.Contain("live.ItemBoxes"));
        Assert.That(text, Does.Contain("live.SelfObjectId >= 0"));
        Assert.That(text, Does.Contain("watcher.Attach();"));
        Assert.That(text, Does.Contain("watcher.Detach();"));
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
