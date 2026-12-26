using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A plain window over its controller, as the desktop's or as the phone's page, pressed as a player presses it.</summary>
sealed class PlainBench<TController, TWindow, TPhone, TModel>
    where TController : PlainController<TModel> where TWindow : PlainWindow<TModel> where TPhone : PhonePlainWindow<TModel> where TModel : PlainModel, new()
{
    public readonly TController C;
    public readonly TWindow Pc;
    public readonly TPhone Phone;
    public readonly NativeWindowHost Host;
    public double Now = 100;
    public TModel Model => C.Native;

    public PlainBench(TController c, UiModel model, Func<TController, PlainWindowHost<TWindow, TModel>> desktop, Func<PhoneKit, TPhone> page, bool phone,
        double text = 1, PhoneScreen? screen = null)
    {
        C = c;
        if (phone)
        {
            Phone = page(new PhoneKit(new PhoneMetrics(screen ?? PhonePartsTests.Phone, PhonePlainWindow.LayoutWidth, text), new PhonePartsTests.Letters()));
            Phone.Clock = () => Now;
            Phone.Translate = k => model.Tables?.Common(k.TrimStart('$')) ?? k;
            Host = PhonePlainHost.Over(c, Phone);
        }
        else { var h = desktop(c); (Host, Pc) = (h, h.Window); }
        (Host.Player.StageW, Host.Player.StageH) = (1920, 1080);
        Host.Player.Translate = k => model.Tables?.Common(k.TrimStart('$')) ?? k;
        Assert.That(new UiHost(Host.Player, C, model).Load(), Is.True);
        Settle();
    }

    public void Settle() { for (int i = 0; i < 10; i++) Host.Advance(0.05); Phone?.Settle(); Pc?.TakeDirty(); }

    public void Press(double x, double y, int times = 1)
    {
        for (int i = 0; i < times; i++) { Pc.MouseDown(x, y); Pc.MouseUp(x, y); }
    }
    public void Press(in ChatRect r, int times = 1) => Press(r.X + r.W / 2, r.Y + r.H / 2, times);

    /// <summary>A part of the page by its name, with its place on the screen; null for none.</summary>
    public (PhonePart Part, PhoneRect Box)? Find(string name)
    {
        Phone.Settle();
        foreach (var area in Phone.Areas)
            if (area.Find(name) is { } p)
                return (p, area.Parts.Contains(p) ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset));
        return null;
    }

    /// <summary>A press on the middle of a part; a part of a list is scrolled into view first, as a player does.</summary>
    public void Tap(string name, int times = 1)
    {
        foreach (var area in Phone.Areas)
            if (area.List?.Find(name) is { } listed) area.List.Show(listed);
        var found = Find(name);
        Assert.That(found, Is.Not.Null, name + " is there");
        var b = found.Value.Box;
        for (int i = 0; i < times; i++)
        {
            Phone.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
            Phone.Settle();
            Phone.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
            Now += 0.05;
        }
        Now++;
        Phone.Settle();
    }

    public string Words => string.Join("|", Phone.Areas.SelectMany(static a => a.Parts.Concat(a.List?.Parts ?? Enumerable.Empty<PhonePart>())).SelectMany(static p => p.Texts).Select(static t => t.Text));

    /// <summary>Each place the pad stands on is where a press finds that part, all are reached, and a resting one costs nothing.</summary>
    public PadFocus Pad()
    {
        var f = PadWalk.On(Host);
        foreach (var p in PadWalk.Places(Host))
        {
            var hit = Pc.HitTest(p.MiddleX, p.MiddleY);
            Assert.That((hit.Part, hit.Index), Is.EqualTo((p.Kind, p.Index)), p.ToString());
        }
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        return f;
    }

    /// <summary>The page's own rules: a target is large enough, inside the screen's safe part, and no two lie over each other.</summary>
    public void FitsFingers()
    {
        Phone.Settle();
        var m = Phone.Kit.M;
        foreach (var area in Phone.Areas)
        {
            var parts = area.Parts.Where(static p => p.Clicks).ToList();
            foreach (var p in parts)
            {
                Assert.That(Math.Min(p.Box.W, p.Box.H), Is.GreaterThanOrEqualTo(m.Tap), p.Name);
                Assert.That(p.Box.X >= m.SafeLeft && p.Box.Right <= m.Screen.Width - m.SafeRight && p.Box.Y >= 0 && p.Box.Bottom <= m.Screen.Height, Is.True, $"{p.Name} at {p.Box}");
            }
            for (int i = 0; i < parts.Count; i++)
                for (int k = 0; k < i; k++)
                    Assert.That(parts[i].Box.X >= parts[k].Box.Right || parts[k].Box.X >= parts[i].Box.Right || parts[i].Box.Y >= parts[k].Box.Bottom || parts[k].Box.Y >= parts[i].Box.Bottom,
                        Is.True, $"{parts[i].Name} over {parts[k].Name}");
        }
    }
}
