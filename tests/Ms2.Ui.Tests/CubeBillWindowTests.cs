using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The bill of a piece as the engine draws it, for a mouse and as a phone's page: yes buys what was asked for once, and every other
/// way out buys nothing (needs MS2_DATA).</summary>
[DataFixture]
public class CubeBillWindowTests
{
    sealed class Rig
    {
        public readonly List<IOutPacket> Sent = new();
        public readonly CubeBill Bill;
        public CubeBillDialogController C;
        public ProgressHand Hand;
        readonly bool phone;
        /// <summary>The text size option as a factor.</summary>
        readonly double text;
        public CubeBillView View => C.Native;

        public Rig(bool phone, params (int Type, long Amount)[] rows) : this(phone, false, rows) { }
        public Rig(bool phone, bool preview, params (int Type, long Amount)[] rows) : this(phone, preview, 1, rows) { }
        public Rig(bool phone, bool preview, double text, params (int Type, long Amount)[] rows)
        {
            this.text = text;
            this.phone = phone;
            Bill = new CubeBill { Send = Sent.Add, CloseBill = () => { if (C is { IsClosed: false }) C.Close(); } };
            Bill.OpenBill = Open;
            if (preview)
            {
                Bill.OnBill(new(ResponseCubeBill.ModeBlueprint, 4, [.. rows.Select(r => KeyValuePair.Create(r.Type, r.Amount))], true) { Count = rows.Length });
                return;
            }
            Bill.RequestCubeBill(5);
            Sent.Clear();
            Answer(rows);
        }

        public void Answer(params (int Type, long Amount)[] rows) => Bill.OnBill(new(ResponseCubeBill.ModeCube, 3, [.. rows.Select(r => KeyValuePair.Create(r.Type, r.Amount))], false) { Count = rows.Length });

        void Open()
        {
            C = new CubeBillDialogController(Bill) { Wallet = () => [0, 0, 100, 40], CommonById = id => "c" + id.ToString("x"), FeatureOn = _ => false };
            Hand = new ProgressHand(C, ProgressData.Of.Model(50), phone, () => { var h = new CubeBillWindowHost(C); return (h, h.Window); }, kit =>
            {
                var page = new PhoneCubeBillWindow(kit, new CubeBillView());
                var c = C;
                c.Native = page.View;
                return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }));
            }, text: text);
        }

        public void Buy() { if (phone) Hand.Tap("buy"); else Hand.Click(CubeBillSpot.Buy); }
        public void Wait() => Hand.Run(1);
        public int[] Bought => Sent.Select(p => ((CubeBuyRequest)p).CubeId).ToArray();
    }

    [GameData]
    [Test]
    public void YesBuysThePieceOnce([Values] bool phone)
    {
        var r = new Rig(phone, (1, 1234567));
        r.Wait();
        r.Buy();
        Assert.That(r.Bought, Is.EqualTo(new[] { 5 }));
        Assert.That(r.C.CloseAsked || r.C.IsClosed, Is.True);
        r.C.OnCallback("OnBuy", []);
        r.Hand.Run(1);
        Assert.That(r.Sent.Count(p => p is CubeBuyRequest { CubeId: 5 }), Is.EqualTo(1), "a second press while it closes buys nothing");
        Assert.That(r.C.IsClosed, Is.True);
    }

    [GameData]
    [Test]
    public void EveryOtherWayOutBuysNothing([Values] bool phone, [Values("cross", "escape", "leaving")] string way)
    {
        var r = new Rig(phone, (3, 450));
        r.Wait();
        switch (way)
        {
            case "cross": if (phone) r.Hand.Tap("cancel"); else r.Hand.Click(CubeBillSpot.Close); break;
            case "escape": Assert.That(r.C.EscapeKey(), Is.True); break;
            case "leaving": r.C.CloseAtOnce(); break;
        }
        r.Hand.Run(1);
        Assert.That((r.C.IsClosed, r.Sent.Count, r.Bill.Cost.Amounts.Count), Is.EqualTo((true, 0, 0)));
        r.C.OnCallback("OnBuy", []);
        Assert.That(r.Bought, Has.None.EqualTo(5), "a late press");
    }

    [GameData]
    [Test]
    public void TheSecondOfAQuickTwoDoesNotPay([Values] bool phone)
    {
        var r = new Rig(phone, (1, 100));
        Assert.That(r.View.Waits, Is.True);
        r.Buy();
        Assert.That(r.Sent, Is.Empty, "the bill has only just come");
        r.Hand.Run(0.3);
        r.Buy();
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.C.IsClosed || r.C.CloseAsked, Is.False);
        r.Hand.Run(0.7);
        Assert.That(r.View.Waits, Is.False);
        r.Buy();
        Assert.That(r.Bought, Is.EqualTo(new[] { 5 }));
    }

    [GameData]
    [Test]
    public void AnotherBillUnderAHeldPressIsNotPaid([Values] bool phone)
    {
        var r = new Rig(phone, (1, 100));
        r.Wait();
        r.Hand.HoldWhile("buy", CubeBillSpot.Buy, 0, () => { r.Bill.Cost.Amounts[1] = 999999; r.C.SetData(); r.Hand.Run(1); });
        Assert.That(r.Sent, Is.Empty, "the price is another one than the pressed one");
        r.Wait();
        r.Buy();
        Assert.That(r.Bought, Is.EqualTo(new[] { 5 }));
    }

    [GameData]
    [Test]
    public void AnEstimateBuysNothing([Values] bool phone)
    {
        var r = new Rig(phone, true, (1, 100), (3, 20));
        Assert.That((r.View.Preview, r.View.Title, r.View.Button, r.View.Waits), Is.EqualTo((true, CubeBillView.EstimateTitle, CubeBillView.ConfirmLabel, false)), "it only says a price: its button is on at once");
        r.Buy();
        r.Hand.Run(1);
        Assert.That((r.C.IsClosed, r.Sent.Count), Is.EqualTo((true, 0)));
    }

    [GameData]
    [Test]
    public void OnAPhoneTheLettersFollowTheTextSize()
    {
        static (int Words, int Amount, int High) Of(double text)
        {
            var r = new Rig(true, false, text, (1, 1234567), (3, 120));
            r.Hand.Run(1);
            var parts = r.Hand.Page.Areas.First(a => a.Name == "bill").List.Parts;
            var row = parts.First(p => p.Name.StartsWith("amount"));
            return (parts.First(p => p.Name.StartsWith("words")).Texts[0].Size, row.Texts.Max(t => t.Size), row.Box.H);
        }
        var (usual, large) = (Of(1), Of(1.5));
        Assert.That(large.Words, Is.EqualTo(usual.Words * 1.5).Within(1));
        Assert.That(large.Amount, Is.EqualTo(usual.Amount * 1.5).Within(1));
        Assert.That(large.High, Is.GreaterThan(PhoneKit.LinePitch(large.Amount)), "the row has the room for them");
    }

    [GameData]
    [Test]
    public void EachAmountHasItsLine()
    {
        var r = new Rig(false, (1, 1234567), (3, 120), (9, 7));
        Assert.That(r.View.Lines.Select(l => (l.Name, l.Part)), Is.EqualTo(new[]
        {
            (CubeBillView.MesoLabel, false), (CubeBillView.MeratLabel, false), ("c98d", true), ("c98c", true), (CubeBillView.RedMeratLabel, false),
        }));
        Assert.That(r.View.Lines[0].Money, Does.Contain("1,234,567"));
        var w = (CubeBillWindow)r.Hand.Pc;
        var buy = w.PlaceOf(new((int)CubeBillSpot.Buy)).Value;
        Assert.That(buy.Y + buy.Height, Is.LessThan(w.Height), "the button stands under the last line");
        Assert.That(buy.Y, Is.GreaterThan(CubeBillWindow.LineY + r.View.Lines.Sum(l => CubeBillWindow.HighOf(l)) - 1));
        Assert.That(r.Hand.PcHost.Entity.height, Is.EqualTo(w.Height));
    }

    [GameData]
    [Test]
    public void ABillWithoutAmountsIsPaidAtOnceAndOpensNothing()
    {
        var r = new Rig(false, (1, 5));
        r.C.CloseAtOnce();
        r.Bill.RequestCubeBill(8);
        r.Sent.Clear();
        r.Answer();
        Assert.That((r.Bought, r.C.IsClosed), Is.EqualTo((new[] { 8 }, true)));
    }

    [GameData]
    [Test]
    public void ThePageFitsPhonesAndSwitchesForms()
    {
        var r = new Rig(true, (1, 1234567), (3, 120), (9, 7));
        r.Hand.PartsFit("five lines");
        Assert.That(r.Hand.Says(), Does.Contain("1,234,567"));
        r.Hand.Switch(false);
        Assert.That(((CubeBillWindow)r.Hand.Pc).View.Lines, Has.Count.EqualTo(5));
        r.Hand.Run(1);
        r.Hand.Click(CubeBillSpot.Buy);
        Assert.That(r.Bought, Is.EqualTo(new[] { 5 }));
    }

    [Test]
    public void ALongFrameCountsLittle()
    {
        var s = new SeenFirst();
        Assert.That(s.Meant(), Is.True, "nothing came: nothing to wait for");
        s.Come();
        Assert.That(s.Pass(30), Is.False, "nobody saw it during a long frame");
        Assert.That(s.Meant(), Is.False);
        for (int i = 0; i < 6; i++) s.Pass(0.1);
        Assert.That(s.Waits, Is.False);
        s.Rest();
        Assert.That((s.Unseen, s.Waits, s.Meant()), Is.EqualTo((false, true, false)));
        for (int i = 0; i < 4; i++) s.Pass(0.1);
        Assert.That(s.Meant(), Is.True);
    }
}
