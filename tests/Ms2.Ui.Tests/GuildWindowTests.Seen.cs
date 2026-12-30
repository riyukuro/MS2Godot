using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The member list's order by the last time in the game, which only an extended server offers.</summary>
public partial class GuildWindowTests
{
    static GuildBook SeenGuild()
    {
        var book = Guild(true);
        for (int i = 0; i < book.Info.Members.Count; i++) book.Info.Members[i].LastSeen = i == 5 ? 0 : 1_600_000_000 + i * 37 % 11 * 1000;
        return book;
    }

    /// <summary>The members who are here come first, then the ones who left, the latest first; one with no time given is last.</summary>
    [Test, GameData]
    public void TheMembersCanBeSortedByTheLastTimeInTheGame()
    {
        var b = new Box(SeenGuild(), before: static c => c.SeenOrder = static () => true);
        b.Tab(GuildPage.Member);
        Assert.That((b.W.SortCount, b.W.Orders[^1]), Is.EqualTo((GuildWindowState.SortLabels.Length + 1, (int)GuildSort.Seen)));
        b.Click(GuildSpot.Sort);
        b.Click(GuildSpot.MenuRow, b.W.SortCount - 1);
        Assert.That(b.W.Sort, Is.EqualTo((int)GuildSort.Seen));
        var members = b.W.Members;
        Assert.That(members.Select(m => m.Offline), Is.Ordered);
        var gone = members.Where(m => m.Offline).Select(m => m.Seen).ToArray();
        Assert.That(gone, Has.Length.GreaterThan(3));
        Assert.That(gone.Where(t => t != 0), Is.Ordered.Descending);
        Assert.That(gone.SkipWhile(t => t != 0).All(t => t == 0), Is.True, "no time is last");
        Assert.That(GuildWindowState.LabelOf((int)GuildSort.Seen), Does.StartWith("$s_ms2godot_"));
    }

    /// <summary>Without the feature the order is not in the menu and cannot be set; with the raids it sits behind them.</summary>
    [Test, GameData]
    public void TheOrderByTheLastTimeIsOnlyThereWhenGiven()
    {
        var stock = new Box(SeenGuild());
        stock.W.SetSort((int)GuildSort.Seen);
        Assert.That((stock.W.Sort, stock.W.SortCount, stock.W.RowOf((int)GuildSort.Seen)), Is.EqualTo((0, 9, -1)));
        var without = new Box(SeenGuild(), features: static f => f != GuildDialogController.RaidFeature, before: static c => c.SeenOrder = static () => true);
        Assert.That(without.W.Orders, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7, (int)GuildSort.Seen }));
        var both = new Box(SeenGuild(), before: static c => c.SeenOrder = static () => true);
        Assert.That(both.W.Orders, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7, (int)GuildSort.Raid, (int)GuildSort.Seen }));
        both.W.SetSort((int)GuildSort.Seen);
        Assert.That(both.W.Sort, Is.EqualTo((int)GuildSort.Seen));
    }

    [Test, GameData]
    public void TheOrderGoesWithTheServerThatOffersIt()
    {
        var b = new Box(SeenGuild(), before: static c => c.SeenOrder = static () => true);
        b.W.SetSort((int)GuildSort.Seen);
        Assert.That(b.W.Sort, Is.EqualTo((int)GuildSort.Seen));
        b.W.Features &= ~GuildFeatures.Seen;
        Assert.That(b.W.Sort, Is.Zero);
    }
}
