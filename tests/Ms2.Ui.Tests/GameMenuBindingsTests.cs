using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What a click on each game menu entry does in the HUD (<see cref="GameMenuBindings"/>): the whole list of
/// <see cref="GameMenuTable.Defs"/> and the field key rows, and the arena entry's conditions (UIGameMenuDialog::FUN_14193b670
/// @0x14193b670, keytable.cpp:813-818).</summary>
public class GameMenuBindingsTests
{
    static GameMenuDef Def(int id) => GameMenuTable.Defs.First(d => d.Id == id);
    static bool On(int _) => true;
    static bool Off(int _) => false;
    static Func<int, bool> Only(int feature) => f => f == feature;

    [Test]
    public void EveryEntryOfTheMenuTableIsBoundOrListedAsNotPorted()
    {
        var unbound = GameMenuTable.Defs.Where(d => GameMenuBindings.StateOf(d) == GameMenuBindings.State.Unbound)
            .Select(d => $"{d.Id} {d.Name} (action {d.Action ?? "none"}, dialog 0x{d.UiId:x})").ToList();
        Assert.That(unbound, Is.Empty, "entries a click does nothing for, and nobody listed");
        int bound = GameMenuTable.Defs.Count(d => GameMenuBindings.StateOf(d) == GameMenuBindings.State.Bound);
        int listed = GameMenuTable.Defs.Count(d => GameMenuBindings.StateOf(d) == GameMenuBindings.State.NotPortedListed);
        int groups = GameMenuTable.Defs.Count(d => GameMenuBindings.StateOf(d) == GameMenuBindings.State.Group);
        TestContext.WriteLine($"{GameMenuTable.Defs.Count} entries: {bound} bound, {listed} not ported, {groups} group headings");
        Assert.That(bound + listed + groups, Is.EqualTo(GameMenuTable.Defs.Count));
        Assert.That(bound, Is.GreaterThan(25));
    }

    [Test]
    public void ANotPortedRowNamesAnEntryThatIsNotAlsoBound()
    {
        foreach (var (id, reason) in GameMenuBindings.NotPorted)
        {
            var def = Def(id);
            Assert.That(reason, Does.Contain("not ported").Or.Contain("has no counterpart").Or.Contain("opens from a url"), $"entry {id}: a reason");
            if (def.Action != null) Assert.That(GameMenuBindings.BoundActions, Does.Not.Contain(def.Action), $"entry {id} {def.Name}");
            else Assert.That(GameMenuBindings.BoundUiIds, Does.Not.Contain(def.UiId), $"entry {id} {def.Name}");
        }
    }

    [Test]
    public void EveryBoundActionBelongsToAnEntry()
    {
        foreach (var a in GameMenuBindings.BoundActions.Where(a => a != GameMenuActions.AskServerWindow))      // its entries come from a server
            Assert.That(GameMenuTable.Defs.Any(d => d.Action == a), Is.True, a);
    }

    [Test]
    public void EveryFieldKeyRowDialogIsBoundOrListedAsNotPorted()
    {
        int rows = 0;
        foreach (long action in FieldShortcuts.DialogActions)
        {
            int id = FieldShortcuts.DialogOfAction(action, On);
            Assert.That(GameMenuBindings.StateOfKeyDialog(id), Is.Not.EqualTo(GameMenuBindings.State.Unbound), $"key row {action} toggles 0x{id:x}");
            rows++;
        }
        Assert.That(rows, Is.GreaterThan(25));
    }

    [Test]
    public void TheArenaEntryTogglesTheRankDuelLobbyWhileFeature4eIsOn()
    {
        var arena = Def(19);
        Assert.That(arena.Name, Is.EqualTo("individualbattle"));
        Assert.That(arena.Action, Is.EqualTo(GameMenuActions.ToggleArena));
        Assert.That(GameMenuBindings.StateOf(arena), Is.EqualTo(GameMenuBindings.State.Bound));
        Assert.That(GameMenuBindings.DialogOf(arena, On), Is.EqualTo(0x4f04));
        Assert.That(GameMenuBindings.DialogOf(arena, Only(0x4e)), Is.EqualTo(0x4f04));
        Assert.That(GameMenuBindings.DialogOf(arena, Off), Is.Zero, "feature 0x4e off: the closed season box, no dialog");
        Assert.That(GameMenuBindings.DialogOf(arena, Only(0x4d)), Is.Zero);
        Assert.That(GameMenuBindings.ArenaOpens(null), Is.False);
    }

    [Test]
    public void TheArenaKeyShowsTheClosedSeasonBoxOnlyWithFeature4eOff()
    {
        Assert.That(FieldShortcuts.ArenaClosedBox(400020, Off), Is.True);
        Assert.That(FieldShortcuts.ArenaClosedBox(400020, On), Is.False);
        Assert.That(FieldShortcuts.ArenaClosedBox(400021, Off), Is.False, "another row");
        Assert.That(FieldShortcuts.DialogOfAction(400020, Off), Is.Zero);
        Assert.That(FieldShortcuts.DialogOfAction(400020, On), Is.EqualTo(0x4f04));
        Assert.That(FieldShortcuts.PvpArenaClosedKey, Is.EqualTo("s_pvp_arena_close_test_season_msg"));
    }

    [Test]
    public void TheBlackMarketAttendAndQuitEntriesAreBound()
    {
        Assert.That(GameMenuBindings.DialogOf(Def(18), On), Is.EqualTo(0x4e97));
        Assert.That(GameMenuBindings.StateOf(Def(18)), Is.EqualTo(GameMenuBindings.State.Bound));
        Assert.That(GameMenuBindings.DialogOf(Def(38), On), Is.EqualTo(0x4eb8));
        foreach (int id in new[] { 38, 48, 49 })
            Assert.That(GameMenuBindings.StateOf(Def(id)), Is.EqualTo(GameMenuBindings.State.Bound), $"entry {id}");
    }

    [Test]
    public void TheCoupleDanceEntryOpensTheEventWindow()
    {
        var dance = Def(57);
        Assert.That(dance.Name, Is.EqualTo("coupledance"));
        Assert.That(dance.Action, Is.EqualTo(GameMenuActions.ToggleCoupleDance));
        Assert.That(dance.UiId, Is.EqualTo(CoupleDanceEventDialogController.UiId));
        Assert.That(GameMenuBindings.StateOf(dance), Is.EqualTo(GameMenuBindings.State.Bound));
        Assert.That(GameMenuBindings.BoundUiIds, Does.Contain(CoupleDanceEventDialogController.UiId));
    }

    /// <summary>One method's body in a game source (Godot-bound code does not run in the test host, so its dispatch is read).</summary>
    static string Body(string rel, string signature)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, rel);
            if (!File.Exists(p)) continue;
            string s = File.ReadAllText(p).Replace("\r\n", "\n");
            int at = s.IndexOf(signature, StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), $"{signature} in {rel}");
            int end = s.IndexOf("\n    }\n", at, StringComparison.Ordinal);
            return Regex.Replace(s[at..end], "//[^\n]*", "");
        }
        Assert.Fail("source not found above the test directory: " + rel);
        return null;
    }

    /// <summary>A hex literal or a Type.Member constant of Ms2.Ui (the last two parts of a dotted name).</summary>
    static int IdOf(string expr)
    {
        if (expr.StartsWith("0x")) return Convert.ToInt32(expr[2..], 16);
        var parts = expr.Split('.');
        string type = parts[^2], member = parts[^1];
        var t = typeof(GameMenuBindings).Assembly.GetTypes().Single(x => x.Name == type && x.GetField(member) != null);
        return Convert.ToInt32(t.GetField(member, BindingFlags.Public | BindingFlags.Static).GetValue(null));
    }

    static HashSet<int> IdsTested(string body)
    {
        var ids = new HashSet<int>();
        const string operand = @"(0x[0-9a-fA-F]+|[A-Za-z_][\w.]*)";
        foreach (Match m in Regex.Matches(body, @"\bid == " + operand)) ids.Add(IdOf(m.Groups[1].Value));
        foreach (Match m in Regex.Matches(body, @"\bid is " + operand + @"((?: or " + operand + @")*)"))
        {
            ids.Add(IdOf(m.Groups[1].Value));
            foreach (Match o in Regex.Matches(m.Groups[2].Value, " or " + operand)) ids.Add(IdOf(o.Groups[1].Value));
        }
        return ids;
    }

    /// <summary>The lists are the HUD's dispatch: every dialog id HudScene.GameMenuToggle answers is in <see cref="GameMenuBindings.BoundUiIds"/>
    /// and back, the ids FieldShortcutKey answers before it are <see cref="GameMenuBindings.FieldKeyBound"/>, and every m_onClick
    /// GameMenuAction answers is in <see cref="GameMenuBindings.BoundActions"/> and back.</summary>
    [Test]
    public void TheBindingListsMatchTheHudDispatch()
    {
        var toggled = IdsTested(Body("game/ui/HudScene.cs", "void GameMenuToggle(int id)"));
        Assert.That(toggled.Select(i => $"0x{i:x}").Order(), Is.EqualTo(GameMenuBindings.BoundUiIds.Select(i => $"0x{i:x}").Order()),
            "GameMenuToggle's ids against BoundUiIds");
        var keyed = IdsTested(Body("game/ui/HudScene.FieldShortcuts.cs", "bool FieldShortcutKey(InputEventKey k)"));
        Assert.That(keyed.Select(i => $"0x{i:x}").Order(), Is.EqualTo(GameMenuBindings.FieldKeyBound.Select(i => $"0x{i:x}").Order()),
            "the ids FieldShortcutKey answers itself against FieldKeyBound");
        var names = Regex.Matches(Body("game/ui/HudScene.cs", "void GameMenuAction(Ms2.Ui.Hud.GameMenuDef def)"), @"def\.Action == GameMenuActions\.(\w+)")
            .Select(m => (string)typeof(GameMenuActions).GetField(m.Groups[1].Value).GetValue(null)).ToHashSet();
        // the entries of an extended server go to that section's own hook
        names.UnionWith(Regex.Matches(Body("game/ui/Extended/HudScene.Extended.cs", "bool ExtendedMenuAction(GameMenuDef def)"), @"def\.Action [!=]= ExtendedMenu\.(\w+)")
            .Select(m => (string)typeof(ExtendedMenu).GetField(m.Groups[1].Value).GetValue(null)));
        names.UnionWith(Regex.Matches(Body("game/ui/ServerWindows/HudScene.ServerWindows.cs", "bool ServerMenuAction(GameMenuDef def)"), @"def\.Action [!=]= GameMenuActions\.(\w+)")
            .Select(m => (string)typeof(GameMenuActions).GetField(m.Groups[1].Value).GetValue(null)));
        Assert.That(names.Order(), Is.EqualTo(GameMenuBindings.BoundActions.Order()), "GameMenuAction's handlers against BoundActions");
    }

    /// <summary>The black market and the rank duel lobby now open from a menu click and a key, so their openers ask the guide
    /// first as every UIDialog::vfunc_73 does (uidialog.cpp:668; UIBlackMarketDialog::vfunc_73 ends in it, uiblackmarketdialog.cpp:166,
    /// and UIRankPvPDialog has no own).</summary>
    [Test]
    public void TheBlackMarketAndRankDuelOpenersAskTheGuide()
    {
        Assert.That(Body("game/ui/HudScene.BlackMarket.cs", "void OpenBlackMarket()"), Does.Contain("GuideRefusesOpen(blackMarket.TypeName)"));
        Assert.That(Body("game/ui/HudScene.PvP.cs", "public RankPvPDialogController OpenRankDuelDialog()"),
            Does.Contain("GuideRefusesOpen(RankPvPDialogController.Name)"));
    }
}
