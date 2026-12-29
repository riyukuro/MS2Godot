using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A plain window over its controller, as the desktop's or as the phone's page, pressed as a player presses it.</summary>
sealed class PlainBench<TController, TWindow, TPhone, TModel>
    where TController : UiController, IPlainOwner<TModel> where TWindow : PlainWindow<TModel> where TPhone : PhonePlainWindow<TModel> where TModel : PlainModel, new()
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

    public void Settle() { for (int i = 0; i < 10; i++) Host.Advance(0.05); Phone?.Settle(); Pc?.TakeMarks(); }

    public void Press(double x, double y, int times = 1)
    {
        for (int i = 0; i < times; i++) { Pc.MouseDown(x, y); Pc.MouseUp(x, y, false); }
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

    sealed class OneFile(string text) : ICharacterFolder
    {
        public string Read(string file) => text;
        public void Write(string file, string to) { }
    }

    /// <summary>On every stage, those of a small screen and of a large interface too, the whole window is seen, with what stands out
    /// above it, also when it is at an edge; its parts take the mouse where they are drawn, and a stage with room for it has
    /// it in its own size.</summary>
    public void StaysWhole()
    {
        var p = Host.Player;
        var (w, h) = (Pc.Width, Pc.Height);
        void Whole(string when)
        {
            var (l, t) = Host.Entity.LocalToGlobal(0, -Model.Above);
            var (r, b) = Host.Entity.LocalToGlobal(w, h);
            Assert.That(l >= -.01 && t >= -.01 && r <= p.StageW + .01 && b <= p.StageH + .01, Is.True, $"{when}: {l:F1},{t:F1} to {r:F1},{b:F1} on {p.StageW:F0}x{p.StageH:F0}");
        }
        void Size(double sw, double sh) { var (ow, oh) = (p.StageW, p.StageH); (p.StageW, p.StageH) = (sw, sh); C.Resize(ow, oh, sw, sh); Settle(); }
        PlaceHit Under(double x, double y)
        {
            var (sx, sy) = Host.Entity.LocalToGlobal(x, y);
            p.MouseMove(sx, sy);
            Settle();
            return Pc.Hover;
        }

        Assert.That(Model.Fit, Is.EqualTo(1), "the original's size on a full HD stage");
        Whole("opened");
        // the middle of the close button: an edge may be a hair off on a stage that draws the window smaller
        var (cx, cy, found) = (0.0, 0.0, 0);
        for (double y = 1; y < h; y += 4) for (double x = 1; x < w; x += 4) if (Pc.HitTest(x, y).Part == WindowPart.Close) { cx += x; cy += y; found++; }
        Assert.That(found, Is.GreaterThan(0), "it has a close button");
        (cx, cy) = (cx / found, cy / found);
        // full HD and 2560x1440 at 150 and 200 %, small screens, and one that is too narrow alone
        foreach (var (sw, sh) in new[] { (1280.0, 720.0), (960, 540), (2560 / 1.5, 960), (640, 360), (1024, 768), (1200, 1080), (1920, 1080), (3840, 2160) })
        {
            Size(sw, sh);
            Assert.That(Model.Fit, sw >= w + 8 && sh >= h + 3 * Model.Above + 8 ? Is.EqualTo(1) : sw < w || sh < h ? Is.LessThan(1) : Is.LessThanOrEqualTo(1), $"{sw:F0}x{sh:F0}");
            Whole("on the new stage");
            Assert.That(Under(cx, cy).Part, Is.EqualTo(WindowPart.Close), "the mouse finds the close button where it is drawn");
            foreach (double edge in new[] { -5000.0, 5000 })
            {
                (Host.Entity.x, Host.Entity.y) = (edge, edge);
                C.Layout(sw, sh);
                if (Model.Fit < 1) Whole("left at an edge");
            }
        }
        // where the player left it: that place is kept, as the client does, whose windows go below the stage by up to their lower half
        var saved = new DialogSettings(C.TypeName);
        DialogTransform.Write(saved, 500, 340, false, 1280, 720);
        C.Host.Folder = new OneFile(saved.ToString());
        Size(1280, 720);
        (C.Host.ClientStageW, C.Host.ClientStageH) = (1280, 720);
        C.LoadTransform();
        C.Layout(1280, 720);
        if (Model.Fit < 1)
        {
            Assert.That(Host.Entity.x, Is.EqualTo(Math.Min(500, 1280 - w * Model.Fit)).Within(1), "opened at its saved place");
            Assert.That(Host.Entity.y, Is.EqualTo(Math.Min(340, 720 - h * Model.Fit / 2)).Within(1), "opened at its saved place");
        }
        Settle();
        Under(cx, cy);
        p.MouseButton(true); p.MouseButton(false);
        Settle();
        Assert.That(C.IsClosed, Is.True, "the close button closes");
    }

    /// <summary>The parts of a list whose names begin so leave the same room on its left as on its right, to the pixel: all of them together, or each row of them.</summary>
    public void KeepsSides(string name, bool eachRow = false)
    {
        Phone.Settle();
        int seen = 0;
        foreach (var list in Phone.Areas.Select(static a => a.List).Where(static l => l != null))
            foreach (var row in list.Parts.Where(p => p.Name.StartsWith(name)).GroupBy(p => eachRow ? p.Box.Y : 0))
            {
                int left = row.Min(static p => p.Box.X), right = list.View.W - row.Max(static p => p.Box.Right);
                Assert.That(Math.Abs(left - right), Is.LessThanOrEqualTo(1), $"{name} on {Phone.Kit.M.Screen}: {left} left, {right} right");
                seen++;
            }
        Assert.That(seen, Is.Not.Zero, name);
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
