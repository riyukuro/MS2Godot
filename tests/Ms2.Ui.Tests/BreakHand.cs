using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A mouse on the drawn dismantle or donation window, or a finger on its phone page with the bag inside it, over the real controller.</summary>
sealed class BreakHand
{
    public readonly BreakWindowHost Pc;
    public readonly PhoneBreakHost Page;
    public InventoryController Bag { get; private set; }
    double now;

    public BreakWindow W => Pc.Window;
    public PhoneBreakWindow P => Page.Window;
    public BreakWindowState State => Pc != null ? Pc.Window : Page.Window.State;
    public Player Player => Pc?.Player ?? Page.Player;

    public BreakHand(ItemBreakDialogController c, BoardLook look, PhoneScreen? on = null, double text = 1)
    {
        if (look == BoardLook.Desktop) { Pc = new BreakWindowHost(c); return; }
        Page = new PhoneBreakHost(c, new PhoneBreakWindow(new PhoneKit(new PhoneMetrics(on ?? PhonePartsTests.Phone, PhoneWorkWindow.LayoutWidth, text), new PhonePartsTests.Letters()), c.Kind));
        Page.Window.Clock = () => now;
        Page.Window.ShutBag = () => { if (Page.Window.Bag is { } b && !b.Controller.IsClosed) b.Controller.CloseAtOnce(); };
    }

    /// <summary>Opens the bag in the page, as the hud does.</summary>
    public void OpenBag(ItemBook book, UiModel model)
    {
        if (Page == null) return;
        Bag = new InventoryController { View = new InventoryView(book) };
        var (bag, host) = (Bag, new PhoneShopBagHost(Bag));
        P.ShowBag(host.Bag);
        bag.Unloaded += () => { host.Release(); P.BagGone(host.Bag); };
        (host.Player.StageW, host.Player.StageH) = (1280, 720);
        host.Player.Translate = k => k.TrimStart('$');
        Assert.That(new UiHost(host.Player, bag, model).Load(), Is.True);
        for (int i = 0; i < 5; i++) { host.Player.Tick(); bag.Process(); }
        P.Settle();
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
        var p = area.Find(name) ?? area.List?.Parts.FirstOrDefault(q => q.Name == name);
        Assert.That(p, Is.Not.Null, $"{name} in {area.Name}: {string.Join(", ", area.Parts.Concat(area.List?.Parts ?? []).Select(q => q.Name))}");
        return p;
    }

    public void Tap(PhoneArea area, string name)
    {
        var p = Part(area, name);
        bool still = area.Parts.Contains(p);
        if (!still) area.List.Show(p);
        var b = still ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset);
        P.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
        P.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
        now += 0.02;
        P.Settle();
    }

    public void Click(BreakPart part, int index = 0)
    {
        var b = W.BoxOf(part);
        var (x, y) = part is BreakPart.Item or BreakPart.Result or BreakPart.Preview ? W.PlaceOf(new(part, index)) : (b.X, b.Y);
        W.MouseDown(x + 10, y + 10);
        W.MouseUp(x + 10, y + 10);
    }

    public void Press() { if (Pc == null) Tap(P.Materials, "submit"); else Click(BreakPart.Submit); }
    public void Many() { if (Pc == null) Tap(P.Materials, "many"); else Click(BreakPart.Many); }

    /// <summary>The button as it is drawn.</summary>
    public bool Lit => Pc != null ? State.ButtonOn : !Part(P.Materials, "submit").Off;

    /// <summary>The slot of the bag that shows an item.</summary>
    public string BagSlot(long uid)
    {
        for (int i = 0; i < P.Bag.Slots; i++) if (Bag.ShownUidAt(i) == uid) return "slot " + i;
        Assert.Fail($"the bag shows item {uid}");
        return null;
    }

    /// <summary>Every part of the phone's page stands inside its area, what is tapped is large enough, and no two parts lie over each other.</summary>
    public void PartsFit(string when)
    {
        P.Settle();
        foreach (var a in P.Areas)
        {
            foreach (var p in a.Parts) Assert.That(a.Box.Has(p.Box), Is.True, $"{when}: {p.Name} in {a.Name}");
            foreach (var p in a.Parts.Concat(a.List?.Parts ?? []).Where(p => p.Tap != null)) Assert.That(Math.Min(p.Box.W, p.Box.H), Is.GreaterThanOrEqualTo(P.M.Tap), $"{when}: {p.Name} in {a.Name}");
            if (a.List == null) continue;
            foreach (var p in a.List.Parts) Assert.That(p.Box.X >= 0 && p.Box.Right <= a.List.View.W, Is.True, $"{when}: {p.Name} in the list of {a.Name}");
        }
        var kinds = P.Kinds.Box;
        Assert.That(P.Items.Box.Right <= kinds.X && kinds.Right <= P.Materials.Box.X && P.Item.Box.Right <= P.Items.Box.X, Is.True, when + ": the areas stand beside each other");
        var tapped = P.Materials.Parts.Where(p => p.Tap != null).ToList();
        for (int i = 0; i < tapped.Count; i++)
            for (int k = i + 1; k < tapped.Count; k++) Assert.That(Overlap(tapped[i].Box, tapped[k].Box), Is.False, $"{when}: {tapped[i].Name} over {tapped[k].Name}");
        if (P.Materials.List is { Parts.Count: > 0 } list)
            foreach (var p in tapped) Assert.That(Overlap(p.Box, list.View), Is.False, $"{when}: {p.Name} over the list");
    }
    static bool Overlap(PhoneRect a, PhoneRect b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
}
