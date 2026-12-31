using System.Xml.Linq;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The entries a connected server brings into the game menu (<see cref="GameMenuTable.SetServerEntries"/>).</summary>
public partial class GameMenuTests
{
    const string MenuOfTwoSets = "<ms2><menuSet type='game'><menu id='ContentsGroup'><child id='Mentoring'/></menu><menu id='GameGroup'><child id='Mastery'/></menu></menuSet>"
        + "<menuSet type='gamepad'><menu id='GamePad_ContentsGroup'><child id='Mentoring'/></menu></menuSet></ms2>";

    [Test]
    public void AServersEntriesStandAtTheEndOfTheContentsGroup()
    {
        var t = ExtendedTable(MenuOfTwoSets);
        int[] before = ChildIds(t, 1002), others = ChildIds(t, 1003);
        Assert.That(t.SetServerEntries([]), Is.False, "none before and none now");
        Assert.That(t.SetServerEntries(["Event board", "$s_quit"]), Is.True);
        Assert.That(ChildIds(t, 1002), Is.EqualTo(before.Concat([GameMenuTable.ServerEntryId, GameMenuTable.ServerEntryId + 1])));
        Assert.That(ChildIds(t, 1003), Is.EqualTo(others));
        Assert.That(t.TopItems(1).Single().Children.Select(static c => c.Id).TakeLast(2), Is.EqualTo(new[] { GameMenuTable.ServerEntryId, GameMenuTable.ServerEntryId + 1 }), "the pad's menu has them too");
        var first = t.FindByName("serverwindow0");
        Assert.That((first.Id, first.Action), Is.EqualTo((GameMenuTable.ServerEntryId, GameMenuActions.AskServerWindow)));
        Assert.That(t.Find(GameMenuTable.ServerEntryId + 1).Label, Is.EqualTo(" $s_quit"), "a server's text is never looked up as a key");
    }

    [Test]
    public void ALaterMenuReplacesTheServersEntries()
    {
        var t = ExtendedTable(MenuOfTwoSets);
        int[] before = ChildIds(t, 1002);
        t.SetServerEntries(["A", "B", "C"]);
        t.SetServerEntries(["D"]);
        Assert.That(ChildIds(t, 1002), Is.EqualTo(before.Append(GameMenuTable.ServerEntryId)));
        Assert.That(t.Find(GameMenuTable.ServerEntryId).Label, Is.EqualTo("D"));
        Assert.That(t.Find(GameMenuTable.ServerEntryId + 1), Is.Null);
        Assert.That(t.SetServerEntries([]), Is.True);
        Assert.That(ChildIds(t, 1002), Is.EqualTo(before));
        Assert.That(t.FindByName("serverwindow0"), Is.Null);
    }

    [Test]
    public void AMenuWithoutAContentsGroupTakesThemInItsLastGroup()
    {
        var t = ExtendedTable("<ms2><menuSet type='game'><menu id='GameGroup'><child id='Mastery'/></menu></menuSet></ms2>");
        t.SetServerEntries(["Event board"]);
        Assert.That(ChildIds(t, 1003)[^1], Is.EqualTo(GameMenuTable.ServerEntryId));
    }
}
