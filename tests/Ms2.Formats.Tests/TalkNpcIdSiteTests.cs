using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// UITalkManager::GetTalkNpcId (@0x141b212f0, uitalkcinematic.cpp:1765-1773) returns CNpc::GetNpcId, the npc data id, of the
/// talk's field npc; with no field npc it returns m_nSpecialNpc when FUN_141b213c0 holds (a talk without an npc: the special npc
/// or the talk flags' 0x10, uitalkcinematic.cpp:1790-1795), else 0. The enchant dialog's step and select reports
/// (UIItemEnchantDialog::vfunc_85 @0x1419bfca0, uiitemenchantdialog.cpp:567 and 748) and the merge option result talk
/// (UIItemMergeOptionDialog::RequestResultTalk, uiitemmergeoptiondialog.cpp:1033) send that id, and the server looks the npc's
/// script up by it. The live session's <c>TalkNpcId</c> is the field object id, so a talk hook that hands a dialog an npc id must
/// read <c>TalkNpcDataId</c> (or the talk row's id); <c>TalkNpcId</c> may only test whether a talk is open.
/// </summary>
public class TalkNpcIdSiteTests
{
    // a dialog's talk hook: `Talk = () => (...)` or `TalkNpcId = () => ...`
    static readonly Regex Hook = new(@"\b(\w*Talk\w*)\s*=\s*\(\)\s*=>([^;\n]*)", RegexOptions.Compiled);
    static readonly Regex ObjectIdRead = new(@"\.TalkNpcId\b(?!\s*[!=]=)", RegexOptions.Compiled);

    [Test]
    public void TalkHooksHandTheNpcDataId()
    {
        var game = GameDir();
        var problems = new List<string>();
        var hooks = new HashSet<string>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(game, "ui"), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(game, path).Replace(Path.DirectorySeparatorChar, '/');
            var text = File.ReadAllText(path).Replace("\r\n", "\n");
            foreach (Match m in Hook.Matches(text))
            {
                var body = m.Groups[2].Value;
                int comment = body.IndexOf("//", StringComparison.Ordinal);
                if (comment >= 0) body = body[..comment];
                if (!body.Contains("TalkNpc", StringComparison.Ordinal)) continue;
                hooks.Add($"{Path.GetFileName(rel)}:{m.Groups[1].Value}");
                if (ObjectIdRead.IsMatch(body))
                    problems.Add($"{rel}:{text[..m.Index].Count(c => c == '\n') + 1}: {m.Groups[1].Value} hands the field object id ({body.Trim()})");
            }
        }
        Assert.That(problems, Is.Empty, string.Join("\n", problems));
        Assert.That(hooks, Does.Contain("HudScene.ItemEnchant.cs:Talk"), "the enchant dialog's talk hook was not found");
        Assert.That(hooks, Does.Contain("HudScene.ItemMerge.cs:TalkNpcId"), "the merge option dialog's talk hook was not found");
    }

    /// <summary>GetTalkNpcId's order: the field npc's data id (the talk row), else the special npc of a talk without an npc
    /// (FUN_141b213c0), else 0; never the field object id.</summary>
    [Test]
    public void TheDataIdComesFromTheTalkRowElseTheSpecialNpc()
    {
        var live = File.ReadAllText(Path.Combine(GameDir(), "net", "LiveSession.cs"));
        Assert.That(live, Does.Match(@"public int TalkNpcDataId => TalkNpcRow\?\.Id \?\? \(TalkWithoutNpc\(\) \? TalkSpecialNpc\(\) : 0\);"));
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
