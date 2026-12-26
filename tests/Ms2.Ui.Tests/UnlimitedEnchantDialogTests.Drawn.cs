using System;
using System.Linq;
using Ms2.Avm2;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The limit break window as the engine draws it and as the phone's page, over the real controller.</summary>
public partial class UnlimitedEnchantDialogTests
{
    /// <summary>A window with two items, the first of them on the board.</summary>
    static Rig Drawn(BoardLook look, PhoneScreen? on = null, double text = 1, bool chosen = true)
    {
        var r = new Rig();
        r.Add(1, r.LimitGrade, 0); r.Add(2, r.LimitGrade, 0);
        r.Load(look, on, text);
        if (!chosen) return r;
        r.Hand.Pick(1);
        r.Answer(0, 1, NoMaterials);
        r.Hand.Run(1);
        r.Sent.Clear();
        return r;
    }

    [GameData]
    [Test]
    public void ADoubleClickOnTheDrawnButtonPaysOnce([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look, chosen: false);
        var h = r.Hand;
        Assert.That(h.Lit, Is.False, "nothing is chosen");
        h.Press();
        h.Pick(1); h.Pick(1);
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(new[] { Ask(1) }));
        Assert.That(h.State.Shown, Is.Null, "no price before the answer");
        r.Answer(0, 1, NoMaterials);
        h.Run(1);
        r.Sent.Clear();
        h.Press(); h.Press();
        h.Run(30);
        h.Press(); h.Pick(2);
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(new[] { Pay(1) }));
        r.Answer(1, 2);
        Assert.That((h.State.Phase, h.State.Film, h.Lit), Is.EqualTo((BoardPhase.Chosen, -1, false)), "nothing is told before the item's own answer");
        r.Answer(1, 1);
        h.Run(.1);
        Assert.That((h.State.Phase, h.State.Film > 0, h.Lit), Is.EqualTo((BoardPhase.Done, true, false)));
        h.Press();
        h.Run(2);
        r.Sent.Clear();
        h.Press(); h.Press();
        Assert.That(r.Sent.Select(Hex), Is.SubsetOf(new[] { Ask(1) }), "going on asks for the next price and pays nothing");
        Assert.That(r.Sent, Has.Count.LessThanOrEqualTo(1));
    }

    /// <summary>A server leaves the first choice after a result unanswered, since the client's own window sends one by itself. The drawn
    /// window sends it too, once and with the result still shown, so that the player's own next choice is heard.</summary>
    [GameData]
    [Test]
    public void TheFirstChoiceAfterAResultIsHeard([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values] bool answers)
    {
        var r = Drawn(look);
        r.Inv[1].Record = null;                             // the answer's empty body leaves the item its values
        r.Hand.Press();
        r.Answer(1, 1);
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(new[] { Pay(1), Ask(1) }));
        if (answers) r.Answer(0, 1, NoMaterials);           // a server that does answer it
        r.Hand.Run(3);
        Assert.That((r.Hand.State.Phase, r.Hand.Lit, r.C.Waits, r.Sent.Count), Is.EqualTo((BoardPhase.Done, true, BoardWait.None, 2)), "the result stays");
        r.Hand.Press();
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(new[] { Pay(1), Ask(1), Ask(1) }));
        r.Answer(0, 1, NoMaterials);
        Assert.That((r.Hand.State.Phase, r.C.Target.Uid), Is.EqualTo((BoardPhase.Chosen, 1L)));
        r.Answer(1, 1);                                     // nothing was paid for
        Assert.That((r.Hand.State.Phase, r.Sent.Count), Is.EqualTo((BoardPhase.Chosen, 3)));
    }

    [GameData]
    [Test]
    public void AnItemAtItsLastGradeIsNotAskedForAgain([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        r.Hand.Press();
        r.Inv[1].Record = null;
        r.Inv[1].UnlimitedEnchantLevel = r.MaxGrade;
        r.Answer(1, 1);
        r.Hand.Run(3);
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(new[] { Pay(1) }));
        Assert.That((r.Hand.State.Phase, r.Notices.Count), Is.EqualTo((BoardPhase.Done, 0)), "and no notice beside the result");
    }

    [GameData]
    [Test]
    public void ARefusedLimitBreakGivesTheDrawnButtonBack([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        var h = r.Hand;
        h.Press();
        h.Run(1);
        r.Refuse(2);
        h.Run(1);
        Assert.That((h.State.Phase, h.Lit, r.Stored.Count), Is.EqualTo((BoardPhase.Chosen, true, 0)));
        Assert.That(r.Notices, Has.Count.EqualTo(1));
        h.Press();
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(new[] { Pay(1), Pay(1) }), "once for each press");
    }

    /// <summary>The materials and the price on the board are those of the server's answer, with separators in the price.</summary>
    [GameData]
    [Test]
    public void TheDrawnBoardShowsWhatTheServerSent([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look, chosen: false);
        // the global server names the price itself, the Korean one leaves it to the count of the mesos
        bool global = r.T("s_itemenchant_fee") == "";
        if (global) r.C.Profile = Ms2.Net.ProtocolProfile.Gms2;
        r.ByTag[UnlimitedEnchantDialogController.MesoTag] = 1500;
        r.Hand.Pick(1);
        var body = Body(0, 1, w => { w.WriteByte(1); w.WriteInt(0); w.WriteInt(global ? 101 : UnlimitedEnchantDialogController.MesoTag); w.WriteInt(4000); },
            out var p, global ? 2_500_000 : null);
        r.C.OnPacket(p, body);
        r.Hand.Run(1);
        var s = r.Hand.State.Shown;
        Assert.That((s.Uid, s.Lines.Count), Is.EqualTo((1L, 1)));
        Assert.That(r.C.Fee, Is.EqualTo(2_500_000));
        Assert.That(s.Fee, Does.Contain("2,500,000"), "the price is on the board, with global data too");
        if (look == BoardLook.Phone) r.Hand.PriceHasItsCoin();
        Assert.That(s.Lines[0].Text, Does.Contain("4,000").Or.Contain("4000"));
    }

    /// <summary>A limit break item keeps its name and every refusal has words, with data that has no text for either too.</summary>
    [GameData]
    [Test]
    public void ALimitBreakItemHasANameAndARefusalHasWords([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look, chosen: false);
        r.Inv[1].UnlimitedEnchantLevel = 1;
        string plain = r.Model.Tables.ItemName(r.Id);
        r.Hand.Pick(1);
        r.Answer(0, 1);
        r.Hand.Run(1);
        var s = r.Hand.State.Shown;
        Assert.That(plain, Is.Not.Empty);
        Assert.That(s.Name, Does.Contain("*1 " + plain));
        Assert.That(s.ResultName, Does.Contain(plain));
        foreach (short code in new short[] { 1, 2, 3, 5, 4 })
        {
            r.Notices.Clear();
            r.Refuse(code);
            Assert.That(r.Notices, Has.Count.EqualTo(1).And.All.Not.Empty, "refusal " + code);
        }
    }

    /// <summary>A phone's page stays at the screen's corner while the talk that opened it goes on; the desktop's window stands beside the talk.</summary>
    [GameData]
    [Test]
    public void ATalkDoesNotMoveThePhonesPage([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        (r.C.LowerCutGlobalY, r.C.IllustGlobalX) = (() => 700, () => 640);
        r.C.Layout(r.Player.StageW, r.Player.StageH);
        var at = (Rt.ToNumber(r.Host.Get(r.Host.Entity, "x")), Rt.ToNumber(r.Host.Get(r.Host.Entity, "y")));
        Assert.That(at == (0d, 0d), Is.EqualTo(look == BoardLook.Phone), $"{at}");
    }

    [GameData]
    [Test]
    public void ASoldItemLeavesTheDrawnBoard([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        r.Bag.RemoveAt(0); r.Inv.Remove(1);
        r.C.BagChanged();
        r.Hand.Run(1);
        Assert.That((r.Hand.State.Phase, r.Hand.Lit, r.Hand.State.Items.Count), Is.EqualTo((BoardPhase.Empty, false, 1)));
        r.Hand.Press();
        Assert.That(r.Sent, Is.Empty);

        // it comes back, as a refund does: it is in the list and nobody has chosen it
        r.Add(1, r.LimitGrade, 0);
        r.C.BagChanged();
        r.Hand.Run(2);
        r.Hand.Press();
        Assert.That((r.Hand.State.Phase, r.Hand.State.Items.Count, r.C.Target == null, r.Sent.Count), Is.EqualTo((BoardPhase.Empty, 2, true, 0)));
    }

    /// <summary>A turned phone or the original look goes on with what is on the board and with a payment that is out.</summary>
    [GameData]
    [Test]
    public void APaymentGoesOverIntoTheNextLook(
        [Values] BoardLook from, [Values] BoardLook to, [Values] bool paid)
    {
        var r = new Rig();
        r.Add(1, r.LimitGrade, 0);
        r.Load(from);
        r.Board(1, NoMaterials);
        r.Sent.Clear();
        r.Hand?.Run(1);
        if (paid) r.C.SendLimitBreak(1, 1);
        var next = new Rig { C = new UnlimitedEnchantDialogController { TakeOver = r.C.Unanswered } };
        next.Wire();
        next.Add(1, next.LimitGrade, 0);
        r.C.Redrawn = true;
        r.C.Close();
        next.Load(to);
        next.Hand?.Run(1);
        Assert.That((next.C.Target?.Uid, next.C.Waits, next.Sent.Count), Is.EqualTo(((long?)1, paid ? BoardWait.Pay : BoardWait.None, 0)));
        if (next.Hand is not { } h) return;
        Assert.That((h.State.Phase, h.State.Uid, h.Lit), Is.EqualTo((BoardPhase.Chosen, 1L, !paid)));
        h.Press();
        Assert.That(next.Sent.Select(Hex), Is.EqualTo(paid ? Array.Empty<string>() : new[] { Pay(1) }));
        next.Answer(1, 1);
        h.Run(.1);
        Assert.That((h.State.Phase, next.Stored.Count), Is.EqualTo((BoardPhase.Done, 1)));
    }

    [GameData]
    [Test]
    public void ThePadAsksBeforeALimitBreak()
    {
        var r = Drawn(BoardLook.Desktop);
        r.Hand.PadAsksOnce(() => r.Sent.Count);
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(new[] { Pay(1) }));
    }

    [GameData]
    [Test]
    public void EveryPartOfTheLimitBreakPageFits([Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = Drawn(BoardLook.Phone, BoardHand.Screens[screen], text, chosen: false);
        var h = r.Hand;
        h.PartsFit("empty");
        h.Pick(1);
        r.Answer(0, 1, w =>
        {
            w.WriteByte(BoardWindow.MostMaterials);
            for (int i = 0; i < BoardWindow.MostMaterials; i++) { w.WriteInt(0); w.WriteInt(UnlimitedEnchantDialogController.MesoTag); w.WriteInt(123456); }
        });
        h.Run(1);
        h.PartsFit("chosen");
        Assert.That(Enumerable.Range(0, h.State.Shown.Lines.Count).All(i => h.P.Materials.Find("material " + i) != null), Is.True);
        h.Press();
        r.Answer(1, 1);
        h.Run(2);
        h.PartsFit("done");
    }
}
