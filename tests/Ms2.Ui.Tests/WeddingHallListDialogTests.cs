using Ms2.Avm2;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UIWeddingHallListDialog (uiweddinghalllistdialog.cpp, UI id 0x4f96) as <see cref="WeddingHallListDialogController"/>: the invitation tickets
/// split into the open list (not started) and the progress list, the enter button's WeddingManager::SendInvitation, and the side popup's
/// onEnterWeddingHall (UISidePopupTalk::vfunc_28) with and without a wedding number. The hall table is KMS-only data (GMS2's
/// weddingpackage.xml has no rows), so on that set the window opens with both lists empty.
/// </summary>
[DataFixture]
public class WeddingHallListDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static PackSet Packs() => packs ??= TestData.Packs(DataSets.Dir());

    const long Now = 1_780_000_000;

    static (int Package, int Hall) FirstHall(WeddingHallTable t)
    {
        for (int pid = 1; pid < 500; pid++)
            if (t.HallsOf(pid).FirstOrDefault() is { Value.FieldId: > 0 } h) return (pid, h.Key);
        return (0, 0);
    }

    static WeddingHallTicket Ticket(long sn, (int Package, int Hall) h, long time) => new(sn, h.Package, h.Hall, time, true, 5, 6, "Gro", "Bri", default, 0);

    static WeddingManagerState Manager(params WeddingHallTicket[] tickets)
    {
        var m = new WeddingManagerState { GmGrade = () => 99 };
        foreach (var t in tickets) m.OnPacket(new WeddingPacket(0x18) { Id = t.HallSn, Ticket = t });
        return m;
    }

    [Test]
    [GameData]
    public void TicketsNotStartedAreOpenTheOthersInProgress()
    {
        var halls = WeddingHallTable.Load(Packs());
        var hall = FirstHall(halls);
        var model = new UiModel(new Ms2.Ui.GameTables(Packs(), "en"));
        var m = Manager(Ticket(11, hall, Now + 3600), Ticket(12, hall, Now - 600), Ticket(13, hall, Now + 7200));
        var c = new WeddingHallListDialogController { Manager = m, Halls = halls, Now = () => Now, HallName = id => "map" + id };
        Open(c, model);
        TestContext.WriteLine($"{DataSets.Name}: {halls.Count} halls; open [{string.Join(",", c.Open)}] progress [{string.Join(",", c.Progress)}]");
        if (halls.Count == 0)
        {
            Assert.That(c.Open, Is.Empty, "no hall table: every ticket is skipped (its package is unknown)");
            Assert.That(c.Progress, Is.Empty);
            return;
        }
        Assert.That(c.Open, Is.EquivalentTo(new ulong[] { 11, 13 }));
        Assert.That(c.Progress, Is.EquivalentTo(new ulong[] { 12 }));
    }

    [Test]
    [GameData]
    public void ARemovedTicketRefillsTheListsOnTheNextTick()
    {
        var halls = WeddingHallTable.Load(Packs());
        var hall = FirstHall(halls);
        if (halls.Count == 0) Assert.Ignore("the data set has no wedding halls");
        var m = Manager(Ticket(11, hall, Now + 3600), Ticket(13, hall, Now + 7200));
        var c = new WeddingHallListDialogController { Manager = m, Halls = halls, Now = () => Now };
        Open(c, new UiModel(new Ms2.Ui.GameTables(Packs(), "en")));
        Assert.That(c.Open.Count, Is.EqualTo(2));
        m.OnPacket(new WeddingPacket(0x19) { Id = 11 });
        c.Tick();
        Assert.That(c.Open, Is.Empty.Or.Count.EqualTo(2), "nothing refilled before the refresh is asked");
        c.MarkRefresh();
        c.Tick();
        Assert.That(c.Open, Is.EquivalentTo(new ulong[] { 13 }));
    }

    [Test]
    [GameData]
    public void TheEnterButtonSendsTheEnterHallModeOnlyWhileTheWeddingIsEnabled()
    {
        var sent = new List<IOutPacket>();
        var errors = new List<int>();
        var m = Manager();
        var c = new WeddingHallListDialogController { Manager = m, Send = sent.Add, ShowError = errors.Add };
        Open(c, new UiModel(new Ms2.Ui.GameTables(Packs(), "en")));
        Assert.That(c.OnCallback("onEnter", new object[] { "12345678901" }), Is.True);
        Assert.That(sent.Count, Is.EqualTo(1));
        var a = (WeddingAction)sent[0];
        Assert.That((a.Mode, a.WeddingSn), Is.EqualTo((WeddingAction.EnterHall, 12345678901UL)));
        m.IsEnabled = () => false;
        c.OnCallback("onEnter", new object[] { "5" });
        Assert.That(sent.Count, Is.EqualTo(1), "a disabled wedding sends nothing");
        Assert.That(errors, Is.EqualTo(new[] { 0x12 }));
    }

    [Test]
    [GameData]
    public void TheTicketPopupNamesTheCoupleAndTheHallOrTheChlorisWedding()
    {
        var halls = WeddingHallTable.Load(Packs());
        var hall = FirstHall(halls);
        if (halls.Count == 0) Assert.Ignore("the data set has no wedding halls");
        var one = Manager(Ticket(11, hall, Now + 3600));
        var p = SidePopupTalkController.WeddingParam(one.CollectTickets(Now).ToList(), halls, id => "map" + id, t => "date" + t);
        Assert.That(p, Is.Not.Null);
        var extra = p.Extra.ToDictionary(e => e.Key, e => e.Value);
        Assert.That((p.Kind, p.Duration, p.Expire, p.UserValue), Is.EqualTo((5, 30000, (Now + 3600 + 900).ToString(), "11")));
        Assert.That((extra["groom"], extra["bride"], extra["weddingType"]), Is.EqualTo(("Gro", "Bri", "1")));
        Assert.That(extra["hall"], Does.StartWith("map"));
        Assert.That(extra["date"], Is.EqualTo("date" + (Now + 3600)));

        var two = Manager(Ticket(11, hall, Now + 3600), Ticket(12, hall, Now + 600));
        var q = SidePopupTalkController.WeddingParam(two.CollectTickets(Now).ToList(), halls, id => "", t => "");
        var extra2 = q.Extra.ToDictionary(e => e.Key, e => e.Value);
        Assert.That((extra2["npc"], extra2["weddingType"]), Is.EqualTo(("Chloris", "2")));

        Assert.That(SidePopupTalkController.WeddingParam(Manager().CollectTickets(Now).ToList(), halls, id => "", t => ""), Is.Null, "no ticket in sight shows nothing");
    }

    [Test]
    public void AnInvitationOutsideHalfAnHourIsHiddenFromACharacterThatIsNoGm()
    {
        var t = Ticket(11, (1, 1), Now + 7200);
        var m = new WeddingManagerState { GmGrade = () => 0 };
        m.OnPacket(new WeddingPacket(0x18) { Id = 11, Ticket = t });
        Assert.That(m.CollectTickets(Now), Is.Empty, "7200 s away");
        Assert.That(m.CollectTickets(Now + 7200 - 1799), Has.Count.EqualTo(1));
        m.GmGrade = () => 50;
        Assert.That(m.CollectTickets(Now), Has.Count.EqualTo(1), "a GM of grade 50 sees all");
    }

    static void Open(WeddingHallListDialogController c, UiModel model)
    {
        var (rt, player) = TestData.Movies(Packs()).Open(c.Movie, r => r.Budget = 50_000_000);
        player.StageW = 1280; player.StageH = 720;
        var h = new UiHost(player, c, model);
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) player.Tick();
        Assert.That(rt.Errors, Is.Empty);
    }
}
