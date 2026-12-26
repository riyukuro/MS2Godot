using System;
using System.Linq;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public enum BoardLook { Movie, Desktop, Phone }

/// <summary>A mouse on the drawn limit break or transfer window, or a finger on its phone page, over the real controller.</summary>
sealed class BoardHand
{
    public static readonly PhoneScreen[] Screens = { new(1280, 720, 267), new(2400, 1080, 400), new(3120, 1440, 512) };

    readonly IBoardController controller;
    double now;
    public readonly BoardWindowHost Pc;
    public readonly PhoneBoardHost Page;
    public BoardWindow W => Pc.Window;
    public PhoneBoardWindow P => Page.Window;
    public BoardWindowState State => Pc != null ? Pc.Window : Page.Window.State;
    public Player Player => Pc?.Player ?? Page.Player;

    public BoardHand(IBoardController c, BoardLook look, PhoneScreen? on = null, double text = 1)
    {
        controller = c;
        if (look == BoardLook.Desktop) Pc = new BoardWindowHost(c);
        else Page = new PhoneBoardHost(c, new PhoneBoardWindow(
            new PhoneKit(new PhoneMetrics(on ?? PhonePartsTests.Phone, PhoneUpgradeWindow.LayoutWidth, text), new PhonePartsTests.Letters()), c.Board));
        if (Page != null) Page.Window.Clock = () => now;
    }

    public void Run(double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 1 / 60.0)
        {
            now += 1 / 60.0;
            if (Pc != null) W.Advance(1 / 60.0); else P.Advance(1 / 60.0);
        }
        P0()?.Settle();
    }
    PhoneBoardWindow P0() => Page?.Window;

    public PhonePart Part(PhoneArea area, string name)
    {
        P.Settle();
        var p = area.Find(name);
        Assert.That(p, Is.Not.Null, name + " is there");
        return p;
    }

    void Tap(PhoneArea area, string name)
    {
        var p = Part(area, name);
        bool still = area.Parts.Contains(p);
        if (!still) area.List.Show(p);
        var b = still ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset);
        P.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
        P.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
        P.Settle();
    }

    void Click(double x, double y) { W.MouseDown(x, y); W.MouseUp(x, y); }

    /// <summary>Clicks the item in the list.</summary>
    public void Pick(long uid)
    {
        int i = State.Items.ToList().FindIndex(b => controller.ItemAt(b) == uid);
        Assert.That(i, Is.GreaterThanOrEqualTo(0), "the list has the item");
        if (Pc == null) { Tap(P.Items, "items " + i); return; }
        var (x, y) = BoardWindow.SlotPlace(i);
        Click(x + 30, y + 30);
    }

    /// <summary>Clicks the large button, whether it is lit or not.</summary>
    public void Press()
    {
        if (Pc == null) Tap(P.Materials, "submit");
        else Click(BoardWindow.ButtonX + 80, BoardWindow.ButtonY + 25);
    }

    /// <summary>The button as it is drawn.</summary>
    public bool Lit => Pc != null ? State.ButtonOn : !Part(P.Materials, "submit").Off;

    /// <summary>Every part of the phone's page stands inside its area and what is tapped is large enough for a finger.</summary>
    public void PartsFit(string when)
    {
        P.Settle();
        foreach (var a in P.Areas)
        {
            foreach (var p in a.Parts) Assert.That(a.Box.Has(p.Box), Is.True, $"{when}: {p.Name} in {a.Name}");
            if (a.List == null) continue;
            foreach (var p in a.List.Parts) Assert.That(p.Box.X >= 0 && p.Box.Right <= a.List.View.W, Is.True, $"{when}: {p.Name} in the list of {a.Name}");
        }
        Assert.That(Part(P.Materials, "submit").Box.H, Is.GreaterThanOrEqualTo(P.M.Tap), when);
        foreach (var p in P.Items.List?.Parts.Where(p => p.Name.StartsWith("items ")) ?? Enumerable.Empty<PhonePart>())
            Assert.That(Math.Min(p.Box.W, p.Box.H), Is.GreaterThanOrEqualTo(P.M.Tap), when + ": " + p.Name);
        // no two parts of one area that hold something lie over each other
        var slots = P.Materials.Parts.Where(p => p.Name.StartsWith("material ") || p.Name is "submit" or "fee").ToList();
        for (int i = 0; i < slots.Count; i++)
            for (int k = i + 1; k < slots.Count; k++)
                if (!slots[i].Name.StartsWith(slots[k].Name) && !slots[k].Name.StartsWith(slots[i].Name))
                    Assert.That(Overlap(slots[i].Box, slots[k].Box), Is.False, $"{when}: {slots[i].Name} over {slots[k].Name}");
    }
    static bool Overlap(PhoneRect a, PhoneRect b) => a.X < b.Right && b.X < a.Right && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    /// <summary>The page's price has its coin: behind the number, in the panel, and both in its middle.</summary>
    public void PriceHasItsCoin()
    {
        var fee = Part(P.Materials, "fee");
        Assert.That(fee.Icons.Select(i => i.Name), Is.EqualTo(new[] { "export_common_icon_meso" }));
        var coin = fee.Icons[0].Box;
        var box = P.Materials.Box;
        Assert.That(box.Has(fee.Box) && box.Has(coin), Is.True, "in the panel");
        Assert.That(coin.X, Is.GreaterThan(fee.Box.Right), "behind the number");
        Assert.That((fee.Box.X + coin.Right) / 2.0, Is.EqualTo(box.X + box.W / 2.0).Within(3), "in the middle");
    }

    /// <summary>The pad's button: it asks first, no sends nothing, and yes given twice counts once.</summary>
    public void PadAsksOnce(Func<int> sent)
    {
        var f = PadWalk.On(Pc);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(f.StandOn((int)BoardPart.Submit, 0), Is.True);
        int before = sent();
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, f.Menu.At, sent() - before), Is.EqualTo((true, 0, 0)), "it asks, and stands on no");
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, sent() - before), Is.EqualTo((false, 0)), "no");
        f.Act(PadAct.Confirm); f.Move(0, 1); f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, sent() - before), Is.EqualTo((false, 1)), "yes");
        f.Act(PadAct.Confirm); f.Act(PadAct.Confirm);
        Assert.That(sent() - before, Is.EqualTo(1), "nothing more while it is out");
    }
}
