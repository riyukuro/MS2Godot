using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class OptionWindowTests
{
    const double RestX = 280, RestY = 30;       // the title bar

    /// <summary>The part's box in the window, and where the mouse takes it.</summary>
    static (OptionBox Box, double X, double Y) Of(OptionWindow w, OptionHit h)
    {
        var s = w.Scroll;
        var b = h.Part switch
        {
            OptionSpot.Close => OptionWindow.CloseBox, OptionSpot.Defaults => OptionWindow.DefaultsBox, OptionSpot.Apply => OptionWindow.ApplyBox, OptionSpot.Ok => OptionWindow.OkBox,
            OptionSpot.BarUp => new(s.X, s.Y, s.Width, s.Arrow), OptionSpot.BarDown => new(s.X, s.Y + s.Arrow + s.Track, s.Width, s.Arrow),
            OptionSpot.BarThumb => new(s.X, s.ThumbY, s.Width, s.ThumbHeight),
            OptionSpot.Row => w.BoxOf(w.Rows[h.Index]),
            _ => w.Box(h),
        };
        if (h.Part != OptionSpot.Row) return (b, Math.Floor(b.X + b.Width / 2), Math.Floor(b.Y + b.Height / 2));
        var c = w.Rows[h.Index];
        double y = Math.Floor(b.Y + b.Height / 2);
        return c.Kind switch
        {
            OptionKind.Check or OptionKind.Radio => (b, Math.Floor(b.X + 10), y),
            OptionKind.Slider => (new(b.X + OptionWindow.ThumbAt(c), b.Y, 22, 22), Math.Floor(b.X + OptionWindow.ThumbAt(c) + 11), Math.Floor(b.Y + 10)),
            _ => (b, Math.Floor(b.X + b.Width / 2), y),
        };
    }

    /// <summary>The press of these is a film that runs on into the release, with a light far round the button.</summary>
    static bool Films(OptionHit h) => h.Part is OptionSpot.Close or OptionSpot.Ok or OptionSpot.Defaults;

    static string Look(Both b, OptionHit h, bool native)
    {
        var (box, _, _) = Of(b.W, h);
        if (!native) return PartLooks.OfMovie(b.P.H, (box.X - 3, box.Y - 3, box.Width + 6, box.Height + 6), Films(h) ? 40 : 12);
        bool chosen = h.Part switch
        {
            OptionSpot.Group => b.W.Form.Groups[h.Index] == b.W.Form.CurrentGroup,
            OptionSpot.Sheet => b.W.Form.CurrentGroup.Sheets[h.Index] == b.W.Page,
            OptionSpot.Row => b.W.Rows[h.Index] is { Kind: OptionKind.Check or OptionKind.Radio, Selected: true } || b.W.MenuOpen && b.W.MenuOwner == b.W.Rows[h.Index],
            _ => false,
        };
        return b.W.LookOf(h, chosen);
    }

    static OptionHit[] Parts(Both b)
    {
        // (Apply is only on after a change, which this movie is not told of)
        var parts = new List<OptionHit> { new(OptionSpot.Close), new(OptionSpot.Defaults), new(OptionSpot.Ok), new(OptionSpot.Group, 0), new(OptionSpot.Group, 1), new(OptionSpot.Sheet, 0), new(OptionSpot.Sheet, 1) };
        foreach (var kind in new[] { OptionKind.Check, OptionKind.Radio, OptionKind.Slider, OptionKind.Drop, OptionKind.Button })
        {
            int i = b.W.Rows.ToList().FindIndex(c => c.Kind == kind && c.Shown && c.Takes && !c.Own && b.W.BoxOf(c) is var o && OptionWindow.View.Holds(o.X + 5, o.Y) && OptionWindow.View.Holds(o.X + 5, o.Bottom));
            if (i >= 0) parts.Add(new(OptionSpot.Row, i));
        }
        if (b.W.Scroll.Last > 0) { parts.Add(new(OptionSpot.BarUp)); parts.Add(new(OptionSpot.BarDown)); parts.Add(new(OptionSpot.BarThumb)); }
        return parts.ToArray();
    }

    static readonly int[] LookPages = { 0, 1, 2, 3 };

    /// <summary>The parts of the options look the same in the movie and natively with the mouse on them, a button held on them, beside them
    /// and back, and after a click.</summary>
    [Test, GameData]
    public void ThePartsLookAsTheMoviesDoUnderTheMouse([ValueSource(nameof(LookPages))] int page)
    {
        var plan = Open(1920, 1080);
        if (!plan.P.Tabs.ContainsKey(page)) Assert.Ignore("no such page");
        plan.Show(page);
        var apart = new List<string>();
        foreach (var hit in Parts(plan))
        {
            var b = Open(1920, 1080);
            b.Show(page);
            var (_, x, y) = Of(b.W, hit);
            var (ox, oy) = b.Origin;
            var theirs = new List<(string, string)>();
            int slow = Films(hit) ? 8 : 1;      // their press is played to the end
            var ours = PartLooks.Walk(new((u, v) => b.Move(ox + u, oy + v), b.Button, n => b.Ticks(n * slow), () => { theirs.Add((null, Look(b, hit, false))); return Look(b, hit, true); }), x, y, RestX, RestY);
            var both = ours.Zip(theirs, (o, m) => (o.Step, Own: o.Look, Movie: m.Item2)).ToList();
            // what is held is at the end of its film, which the canvas plays; after a click these close the window or ask with a box of their own
            if (Films(hit)) both.RemoveAll(l => l.Step is "held" or "held again" or "clicked again" or "third");
            // the movie's slider thumb stays down after a click, though it is let go
            if (hit.Part == OptionSpot.Row && b.W.Rows[hit.Index].Kind == OptionKind.Slider) both.RemoveRange(5, both.Count - 5);
            string t = PartLooks.Line(both.Select(l => (l.Step, l.Movie))), n = PartLooks.Line(both.Select(l => (l.Step, l.Own)));
            if (t != n) apart.Add($"{hit}{(hit.Part == OptionSpot.Row ? " " + b.W.Rows[hit.Index].Kind : "")}:\n  movie  {t}\n  native {n}");
        }
        Assert.That(apart, Is.Empty, string.Join("\n", apart));
    }

    /// <summary>With the button held from one part, what the mouse comes over lights up as in the movie.</summary>
    [Test, GameData]
    public void TheWindowAnswersWhileTheButtonIsHeld([ValueSource(nameof(LookPages))] int page)
    {
        var plan = Open(1920, 1080);
        if (!plan.P.Tabs.ContainsKey(page)) Assert.Ignore("no such page");
        plan.Show(page);
        var parts = Parts(plan);
        var apart = new List<string>();
        foreach (var from in parts.Where(p => p.Part is OptionSpot.Ok or OptionSpot.BarThumb || p.Part == OptionSpot.Row && plan.W.Rows[p.Index].Kind is OptionKind.Slider or OptionKind.Check))
            foreach (var to in parts.Where(p => p != from && !(from.Part == OptionSpot.BarThumb && p.Part == OptionSpot.Row)))     // the rows move under a held thumb
            {
                var b = Open(1920, 1080);
                b.Show(page);
                var (ox, oy) = b.Origin;
                var (_, x, y) = Of(b.W, from);
                b.Move(ox + x, oy + y); b.Ticks(20);
                b.Button(true); b.Ticks(40);
                (_, x, y) = Of(b.W, to);
                b.Move(ox + x, oy + y); b.Ticks(20);
                string t = $"held {Look(b, to, false)}, the first {Look(b, from, false)}", n = $"held {Look(b, to, true)}, the first {Look(b, from, true)}";
                b.Button(false); b.Ticks(20);
                (t, n) = (t + ", let go " + Look(b, to, false), n + ", let go " + Look(b, to, true));
                if (t != n) apart.Add($"{from} to {to}:\n  movie  {t}\n  native {n}");
            }
        Assert.That(apart, Is.Empty, string.Join("\n", apart));
    }

    /// <summary>What the parts of the window explain, at which side and for how long, and the mouse cursor over them.</summary>
    [Test, GameData]
    public void ThePartsExplainThemselvesAsInTheMovie([Values(0, 1, 2, 3, 15, 16)] int page)
    {
        var b = Open(1920, 1080);
        if (!b.P.Tabs.ContainsKey(page)) Assert.Ignore("no such page");
        b.Show(page);
        string[] shown = { "none", "none" };
        foreach (var (h, i) in new[] { (b.P.H, 0), (b.H, 1) })
        {
            var ext = h.Player.External;
            h.Player.External = (what, args) =>
            {
                if (what == "Tooltip")
                    shown[i] = args[0] is "createTooltip" && args.OfType<AsObject>().ToArray() is [var tip, var at] ? $"{Rt.ToNumber(h.Get(at, "x")):0},{Rt.ToNumber(h.Get(at, "y")):0} {Rt.ToNumber(h.Get(at, "width")):0} x {Rt.ToNumber(h.Get(at, "height")):0}{HeldTooltips.Delays(h, tip)}" : "none";
                return ext(what, args);
            };
        }
        var (ox, oy) = b.Origin;
        // the native window explains the categories and the screen modes too
        var places = Parts(b).Where(h => h.Part != OptionSpot.Sheet && !(h.Part == OptionSpot.Row && b.W.Rows[h.Index].Kind == OptionKind.Radio && b.W.TipOf(h) is { Length: > 0 }) && (b.W.TipOf(h) is not { Length: > 0 } t || !t.StartsWith(OptionForm.OwnKey))).Select(h => (Name: $"{h.Part} {h.Index}", At: Of(b.W, h))).Select(p => (p.Name, p.At.X, p.At.Y)).ToList();
        places.Add(("search", OptionWindow.SearchText.X + 20, OptionWindow.SearchText.Y + 8)); places.Add(("title", RestX + 60, RestY)); places.Add(("paper", 300, 640));
        var apart = new List<string>();
        var all = new List<string>();
        foreach (var (name, x, y) in places)
        {
            var said = new string[2];
            b.Move(ox + RestX, oy + RestY); b.Ticks(20);
            b.P.H.Player.MouseMove(ox + x, oy + y); for (int i = 0; i < 10; i++) b.P.H.Player.Tick();
            said[0] = $"cursor {CursorDelegate.Current}, {shown[0]}";
            b.H.Player.MouseMove(ox + x, oy + y); for (int i = 0; i < 10; i++) { b.H.Player.Tick(); b.N.Advance(1 / 60d); }
            said[1] = $"cursor {CursorDelegate.Current}, {shown[1]}";
            all.Add(said[0]);
            if (name == "search") said[0] = $"cursor {CursorDelegate.Text}, none";       // the field is ours: the pointer of a text field
            if (said[0] != said[1]) apart.Add($"{name}:\n  movie  {said[0]}\n  native {said[1]}");
        }
        Assert.That(apart, Is.Empty, string.Join("\n", apart));
        Assert.That(all, Has.Some.Contains(" x "));
    }

    /// <summary>A slider lights up and tells its value in a bubble while the mouse is on its thumb, not beside it.</summary>
    [Test, GameData]
    public void ASlidersBubbleShowsOverItsThumbAsInTheMovie()
    {
        var b = Open(1920, 1080);
        b.Show(1); b.Ticks(20);
        var (ox, oy) = b.Origin;
        int shown = 0;
        var apart = new List<string>();
        for (int i = 0; i < b.W.Rows.Count; i++)
        {
            if (b.W.Rows[i] is not { Kind: OptionKind.Slider, Shown: true } c || SliderOf((AsDisplayObject)b.P.H.Entity, c.Name) is not { } s) continue;
            var bubble = (AsDisplayObject)b.P.H.Get(s, "m_tooltip");
            var thumb = (AsMovieClip)b.P.H.Get(s, "thumb");
            var (box, at) = (b.W.BoxOf(c), OptionWindow.ThumbAt(c));
            foreach (double x in new[] { -10, 2, at - 3, at + 2, at + 11, at + 20, at + 25, box.Width - 3, box.Width + 20 })
            {
                b.Move(ox + box.X + x, oy + box.Y + 11); b.Ticks(20);
                string movie = $"{thumb.currentLabel}, bubble {bubble.IsVisible}", native = $"{b.W.LookOf(new(OptionSpot.Row, i))}, bubble {b.W.Bubbled == c}";
                if (bubble.IsVisible) shown++;
                if (movie != native) apart.Add($"{c.Name} thumb at {at:0.#}, mouse at {x:0.#}: movie {movie}, native {native}");
            }
        }
        Assert.That(apart, Is.Empty, string.Join("\n", apart));
        Assert.That(shown, Is.GreaterThan(5));
    }

    /// <summary>A slider's thumb follows the mouse that holds it, taken anywhere, with the movie's values on the way. A press beside
    /// the thumb brings it there and holds nothing.</summary>
    [Test, GameData]
    public void ASliderIsPulledByItsThumbAsInTheMovie()
    {
        var b = Open(1920, 1080);
        b.Show(1); b.Ticks(20);
        var (ox, oy) = b.Origin;
        int moved = 0, pulled = 0;
        var apart = new List<string>();
        for (int i = 0; i < b.W.Rows.Count; i++)
        {
            if (b.W.Rows[i] is not { Kind: OptionKind.Slider, Shown: true, Takes: true } c || SliderOf((AsDisplayObject)b.P.H.Entity, c.Name) is not { } s) continue;
            var box = b.W.BoxOf(c);
            double y = oy + box.Y + 10, middle = c.Min + Math.Round((c.Max - c.Min) / 20.0) * 10;
            double Movie() => Rt.ToNumber(b.P.H.Get(s, "value"));
            void Try(double value, double from, double by, string what)
            {
                b.P.H.Set(s, "value", value); b.Form.Slide(c, value); b.Ticks(3);
                double x = ox + box.X + OptionWindow.ThumbAt(c) + from;
                b.Move(x, y); b.Ticks(3); b.Button(true); b.Ticks(2);
                for (int k = 0; k <= 30; k++)
                {
                    b.Move(x + by * k / 30, y);
                    if (Movie() != c.Value) { apart.Add($"{c.Name} {what}, {by * k / 30:0.#} on: movie {Movie()}, native {c.Value}"); break; }
                }
                if (c.Value != value) moved++;
                b.Button(false); b.Move(ox + 300, oy + 20); b.Ticks(3);
            }
            pulled++;
            foreach (double by in new[] { 52.0, -52 }) Try(middle, 11, by, "from the middle");
            foreach (double grab in new[] { 1.5, 11, 20.5 }) { Try(c.Max, grab, -70, $"from the right end, taken at {grab}"); Try(c.Min, grab, 70, $"from the left end, taken at {grab}"); }
            foreach (double beside in new[] { -60.0, 70 }) Try(middle, beside, 40, "beside the thumb");
        }
        Assert.That(apart, Is.Empty, string.Join("\n", apart));
        Assert.That((pulled > 2, moved > 20), Is.EqualTo((true, true)), $"{pulled} sliders, {moved} moves");
    }

    static AsDisplayObject SliderOf(AsDisplayObject d, string name)
    {
        if (!d.IsVisible) return null;
        if (d.name == name && d.Class?.Name.ToString() == "export_slider_gauge") return d;
        if (d is AsContainer c) foreach (var k in c.Children) if (SliderOf(k, name) is { } f) return f;
        return null;
    }

    /// <summary>The marks under a slider's steps (some sliders have one for each step, most have none), how long its track is and where its
    /// thumb stands.</summary>
    [Test, GameData]
    public void TheSlidersHaveTheMoviesMarksTrackAndThumb()
    {
        var b = Open(1920, 1080);
        var apart = new List<string>();
        int marked = 0, plain = 0;
        // the movie rounds places to a twentieth
        static string Line(IEnumerable<double> marks, double track, double thumb) => $"{string.Join(" ", marks.Select(m => m.ToString("0.#")))}, track {track:0.#}, thumb {Math.Round(thumb * 2) / 2:0.#}";
        foreach (int page in b.P.Tabs.Keys.OrderBy(k => k))
        {
            b.Show(page);
            for (int k = 0; k < 5; k++) { b.P.H.Player.Tick(); b.H.Player.Tick(); b.N.Advance(1 / 60d); }
            var movie = new Dictionary<string, string>();
            void Walk(AsDisplayObject d)
            {
                if (!d.IsVisible) return;
                if (d.Class?.Name.ToString() == "export_slider_gauge")
                {
                    double from = d.LocalToGlobal(0, 0).Item1;
                    var marks = new List<double>();
                    void In(AsDisplayObject o)
                    {
                        if (o is not AsContainer c) return;
                        foreach (var k in c.Children) if (k.Class.Name.ToString().Contains("gap", StringComparison.OrdinalIgnoreCase)) marks.Add(k.LocalToGlobal(0, 0).Item1 - from); else In(k);
                    }
                    In(d);
                    var track = (AsDisplayObject)b.P.H.Get(d, "track");
                    double thumb = ((AsDisplayObject)b.P.H.Get(d, "thumb")).LocalToGlobal(0, 0).Item1 - from;
                    movie[d.name] = Line(marks.Order(), track.width, thumb);
                }
                else if (d is AsContainer c) foreach (var k in c.Children) Walk(k);
            }
            Walk((AsDisplayObject)b.P.H.Entity);
            foreach (var c in b.W.Rows.Where(c => c.Kind == OptionKind.Slider && c.Shown))
            {
                if (!movie.TryGetValue(c.Name, out string theirs)) continue;
                string own = Line(OptionWindow.MarksOf(c), c.Track, OptionWindow.ThumbAt(c));
                if (OptionWindow.MarksOf(c).Any()) marked++; else plain++;
                if (own != theirs) apart.Add($"{page} {c.Name}: movie {theirs}, native {own}");
            }
        }
        Assert.That(apart, Is.Empty, string.Join("\n", apart));
        Assert.That(marked, Is.GreaterThan(4));
        Assert.That(plain, Is.GreaterThan(8));
    }

    /// <summary>A typed number stands where the movie's box has it: in the middle.</summary>
    [Test, GameData]
    public void ATypedNumberStandsInItsBoxAsInTheMovie()
    {
        var b = Open(1920, 1080);
        var seen = new List<string>();
        foreach (int page in b.P.Tabs.Keys.OrderBy(k => k))
        {
            b.Show(page);
            for (int k = 0; k < 5; k++) { b.P.H.Player.Tick(); b.H.Player.Tick(); b.N.Advance(1 / 60d); }
            var movie = new Dictionary<string, string>();
            void Walk(AsDisplayObject d, string box)
            {
                if (!d.IsVisible) return;
                if (d.Class?.Name.ToString() == "gameoption_input") box = d.name;
                if (box != null && d is AsTextField t) movie[box] = ((AsTextFormat)t.getTextFormat()).align?.ToString();
                else if (d is AsContainer c) foreach (var k in c.Children) Walk(k, box);
            }
            Walk((AsDisplayObject)b.P.H.Entity, null);
            for (int i = 0; i < b.W.InputRows.Count; i++)
            {
                if (!b.W.InputRows[i].Shown || !movie.TryGetValue(b.W.InputRows[i].Name, out string theirs)) continue;
                seen.Add($"{b.W.InputRows[i].Name} {theirs} {b.W.InputField(i).Align}");
            }
        }
        Assert.That(seen, Is.Not.Empty);
        foreach (string s in seen) Assert.That(s, Does.EndWith(" center 0.5"));
    }
}
