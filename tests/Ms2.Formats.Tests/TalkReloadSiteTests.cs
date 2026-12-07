using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The live talk's mode 2 versus the reload modes (uitalkcinematic.cpp:983-1013).</summary>
public class TalkReloadSiteTests
{
    /// <summary>
    /// UITalkManager::OnTalkPacket (uitalkcinematic.cpp:983-1013): only modes 8 and 9 reload the script and open the window
    /// (ReloadScript :1570); mode 2 shows the page in the window as it is, so after the take-boat page unloaded it the talk ends.
    /// </summary>
    [Test]
    public void OnlyTheReloadModesOpenTheTalkWindowAgain()
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), "scripts", "world", "NpcTalk.cs")).Replace("\r\n", "\n");
        Assert.That(text, Does.Contain("LivePage(n.Flags, n.QuestId, n.ScriptId, n.Page, n.ButtonSet, reload: false);"));
        Assert.That(text, Does.Contain("LivePage(r.Flags, r.QuestId, r.ScriptId, r.Page, r.ButtonSet, reload: true);"));
        Assert.That(text, Does.Contain("LivePage(r.Flags, null, r.ScriptId, r.Page, r.ButtonSet, reload: true);"));
        Assert.That(text, Does.Contain("if (reload) { ReloadScript(npc, scriptId, buttonSet); return; }"),
            "modes 8 and 9 go to ReloadScript before the page is shown; only it opens the window again");
        Assert.That(text, Does.Contain("() => OpenWindow(npc, buttonSet, talkQuests.ToList()));"));
        Assert.That(text, Does.Match(@"(?s)if \(side == null\)\s*\{(?:(?!OpenWindow).)*?live\.SendTalk\(new NpcTalkEndRequest\(\)\);\s*return;\s*\}\s*side\.Flags = flags;"),
            "a mode 2 page with the window unloaded ends the talk, no window");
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
