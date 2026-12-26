using System;
using System.Linq;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A mouse on the drawn socket window, or a finger on its phone page, over the real controller.</summary>
sealed class SocketHand
{
    readonly ISocketController controller;
    double now;
    public readonly SocketWindowHost Pc;
    public readonly PhoneSocketHost Page;
    public SocketWindow W => Pc.Window;
    public PhoneSocketWindow P => Page.Window;
    public SocketWindowState State => Pc != null ? Pc.Window : Page.Window.State;
    public Player Player => Pc?.Player ?? Page.Player;

    public SocketHand(ISocketController c, BoardLook look, PhoneScreen? on = null, double text = 1)
    {
        controller = c;
        if (look == BoardLook.Desktop) { Pc = new SocketWindowHost(c); return; }
        Page = new PhoneSocketHost(c, new PhoneKit(new PhoneMetrics(on ?? PhonePartsTests.Phone, PhoneUpgradeWindow.LayoutWidth, text), new PhonePartsTests.Letters()));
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

    /// <summary>What the list shows, by item.</summary>
    public long[] Shown(int list)
    {
        if (!State.ListShown(list)) return Array.Empty<long>();
        var l = State.List(list);
        return Enumerable.Range(0, l.Count).Select(i => controller.ItemAt(SocketWindowState.BindingOf(l, i))?.Uid ?? 0).ToArray();
    }

    /// <summary>Clicks an item in one of the page's lists.</summary>
    public void Pick(int list, long uid)
    {
        int i = Array.IndexOf(Shown(list), uid);
        Assert.That(i, Is.GreaterThanOrEqualTo(0), $"list {list} has the item");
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
        if (Pc == null) { Tap(P.Bar, "page " + tab); return; }
        int i = State.Tabs.ToList().IndexOf(tab);
        Assert.That(i, Is.GreaterThanOrEqualTo(0), "the page has a tab");
        Click(SocketWindow.TabX + i * SocketWindow.TabStep + 40, SocketWindow.TabY + 15);
    }

    /// <summary>Clicks the cross of a filled socket.</summary>
    public void TakeOut(int socket)
    {
        if (Pc == null) { Tap(P.Item, "take out " + socket); return; }
        var (x, y) = W.PlaceOf(new SocketHit(SocketPart.Take, socket));
        Click(x + SocketWindow.TakeWidth / 2.0, y + SocketWindow.TakeHeight / 2.0);
    }

    /// <summary>The phone shows the button only where it can do something; on the desktop its place can always be clicked.</summary>
    public bool HasButton { get { if (Pc != null) return true; P.Settle(); return P.Materials.Find("submit") != null; } }

    /// <summary>Clicks the large button, whether it is lit or not.</summary>
    public void Press()
    {
        if (Pc == null) Tap(P.Materials, "submit");
        else Click(SocketWindow.ButtonX + 80, SocketWindow.ButtonY + 25);
    }

    /// <summary>The button as it is drawn.</summary>
    public bool Lit => Pc != null ? State.ButtonShown && State.ButtonOn : P.Materials.Find("submit") is { Off: false };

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
        foreach (var p in P.Areas.SelectMany(a => a.Parts.Concat(a.List?.Parts ?? Enumerable.Empty<PhonePart>())))
            if (p.Name == "submit" || p.Name.StartsWith("items ") || p.Name.StartsWith("list ") || p.Name.StartsWith("page ") || p.Name.StartsWith("take out "))
                Assert.That(Math.Min(p.Box.W, p.Box.H), Is.GreaterThanOrEqualTo(P.M.Tap), when + ": " + p.Name);
        var slots = P.Materials.Parts.Where(p => p.Name.StartsWith("material ") || p.Name is "submit" or "fee").ToList();
        for (int i = 0; i < slots.Count; i++)
            for (int k = i + 1; k < slots.Count; k++)
                if (!slots[i].Name.StartsWith(slots[k].Name) && !slots[k].Name.StartsWith(slots[i].Name))
                    Assert.That(Overlap(slots[i].Box, slots[k].Box), Is.False, $"{when}: {slots[i].Name} over {slots[k].Name}");
    }
    static bool Overlap(PhoneRect a, PhoneRect b) => a.X < b.Right && b.X < a.Right && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    /// <summary>The pad's button: it asks first, no sends nothing, and yes given twice counts once.</summary>
    public void PadAsksOnce(Func<int> sent)
    {
        var f = PadWalk.On(Pc);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(f.StandOn((int)SocketPart.Submit, 0), Is.True);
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
