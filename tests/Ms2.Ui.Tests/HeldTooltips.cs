using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A held mouse button and the tooltips, played on the movie and on the native window: what shows while the mouse goes
/// between two parts with the button down.</summary>
static class HeldTooltips
{
    /// <summary>What explains itself in a window of this size: the middle of where the mouse got each tooltip, with the tooltip's place.</summary>
    /// <param name="points">Gets every point that explains something.</param>
    /// <param name="among">The place given is one of these where there is one.</param>
    public static List<(double X, double Y, string Place)> Scan(UiHost h, AsDisplayObject window, Action<int> pass, double width, double height, int step = 11,
        HashSet<(double, double)> points = null, HashSet<(double, double)> among = null)
    {
        var p = h.Player;
        string shown = null;
        var ext = p.External;
        p.External = (what, args) =>
        {
            if (what == "Tooltip")
            {
                var at = args[0] is "createTooltip" ? args.OfType<AsObject>().Last() : null;
                shown = at == null ? null : string.Join(" ", new[] { "x", "y", "width", "height" }.Select(k => $"{Rt.ToNumber(h.Get(at, k)):0}"));
            }
            return ext(what, args);
        };
        var found = new List<(string Place, List<(double X, double Y)> At)>();
        for (double y = step / 2.0; y < height; y += step)
            for (double x = step / 2.0; x < width; x += step)
            {
                var (sx, sy) = window.LocalToGlobal(x, y);
                p.MouseMove(sx, sy);
                pass(1);
                if (shown == null) continue;
                int i = found.FindIndex(f => f.Place == shown);
                if (i < 0) { i = found.Count; found.Add((shown, new())); }
                found[i].At.Add((x, y));
                points?.Add((x, y));
            }
        p.MouseMove(1, 1); pass(5);
        p.External = ext;
        return found.Select(f =>
        {
            var (mx, my) = (f.At.Average(a => a.X), f.At.Average(a => a.Y));
            var both = f.At.Where(a => among?.Contains(a) == true).ToList();
            var (x, y) = (both.Count > 0 ? both : f.At).MinBy(a => Math.Abs(a.X - mx) + Math.Abs(a.Y - my));
            return (x, y, f.Place);
        }).ToList();
    }

    /// <summary>The walks between neighbours of a scan, there and to the next one.</summary>
    public static (string, (double, double), (double, double))[] Pairs(List<(double X, double Y, string Place)> found) =>
        found.Select((f, i) => (f, To: found[(i + 1) % found.Count])).Select(w => ($"{w.f.X:0},{w.f.Y:0} to {w.To.X:0},{w.To.Y:0}", (w.f.X, w.f.Y), (w.To.X, w.To.Y))).ToArray();

    /// <summary>With the button held the parts of the two windows explain themselves at the same steps.</summary>
    /// <param name="round">Goes back from the last part to the first at the end.</param>
    /// <param name="delays">Also the side a tooltip stands on, when it comes and how long it stays.</param>
    public static void AreTheMovies(UiHost movie, UiHost native, NativeWindowHost window, double width, double height, bool round = true, bool delays = false)
    {
        void Pass(UiHost h, NativeWindowHost w, int n) { for (int i = 0; i < n; i++) { h.Player.Tick(); w?.Advance(1 / 60.0); } }
        Action<int> onMovie = n => Pass(movie, null, n), onNative = n => Pass(native, window, n);
        // without a stage no item leaves its slot
        var stage = new UiStage();
        stage.Add(native, () => (native.Player.MouseX, native.Player.MouseY), () => 0);
        window.Join(stage);
        var (m, w) = ((AsDisplayObject)movie.Entity, (AsDisplayObject)native.Entity);
        var points = new HashSet<(double, double)>();
        var inMovie = Scan(movie, m, onMovie, width, height, points: points);
        var found = Scan(native, w, onNative, width, height, among: points);
        TestContext.Out.WriteLine("movie:\n" + string.Join("\n", inMovie) + "\nnative:\n" + string.Join("\n", found));
        Assert.That(found, Is.Not.Empty, "the native window explains something");
        var walks = Pairs(found);
        if (!round) walks = walks[..^1];
        Assert.That(walks, Is.Not.Empty);
        var (own, theirs) = (Walk(native, w, onNative, delays, walks), Walk(movie, m, onMovie, delays, walks));
        Assert.That(own.Zip(theirs).Where(s => s.First != s.Second).Select(s => $"{s.Second}in the movie, natively {s.First[(s.First.LastIndexOf(':') + 2)..]}"), Is.Empty);
    }

    /// <summary>Moves the mouse as a hand does, a few pixels at a time: a drag begins on the way, not at its end.</summary>
    public static void Slide(Player p, double x, double y, Action<int> pass)
    {
        var (fromX, fromY) = (p.MouseX, p.MouseY);
        int n = Math.Max(1, (int)(Math.Max(Math.Abs(x - fromX), Math.Abs(y - fromY)) / 6));
        for (int i = 1; i <= n; i++) { p.MouseMove(fromX + (x - fromX) * i / n, fromY + (y - fromY) * i / n); if (i % 4 == 0) pass(1); }
    }

    /// <summary>After each step of each walk: the tooltip that shows (its part's width) and whether one was asked for in the step.</summary>
    /// <param name="pass">Lets so many frames pass.</param>
    /// <param name="walks">Each from one part to another, both as places in the window.</param>
    public static List<string> Walk(UiHost h, AsDisplayObject window, Action<int> pass, params (string Name, (double X, double Y) From, (double X, double Y) To)[] walks) => Walk(h, window, pass, false, walks);

    /// <param name="delays">Also the side a tooltip stands on, when it comes and how long it stays.</param>
    public static List<string> Walk(UiHost h, AsDisplayObject window, Action<int> pass, bool delays, params (string Name, (double X, double Y) From, (double X, double Y) To)[] walks)
    {
        var p = h.Player;
        string shown = "none", asked = "";
        var ext = p.External;
        p.External = (what, args) =>
        {
            if (what == "Tooltip")
            {
                shown = "none";
                if (args[0] is "createTooltip")
                {
                    shown = $"{Rt.ToNumber(h.Get(args.OfType<AsObject>().Last(), "width")):0} wide"; asked = "+";
                    if (delays) shown += Delays(h, args.OfType<AsObject>().First());
                }
            }
            return ext(what, args);
        };
        var steps = new List<string>();
        void To((double X, double Y) at) { var (x, y) = window.LocalToGlobal(at.X, at.Y); Slide(p, x, y, pass); p.MouseMove(x + 1, y); }
        foreach (var (name, from, to) in walks)
        {
            void Say(string what) { pass(15); steps.Add($"{name}, {what}: {shown} {asked}"); asked = ""; }
            p.MouseMove(1, 1); pass(5); asked = "";
            To(from); Say("on it");
            p.MouseButton(true); Say("pressed");
            To(to); Say("moved to the other");
            To(from); Say("back");
            To(to); Say("on the other again");
            p.MouseButton(false); Say("let go");
            p.MouseMove(1, 1); pass(5);
        }
        p.External = ext;
        return steps;
    }

    /// <summary>The side a tooltip stands on, when it comes and how long it stays, as it was asked for.</summary>
    public static string Delays(UiHost h, AsObject tip) =>
        string.Concat(new[] { "tooltipAlign", "onDelay", "offDelay" }.Select(k => tip.HasDynamic(k) ? $" {k} {Rt.ToNumber(h.Get(tip, k)):0}" : $" no {k}"));
}
