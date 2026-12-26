using System;
using System.Linq;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A mouse on the drawn lapenshard window, or a finger on its phone page, over the real controller.</summary>
sealed class LapenshardHand
{
    readonly ILapenshardController controller;
    double now;
    public readonly LapenshardWindowHost Pc;
    public readonly PhoneLapenshardHost Page;
    public LapenshardWindow W => Pc.Window;
    public PhoneLapenshardWindow P => Page.Window;
    public LapenshardWindowState State => Pc != null ? Pc.Window : Page.Window.State;
    public Player Player => Pc?.Player ?? Page.Player;

    public LapenshardHand(ILapenshardController c, BoardLook look, PhoneScreen? on = null, double text = 1)
    {
        controller = c;
        if (look == BoardLook.Desktop) { Pc = new LapenshardWindowHost(c); return; }
        Page = new PhoneLapenshardHost(c, new PhoneKit(new PhoneMetrics(on ?? PhonePartsTests.Phone, PhoneUpgradeWindow.LayoutWidth, text), new PhonePartsTests.Letters()));
        Page.Window.Clock = () => now;
    }

    public void Run(double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 1 / 60.0)
        {
            now += 1 / 60.0;
            if (Pc != null) W.Advance(1 / 60.0); else P.Advance(1 / 60.0);
        }
        Page?.Window.Settle();
    }

    PhonePart Part(PhoneArea area, string name)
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
    void RightClick(double x, double y) { W.RightDown(x, y); W.RightUp(x, y); }

    /// <summary>What the list shows, by the keys of its items.</summary>
    public long[] Shown(int list)
    {
        if (!State.ListShown(list)) return Array.Empty<long>();
        var l = State.List(list);
        return Enumerable.Range(0, l.Count).Select(i => LapenshardSystemController.KeyOf(controller.ItemAt(LapenshardWindowState.BindingOf(l, i)))).ToArray();
    }

    int At(int list, long key)
    {
        int i = Array.IndexOf(Shown(list), key);
        Assert.That(i, Is.GreaterThanOrEqualTo(0), $"list {list} has the item");
        return i;
    }

    /// <summary>Clicks an item in one of the fusion page's lists.</summary>
    public void Pick(int list, long key)
    {
        int i = At(list, key);
        if (Pc == null)
        {
            if (P.List != list) Tap(P.Items, "list " + list);
            Tap(P.Items, "items " + i);
            return;
        }
        var (x, y) = W.SlotPlace(list, i);
        Click(x + 30, y + 30);
    }

    public void Turn(int tab)
    {
        if (Pc == null) Tap(P.Bar, "page " + tab);
        else Click(LapenshardWindow.TabX + tab * LapenshardWindow.TabStep + 40, LapenshardWindow.TabY + 15);
    }

    /// <summary>Puts a lapenshard of the bag on: a right click, or the button of what is picked.</summary>
    public void PutOn(long uid)
    {
        int i = At(0, uid);
        if (Pc == null)
        {
            if (P.Picked != uid) Tap(P.Items, "items " + i);
            Tap(P.Materials, "equip");
            return;
        }
        var (x, y) = W.SlotPlace(0, i);
        RightClick(x + 30, y + 30);
    }

    /// <summary>The slot itself, counted from 0.</summary>
    public void TapSlot(int index) => Tap(P.Item, "worn " + index);
    public void TapItem(long uid) => Tap(P.Items, "items " + At(0, uid));

    public void TakeOff(int index)
    {
        if (Pc == null)
        {
            if (P.Picked != -index - 1) TapSlot(index);
            Tap(P.Materials, "take off");
            return;
        }
        var (x, y) = W.PlaceOf(new LapenHit(LapenPart.Take, index));
        Click(x + 11, y + 11);
    }

    /// <summary>The large button, lit or not.</summary>
    public void Press()
    {
        if (Pc != null) { Click(LapenshardWindow.ButtonX + 80, LapenshardWindow.ButtonY + 25); return; }
        P.Settle();
        if (P.Materials.Find("submit") != null) Tap(P.Materials, "submit");
    }

    /// <summary>The button as it is drawn.</summary>
    public bool Lit { get { if (Pc != null) return State.ButtonShown && State.ButtonOn; P.Settle(); return P.Materials.Find("submit") is { Off: false }; } }

    /// <summary>Every part of the phone's page stands inside its area, none over another, and what is tapped is large enough for a finger.</summary>
    public void PartsFit(string when)
    {
        P.Settle();
        foreach (var a in P.Areas)
        {
            foreach (var p in a.Parts) Assert.That(a.Box.Has(p.Box), Is.True, $"{when}: {p.Name} in {a.Name}");
            if (a.List == null) continue;
            foreach (var p in a.List.Parts) Assert.That(p.Box.X >= 0 && p.Box.Right <= a.List.View.W, Is.True, $"{when}: {p.Name} in the list of {a.Name}");
        }
        foreach (var p in P.Areas.SelectMany(a => a.Parts.Concat(a.List?.Parts ?? Enumerable.Empty<PhonePart>())))
            if (p.Name is "submit" or "equip" or "take off" or "quick slot" || new[] { "items ", "list ", "page ", "worn " }.Any(p.Name.StartsWith))
                Assert.That(Math.Min(p.Box.W, p.Box.H), Is.GreaterThanOrEqualTo(P.M.Tap), when + ": " + p.Name);
        foreach (var own in new[]
        {
            P.Item.Parts.Where(p => p.Name.StartsWith("worn ") || p.Name.StartsWith("color ")).ToList(),
            P.Materials.Parts.Where(p => p.Name.StartsWith("material ") || p.Name is "submit" or "fee" or "equip" or "take off" or "quick slot").ToList(),
        })
            for (int i = 0; i < own.Count; i++)
                for (int k = i + 1; k < own.Count; k++)
                    if (!own[i].Name.StartsWith(own[k].Name) && !own[k].Name.StartsWith(own[i].Name))
                        Assert.That(Overlap(own[i].Box, own[k].Box), Is.False, $"{when}: {own[i].Name} over {own[k].Name}");
    }
    static bool Overlap(PhoneRect a, PhoneRect b) => a.X < b.Right && b.X < a.Right && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    /// <summary>The pad's button: it asks first, no sends nothing, and yes given twice counts once.</summary>
    public void PadAsksOnce(Func<int> sent)
    {
        var f = PadWalk.On(Pc);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(f.StandOn((int)LapenPart.Submit, 0), Is.True);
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
