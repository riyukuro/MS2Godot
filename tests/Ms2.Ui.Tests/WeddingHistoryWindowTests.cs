using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Hand = WindowHand<PhoneProgressWindow, PhoneProgressHost>;

/// <summary>The window of the intimacy's history as the engine draws it for a mouse and as the page of a phone, over the real controller (needs MS2_DATA).</summary>
[DataFixture]
public class WeddingHistoryWindowTests
{
    const long Now = 1_798_470_000;
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    sealed class Rig
    {
        public readonly WeddingAffinityDialogController C;
        public readonly Hand Hand;
        public WeddingProxyState Proxy;
        public WeddingHistoryView V => C.Native;
        public bool Phone => Hand.Page != null;

        public Rig(bool phone, int entries = 40, PhoneScreen? screen = null, double text = 1)
        {
            Proxy = Couple(entries);
            C = new WeddingAffinityDialogController { ProxyOf = () => Proxy, Now = () => Now, Wedding = WeddingTable.Of([(1, 0L)], [], []) };
            Hand = new Hand(C, ProgressData.Of.Model(50), phone, () => { var h = new WeddingHistoryWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneWeddingHistoryWindow(kit); return (p, new PhoneWeddingHistoryHost(C, p)); }, screen, text, PhoneWeddingHistoryWindow.LayoutWidth);
        }

        public static WeddingProxyState Couple(int entries) => new(1, 2, Now - 86400, Now - 3 * 86400, new WeddingPartner(10, 1, "Rosewhisper", true), new WeddingPartner(20, 2, "Thornfield", true),
            900, "", "", "", "", Enumerable.Range(0, entries).Select(i => new WeddingLogEntry((ushort)(2 + i % 3), 10 + i, Now - i * 3600)).ToArray());

        public void Tab(int i) { if (Phone) Hand.Tap("tab " + i); else Hand.Click(WeddingHistorySpot.Tab, i); Hand.Run(0.4); }
    }

    [GameData, Test]
    public void TheLinesAreTheHistorysAndEveryOpeningStartsOnTheFirstPage([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That((r.V.Tab, r.V.Lines.Count), Is.EqualTo((0, 41)));
        Assert.That(string.Join('\n', r.V.Lines), Is.EqualTo(r.C.History));
        r.Tab(1);
        Assert.That(r.V.Tab, Is.EqualTo(1));
        r.C.Close();
        r.Hand.Run(0.6);
        r.Hand.Close();
        r.Proxy = Rig.Couple(2);
        r.Hand.Reopen(phone);
        Assert.That((r.V.Tab, r.V.Lines.Count), Is.EqualTo((0, 3)));
    }

    [GameData, Test]
    public void TheHistoryStaysWhereItWasRead([Values] bool phone)
    {
        var r = new Rig(phone);
        int Place() => phone ? ((PhoneWeddingHistoryWindow)r.Hand.Page).Page.List.Scroll.Offset : ((WeddingHistoryWindow)r.Hand.Pc).List.Bar.First;
        r.Tab(1);
        Assert.That(Place(), Is.Zero);
        if (phone) ((PhoneWeddingHistoryWindow)r.Hand.Page).Page.List.Scroll.Jump(300); else ((WeddingHistoryWindow)r.Hand.Pc).List.Bar.MoveTo(300);
        int read = Place();
        Assert.That(read, Is.GreaterThan(0));
        r.Tab(0);
        r.Tab(1);
        Assert.That(Place(), Is.EqualTo(read));
        r.C.Close();
        r.Hand.Run(0.6);
        r.Hand.Close();
        r.Hand.Reopen(phone);
        r.Tab(1);
        Assert.That(Place(), Is.Zero, "a new opening starts at the top");
    }

    [GameData, Test]
    public void AChangeOfFormKeepsThePage([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Tab(1);
        r.Hand.Switch(!phone, r.C.Keep);
        Assert.That((r.V.Tab, r.V.Lines.Count), Is.EqualTo((1, 41)));
        r.C.Close();
        r.Hand.Run(0.6);
        r.Hand.Close();
        r.Hand.Reopen(phone);
        Assert.That(r.V.Tab, Is.Zero);
    }

    [GameData, Test]
    public void TheHistoryScrollsOnlyWhenItIsLongerThanItsPage()
    {
        var r = new Rig(false, WeddingHistoryWindow.LinesShown - 1);
        var list = ((WeddingHistoryWindow)r.Hand.Pc).List;
        Assert.That(list.Hidden, Is.True, "no list on the first page");
        r.Tab(1);
        Assert.That((list.Hidden, list.Bar.Last), Is.EqualTo((false, 0)));
        r = new Rig(false, WeddingHistoryWindow.LinesShown);
        r.Tab(1);
        Assert.That(((WeddingHistoryWindow)r.Hand.Pc).List.Bar.Last, Is.EqualTo(WeddingHistoryWindow.LineHigh));
    }

    [GameData, Test]
    public void ThePageFitsEveryPhone([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5)] double text)
    {
        var r = new Rig(true, 40, screen, text);
        r.Hand.PartsFit("the first page");
        r.Tab(1);
        r.Hand.PartsFit("the history");
    }

    [GameData, Test]
    public void TheWindowRestsAndThePadGoesEverywhere([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.RestsForNothing();
        r.Tab(1);
        r.Hand.RestsForNothing();
        if (!phone) r.Hand.PadReachesAll();
    }
}
