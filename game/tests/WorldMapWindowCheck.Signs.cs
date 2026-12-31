using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>--part signs: what moves on the native map and where its choices' names stand. The names of the map's views stand in the
/// middle before, while and after they are chosen; the fortress's name stands on the lower edge of its field; the radar turns while the map
/// follows the fortress; the flag falls with every choice of a field; the light round the search field begins at the click; a short click on
/// the goals' button plays to its end.</summary>
public partial class WorldMapWindowDriver
{
    const string FortressBox = "UIWorldMapDialog_fla.RadarButtonBox_33";

    static T Inner<T>(object of, string name) => (T)of.GetType().GetField(name, Private)!.GetValue(of);

    async Task CheckSigns()
    {
        foreach (int size in new[] { 100, 150 })
        {
            Settings.TextSize = size;
            await OpenFresh(false);
            // the fortress shows once its quest is rewarded
            Map.QuestRewarded = _ => true;
            Map.OnCallback("onChangeWorld", new object[] { 102 });
            await Away(); await Drawn();
            Check(Win.FortressShown, "the fortress is on the map");
            await CheckModeNames(size);
            await CheckFortressName(size);
            if (size == 100) { await CheckRadar(); await CheckFlag(); await CheckFieldLight(); await CheckPress(); }
            await CloseWindow();
        }
        Settings.TextSize = 100;
        await CheckFortressPlace();
    }

    async Task<Image> Screenshot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        if (shotDir != null) all.SavePng(Path.Combine(shotDir, $"signs-{name}.png"));
        return all;
    }

    async Task CheckModeNames(int size)
    {
        float loose = (float)(Loose * Math.Max(1, Unit));
        async Task<List<Rect2>> Names(string when)
        {
            await Away(); await Seconds(0.5);
            using var all = await Screenshot($"modes-{size}-{when}");
            var ink = new DrawnInk(all);
            var found = new List<Rect2>();
            for (int i = 0; i < WorldMapState.Modes; i++)
            {
                var (x, y, _, h) = Win.Box(new(WorldMapSpot.Mode, i));
                var part = Screen(Units(x + 28, y + 3, 119, h - 6));
                var box = ink.Box(part, 90) ?? default;
                found.Add(box);
                float off = box.GetCenter().Y - At(0, y + 24).Y;
                GD.Print($"world map window signs: text {size}, {when}, view {i}: name {box}, {off:+0.0;-0.0;0.0} from the middle");
                Check(box.Size.X > 0 && Math.Abs(off) <= 2 * loose, $"text {size}, {when}: the name of view {i} is {off:F1} pixels off the middle");
            }
            return found;
        }
        var first = await Names("opened");
        for (int chosen = 1; chosen <= WorldMapState.Modes; chosen++)
        {
            int mode = chosen % WorldMapState.Modes;
            await Click(On(WorldMapSpot.Mode, mode));
            var now = await Names("chosen" + mode);
            for (int i = 0; i < now.Count; i++)
                Check((now[i].GetCenter() - first[i].GetCenter()).Abs() is { } by && by.X <= loose && by.Y <= loose, $"text {size}: the name of view {i} moves by {by} when {mode} is chosen");
        }
        // the game's window gets another size while the map is open
        var was = GetWindow().Size;
        foreach (var to in new[] { new Vector2I(1280, 720), new Vector2I(1600, 900), was })
        {
            ScreenMode.ApplyRequest(new WindowRequest(false, false, to.X, to.Y));
            await Seconds(0.5);
            loose = (float)(Loose * Math.Max(1, Unit));
            await Names($"at{to.X}");
        }
    }

    async Task CheckFortressName(int size)
    {
        var field = ((WorldMapCanvas)Movie.View.Native).pics.Get(FortressBox).Texts.Single(t => t.Name == "textField").Rect;
        using var all = await Screenshot("fortress-" + size);
        var part = Units(27 + field.Position.X, 847 + field.Position.Y, field.Size.X, field.Size.Y);
        var box = new DrawnInk(all).Box(Screen(part), 90) ?? default;
        // under the letters: the field's rim and what a line keeps free below its letters
        float under = At(0, part.End.Y).Y - box.End.Y;
        GD.Print($"world map window signs: text {size}: the fortress's name {box} in {Screen(part)}, {under:F1} pixels over its lower edge");
        Check(box.Size.X > 0 && under >= -1 && under <= 8 * size / 100f * Math.Max(1, Unit), $"text {size}: the fortress's name ends {under:F1} pixels over the lower edge of its field");
    }

    /// <summary>--part fortress: the fortress's name, its radar and the window's frame stand on the same pixels of the screen as the
    /// original movie's. Each part of the native picture is laid over the movie's and moved until it fits best.</summary>
    async Task CheckFortressPlace()
    {
        Settings.TextSize = 100;
        (string Name, Rect2 Box)[] parts = null;
        var shots = new Image[2];
        for (int i = 0; i < 2; i++)
        {
            string kind = i == 0 ? "native" : "original";
            Settings.OriginalInventory = i == 1;
            await OpenFresh(i == 1);
            Map.QuestRewarded = _ => true;
            Map.OnCallback("onChangeWorld", new object[] { 102 });
            await Away(); await Drawn(); await Seconds(0.6);
            Check(Win == null == (i == 1), "the window is the " + kind + " one");
            if (i == 0)
            {
                var field = ((WorldMapCanvas)Movie.View.Native).pics.Get(FortressBox).Texts.Single(t => t.Name == "textField").Rect;
                parts = new[]
                {
                    ("name", Units(27 + field.Position.X, 847 + field.Position.Y, field.Size.X, field.Size.Y)),
                    ("radar", Units(50, 885, 70, 70)),
                    ("frame, left below", Units(-4, WorldMapWindow.Height - 40, 60, 44)),
                    ("frame, right above", Units(WorldMapWindow.CloseX - 20, WorldMapWindow.CloseY - 8, 50, 44)),
                };
            }
            shots[i] = await Screenshot("place-" + kind);
            Rect2 letters = BoxOf(shots[i], Screen(parts[0].Box), static c => Math.Min(c.R, Math.Min(c.G, c.B)) > .55f);
            Rect2 radar = BoxOf(shots[i], Screen(parts[1].Box), static c => c.B > .5f && c.B - c.R > .25f);
            GD.Print($"world map window fortress: {kind}: window {At(0, 0)} to {At(WorldMapWindow.Width, WorldMapWindow.Height)}, name's ink {letters.Position} to {letters.End}, radar {radar.Position} to {radar.End}");
            Check(letters.Size.X > 0 && radar.Size.X > 0, "the " + kind + " name and radar are there");
            if (i == 1) foreach (var (name, part) in parts)
            {
                var (by, rest, still) = Shift(shots[0], shots[1], Screen(part));
                GD.Print($"world map window fortress: {name}: the native one stands {by.X:+0.00;-0.00;0.00},{by.Y:+0.00;-0.00;0.00} pixels from the movie's (differs by {rest:F2} there, {still:F2} unmoved)");
                Check(by.Abs().X <= 1 && by.Abs().Y <= 1, $"the fortress's {name} stands {by} pixels from the movie's");
            }
            await CloseWindow();
        }
        foreach (var shot in shots) shot.Dispose();
        Settings.OriginalInventory = false;
    }

    /// <summary>The box of the pixels of a part that are of a colour.</summary>
    static Rect2 BoxOf(Image all, Rect2I part, Func<Color, bool> of)
    {
        int l = int.MaxValue, t = int.MaxValue, r = -1, b = -1;
        for (int y = part.Position.Y; y < part.End.Y; y++)
            for (int x = part.Position.X; x < part.End.X; x++)
            {
                if (!of(all.GetPixel(x, y))) continue;
                (l, t, r, b) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x + 1), Math.Max(b, y + 1));
            }
        return r < 0 ? default : new Rect2(l, t, r - l, b - t);
    }

    /// <summary>How far what <paramref name="a"/> shows in a part stands from where <paramref name="b"/> shows it, to a part of a pixel, with the
    /// mean difference of a colour there and with nothing moved.</summary>
    static (Vector2 By, double Left, double Still) Shift(Image a, Image b, Rect2I part)
    {
        const int far = 14;
        double At(int dx, int dy)
        {
            long sum = 0; int n = 0;
            for (int y = part.Position.Y; y < part.End.Y; y++)
                for (int x = part.Position.X; x < part.End.X; x++)
                {
                    if (x + dx < 0 || y + dy < 0 || x + dx >= a.GetWidth() || y + dy >= a.GetHeight() || x >= b.GetWidth() || y >= b.GetHeight()) continue;
                    Color p = a.GetPixel(x + dx, y + dy), q = b.GetPixel(x, y);
                    int d = Math.Abs(p.R8 - q.R8) + Math.Abs(p.G8 - q.G8) + Math.Abs(p.B8 - q.B8);
                    sum += d * d; n++;
                }
            return (double)sum / Math.Max(1, n);
        }
        var (best, bx, by) = (double.MaxValue, 0, 0);
        for (int dy = -far; dy <= far; dy++)
            for (int dx = -far; dx <= far; dx++)
                if (At(dx, dy) is var d && d < best) (best, bx, by) = (d, dx, dy);
        // the lowest point of the curve through the best place and its two neighbours
        static float Between(double before, double at, double after) => before + after - 2 * at is > 0 and var c ? (float)((before - after) / (2 * c)) : 0;
        return (new(bx + Between(At(bx - 1, by), best, At(bx + 1, by)), by + Between(At(bx, by - 1), best, At(bx, by + 1))), Math.Sqrt(best) / 3, Math.Sqrt(At(0, 0)) / 3);
    }

    /// <summary>The radar alone: the map behind it moves too and is taken away for the pictures.</summary>
    async Task CheckRadar()
    {
        var map = Inner<DrawLayer>(Movie.View.Native, "view").Id;
        async Task<int> Moves(string when)
        {
            await Away(); await Seconds(0.8);
            RenderingServer.CanvasItemSetVisible(map, false);
            await Frames(2);
            using var a = await Screenshot($"radar-{when}-1");
            await Seconds(0.25);
            using var b = await Screenshot($"radar-{when}-2");
            RenderingServer.CanvasItemSetVisible(map, true);
            var (x, y, w, h) = Win.Box(new(WorldMapSpot.Fortress));
            var part = Screen(Units(x, y, w, h));
            int n = 0;
            for (int py = part.Position.Y; py < part.End.Y; py++)
                for (int px = part.Position.X; px < part.End.X; px++)
                {
                    Color p = a.GetPixel(px, py), q = b.GetPixel(px, py);
                    if (Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B))) > Level / 255f) n++;
                }
            GD.Print($"world map window signs: {n} of {part.Area} pixels of the radar move, {when}");
            return n;
        }
        Check(!Win.Following && await Moves("still") == 0, "the radar stands still while nothing is followed");
        await Click(On(WorldMapSpot.Fortress));
        Check(Win.Following && await Moves("following") > 100, "the radar turns while the map follows the fortress");
        await Click(On(WorldMapSpot.Fortress));
        Check(!Win.Following && await Moves("after") == 0, "the radar stops with it");
    }

    async Task CheckFlag()
    {
        var ring = Inner<NativeWindowCanvas.Part>(((WorldMapCanvas)Movie.View.Native).Map, "ring");
        var free = Win.Fields.Where(f => !f.Sealed && !f.Flies).Select(f => (Field: f, At: Win.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2)))
            .Where(f => f.At.X is > 400 and < 1100 && f.At.Y is > 350 and < 800 && Win.HitTest(f.At.X, f.At.Y) is { Part: WorldMapSpot.Map, Mark: MapMark.None, Index: >= 0 }).Take(2).Select(f => f.Field).ToList();
        Check(free.Count == 2, "two fields to choose");
        foreach (var (f, what) in new[] { (free[0], "a field"), (free[1], "another field"), (free[1], "the same field again") })
        {
            // more than two clicks' time after the one before
            await Seconds(1.2);
            var at = Win.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2);
            await Move(At(at.X, at.Y));
            Button(MouseButton.Left, true); await Frames(2);
            Button(MouseButton.Left, false);
            // every frame from the release on: a slow one takes the fall several pictures further, but none passes over it
            int early = int.MaxValue;
            ulong end = Time.GetTicksMsec() + 10000;
            do { await Frames(1); early = Math.Min(early, ring.Frame); }
            while (!(f.Marked && early < 10 && ring.Frame >= 13) && Time.GetTicksMsec() < end);
            GD.Print($"world map window signs: {what}: the flag's picture {early} after the click, {ring.Frame} later");
            Check(f.Marked && early < 10 && ring.Frame >= 13, $"the flag falls on {what}: picture {early} after the click, {ring.Frame} later");
            using (await Screenshot("flag-" + what.Replace(' ', '-'))) { }
        }
    }

    /// <summary>The light round the search field begins at the click: it looks the same as long after each. A picture of another moment
    /// has to differ, else the light stands still.</summary>
    async Task CheckFieldLight()
    {
        const double cycle = 80 / 60.0, near = 0.04;
        var light = Inner<DrawLayer>(Movie.View.Native, "field");
        // the moment of the light's own cycle, by the clock it is drawn with: a wait in seconds ends some frames late on a busy computer
        async Task<Image> Lit(double moment, string name)
        {
            double before = FrameRateClock.RenderTime;
            await Click(On(WorldMapSpot.Search));
            await Frames(2);
            double began = Inner<double>(light, "pulseSince"), since = 0;
            Check(began >= before && began <= FrameRateClock.RenderTime, $"the search field's light begins at the click: at {began:F2}, clicked at {before:F2}");
            ulong end = Time.GetTicksMsec() + 30000;
            do { await Frames(1); since = FrameRateClock.RenderTime - began; }
            while (!(since > cycle && since % cycle >= moment && since % cycle < moment + near) && Time.GetTicksMsec() < end);
            Check(since % cycle >= moment && since % cycle < moment + near, $"no frame was drawn {moment:F2} seconds into the light's cycle");
            var all = await Screenshot("light-" + name);
            await Click(Place("title", _ => (500, 30)));
            Check(!Win.SearchFocused, "a click on the title leaves the search field");
            await Away(); await Drawn();
            return all;
        }
        var (x, y, w, h) = Win.Box(new(WorldMapSpot.Search));
        // the rim alone: the hint and the caret stand inside
        Rect2I rim = Screen(Units(x - 6, y - 6, w + 12, h + 12)), inside = Screen(Units(x + 4, y + 4, w - 8, h - 8));
        double Off(Image a, Image b)
        {
            double sum = 0; int n = 0;
            for (int py = rim.Position.Y; py < rim.End.Y; py++)
                for (int px = rim.Position.X; px < rim.End.X; px++)
                {
                    if (inside.HasPoint(new(px, py))) continue;
                    Color p = a.GetPixel(px, py), q = b.GetPixel(px, py);
                    sum += Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B); n++;
                }
            return sum / n * 85;
        }
        using var first = await Lit(0.05, "first");
        await Seconds(0.7);
        using var second = await Lit(0.05, "second");
        using var later = await Lit(cycle / 2, "later");
        double same = Off(first, second), other = Off(first, later);
        GD.Print($"world map window signs: the search field's light {same:F2} levels off as long after two clicks, {other:F2} at another moment");
        Check(other > 2 && same < other / 4, $"the search field's light begins at the click: {same:F2} levels off as long after another click, {other:F2} at another moment");
    }

    /// <summary>A short click on the button for the goals plays to the end of its release.</summary>
    async Task CheckPress()
    {
        var toggle = Inner<NativeWindowCanvas.Part>(Movie.View.Native, "toggle");
        await Move(On(WorldMapSpot.MissionToggle));
        await Seconds(0.5);
        Button(MouseButton.Left, true); await Frames(2);
        int end = ((WorldMapCanvas)Movie.View.Native).pics.State(toggle.Symbol, "release").End, down = toggle.Frame;
        Button(MouseButton.Left, false); await Frames(2);
        await Away();
        string held = toggle.State;
        await Seconds(1);
        GD.Print($"world map window signs: the goals' button: picture {down} at the press, state {held} after the release, {toggle.State} later");
        Check(held == "down" && down < end && toggle.State == "up", $"a short click on the goals' button plays to its end: {held} after the release, {toggle.State} later");
    }
}
