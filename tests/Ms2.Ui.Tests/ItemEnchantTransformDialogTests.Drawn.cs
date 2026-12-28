using System.Linq;
using Ms2.Avm2;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The enchant transfer window as the engine draws it and as the phone's page, over the real controller.</summary>
public partial class ItemEnchantTransformDialogTests
{
    static Rig Drawn(BoardLook look, PhoneScreen? on = null, double text = 1, bool chosen = true)
    {
        var r = new Rig { Money = long.MaxValue };
        r.Add(1); r.Add(2);
        r.Load(look, on, text);
        if (chosen) { r.Hand.Pick(1); r.Hand.Run(1); }
        return r;
    }

    [GameData]
    [Test]
    public void ADoubleClickOnTheDrawnButtonTransfersOnce([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look, chosen: false);
        var h = r.Hand;
        h.Press();
        Assert.That((h.Lit, r.Sent.Count), Is.EqualTo((false, 0)));
        h.Pick(1); h.Pick(1);
        h.Run(1);
        Assert.That((h.State.Uid, h.Lit, r.Sent.Count), Is.EqualTo((1L, true, 0)));
        h.Press(); h.Press();
        h.Run(30); r.Now += 30_000;
        h.Press(); h.Pick(2);
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(new[] { "0100000000000000" }));
        Assert.That((h.State.Phase, h.State.Film, h.Lit), Is.EqualTo((BoardPhase.Chosen, -1, false)), "nothing is told before the answer");
        r.Gear.RemoveAt(0);
        r.C.OnTransformResult();
        h.Run(.1);
        Assert.That((h.State.Phase, h.Lit), Is.EqualTo((BoardPhase.Done, false)));
        h.Run(2);
        h.Press(); h.Press();
        h.Run(1);
        Assert.That((h.State.Phase, h.State.Uid, h.Lit, r.Sent.Count), Is.EqualTo((BoardPhase.Empty, 0L, false, 1)), "going on puts no other item on the board");
    }

    /// <summary>A server refuses without a word, for a full bag say. The item is still there then, and the window goes on; an item that is
    /// gone was taken, however late the answer comes.</summary>
    [GameData]
    [Test]
    public void ATransferRefusedWithoutAWordGivesTheButtonBack([Values] BoardLook look, [Values] bool taken)
    {
        var r = new Rig { Money = long.MaxValue };
        long now = 0;
        r.C.Clock = () => now;
        r.Add(1); r.Add(2);
        r.Load(look);
        r.C.Choose(1);
        r.Hand?.Run(1);
        r.C.OnSubmitTransform();
        now += ItemEnchantTransformDialogController.RefusedMs - 1;
        Assert.That(r.C.Waits, Is.EqualTo(BoardWait.Pay));
        if (taken) r.Gear.RemoveAt(0);
        now++;
        r.Hand?.Run(1);
        Assert.That((r.C.Waits, r.C.SubmitEnabled), Is.EqualTo((taken ? BoardWait.Pay : BoardWait.None, !taken)));
        if (r.Hand is { } h) Assert.That(h.Lit, Is.EqualTo(!taken));
        r.C.Choose(2);
        r.C.OnSubmitTransform();
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(taken ? new[] { "0100000000000000" } : new[] { "0100000000000000", "0200000000000000" }));
    }

    [GameData]
    [Test]
    public void TheDrawnBoardShowsTheRowsPriceAndItems([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        var s = r.Hand.State.Shown;
        Assert.That(s.Lines, Has.Count.EqualTo(r.C.Outputs.Count()));
        Assert.That(s.Fee, Does.Contain(r.Row.NeedMeso.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)));
        if (look == BoardLook.Phone) r.Hand.PriceHasItsCoin();
    }

    [GameData]
    [Test]
    public void ASoldItemLeavesTheDrawnTransfer([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        r.Gear.RemoveAt(0);
        r.C.BagChanged();
        r.Hand.Run(1);
        Assert.That((r.Hand.State.Phase, r.Hand.Lit, r.Hand.State.Items.Count), Is.EqualTo((BoardPhase.Empty, false, 1)));
        r.Hand.Press();
        Assert.That(r.Sent, Is.Empty);

        // it comes back, as a refund does: it is in the list and nobody has chosen it
        r.Add(1);
        r.C.BagChanged();
        r.Hand.Run(2);
        r.Hand.Press();
        Assert.That((r.Hand.State.Phase, r.Hand.State.Items.Count, r.Sent.Count), Is.EqualTo((BoardPhase.Empty, 2, 0)));
    }

    /// <summary>A phone's page fills the screen, so no window of the HUD lies over it.</summary>
    [GameData]
    [Test]
    public void OnlyThePhonesPageLiesOverTheHud([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look) =>
        Assert.That(Drawn(look).C.LoadLayer > CommonDepth.Dialog, Is.EqualTo(look == BoardLook.Phone));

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

    /// <summary>A window that another one replaces lets go of what it listens to, once, and a late answer or a moved item does nothing to it.</summary>
    [GameData]
    [Test]
    public void AReplacedWindowIsGoneForGood([Values] BoardLook look)
    {
        var r = new Rig { Money = long.MaxValue };
        r.Add(1); r.Add(2);
        r.Load(look);
        int gone = 0;
        r.C.Gone += () => gone++;
        r.C.Close();
        for (int i = 0; i < 120 && !r.C.IsClosed; i++) r.Player.Tick();
        Assert.That(r.C.IsClosed);
        r.C.BagChanged();
        r.C.OnTransformResult();
        Assert.That((gone, r.Sent.Count), Is.EqualTo((1, 0)));
    }

    [GameData]
    [Test]
    public void ATransferGoesOverIntoTheNextLook([Values] BoardLook from, [Values] BoardLook to, [Values] bool paid)
    {
        var r = new Rig { Money = long.MaxValue };
        r.Add(1); r.Add(2);
        r.Load(from);
        r.C.Choose(2);
        r.Hand?.Run(1);
        if (paid) r.C.OnSubmitTransform();
        var next = new Rig { C = new ItemEnchantTransformDialogController { TakeOver = r.C.Unanswered }, Money = long.MaxValue };
        next.Wire();
        next.Add(1); next.Add(2);
        r.C.Close();
        next.Load(to);
        next.Hand?.Run(1);
        Assert.That((next.C.Selected?.Uid, next.C.Waits), Is.EqualTo(((long?)2, paid ? BoardWait.Pay : BoardWait.None)));
        if (next.Hand is not { } h) return;
        Assert.That((h.State.Phase, h.State.Uid, h.Lit), Is.EqualTo((BoardPhase.Chosen, 2L, !paid)));
        h.Press();
        Assert.That(next.Sent, Has.Count.EqualTo(paid ? 0 : 1));
        next.C.OnTransformResult();
        h.Run(.1);
        Assert.That(h.State.Phase, Is.EqualTo(BoardPhase.Done));
    }

    [GameData]
    [Test]
    public void ThePadAsksBeforeATransfer()
    {
        var r = Drawn(BoardLook.Desktop);
        r.Hand.PadAsksOnce(() => r.Sent.Count);
    }

    [GameData]
    [Test]
    public void EveryPartOfTheTransferPageFits([Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = Drawn(BoardLook.Phone, BoardHand.Screens[screen], text, chosen: false);
        var h = r.Hand;
        h.PartsFit("empty");
        h.Pick(1); h.Run(1);
        h.PartsFit("chosen");
        Assert.That(Enumerable.Range(0, System.Math.Min(BoardWindow.MostOutputs, h.State.Shown.Lines.Count)).All(i => h.P.Item.Find("result " + i) != null), Is.True);
        h.Press();
        r.C.OnTransformResult();
        h.Run(2);
        h.PartsFit("done");
    }

    /// <summary>With the button held the movie still explains every part the mouse comes to; only the pressed part loses its tooltip.</summary>
    [GameData]
    [Test]
    public void TheTooltipsWithAHeldButtonAreTheMovies()
    {
        Rig Of(BoardLook look) { var r = new Rig(); r.Add(1); r.Add(2); r.Load(look); return r; }
        var (movie, native) = (Of(BoardLook.Movie), Of(BoardLook.Desktop));
        HeldTooltips.AreTheMovies(movie.Host, native.Host, native.Hand.Pc, 1043, 641);
    }
}
