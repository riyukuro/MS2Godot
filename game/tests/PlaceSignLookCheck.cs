using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The texts over places, the boxes over furniture, the marks over gathering nodes and the arrows of the quest guide drawn by the
/// engine beside their movies (<see cref="LabelSigns"/>, <see cref="BootySigns"/>), worked by the same controllers with the same calls.
/// Arguments: --out &lt;dir&gt; saves movie, engine and difference (four times as strong) one above the other;
/// --sizes=1280x720,1920x1080; --allow &lt;pixels&gt; per picture (default 60).
/// --hdr: under the linear 2D of an HDR display. --scale 200: with that interface size, in percent.
/// </summary>
public sealed partial class PlaceSignLookCheck : Node
{
    readonly List<string> fails = new();
    PackSet packs;
    UiAssets assets;
    GameTables tables;

    static string Arg(string name)
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length; i++)
            if (args[i] == name && i + 1 < args.Length) return args[i + 1];
            else if (args[i].StartsWith(name + "=")) return args[i][(name.Length + 1)..];
        return null;
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        if (Ms2Godot.Ui.Native.NativePictures.InFrame is { Count: > 0 } made) fails.Add("frames flattened or read what no worker was asked for: " + string.Join(", ", made));
        if (Ms2Godot.Ui.Native.HeadSignArt.TakenUnread is { Count: > 0 } unread) fails.Add("a frame took pictures that were not read yet: " + string.Join(", ", unread));
        foreach (var f in fails) GD.Print("place sign look: FAIL " + f);
        GD.Print($"place sign look: {(fails.Count == 0 ? "ALL OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        Settings.OriginalInventory = false;
        Ui.Native.LetterLine.AsTheMovies = true;
        packs = PackSet.Shared(Settings.DataDir);
        assets = FieldContents.Ui(packs);
        tables = GameTables.Shared(packs, GameOptions.StringLanguage);
        var back = new CanvasLayer { Layer = -5 };
        back.AddChild(new ColorRect { Color = new Color(0.32f, 0.45f, 0.36f), Size = new Vector2(8000, 5000) });
        AddChild(back);
        foreach (string s in (Arg("--sizes") ?? "1280x720,1920x1080").Split(','))
        {
            var n = s.Split('x').Select(int.Parse).ToArray();
            GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;   // the window's own pixels, as in the game
            if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--hdr") >= 0) SeenPicture.Linear(this);
            GetWindow().Size = new Vector2I(n[0], n[1]);
            UiScale.SetExtraScale(int.TryParse(Arg("--scale"), out int percent) ? percent : 100);
            await Frames(3);
            var window = GetViewport().GetVisibleRect().Size;
            if (window != new Vector2(n[0], n[1])) fails.Add($"the window is {window}, not {s}");
            if (Arg("--only") is { } only)
            {
                foreach (string p in only.Split(','))
                    await Both(s + "-" + p, window, p switch { "sales" => (l, w, e) => SalePage(l, w, e, false), "apartments" => (l, w, e) => SalePage(l, w, e, true), "guides" => GuidePage, "marks" => MarkPage, "boxes" => BootyPage, "labels" => LabelPage, _ => ArrowPage });
                continue;
            }
            await Both(s + "-labels", window, LabelPage);
            await Both(s + "-boxes", window, BootyPage);
            await Both(s + "-marks", window, MarkPage);
            await Both(s + "-arrows", window, ArrowPage);
            await Both(s + "-sales", window, (l, w, e) => SalePage(l, w, e, false));
            await Both(s + "-apartments", window, (l, w, e) => SalePage(l, w, e, true));
            await Both(s + "-guides", window, GuidePage);
        }
    }

    Action<bool> turnMarks;

    // each page: puts the gauges on the layer in one of the two forms and brings them to the frame that is compared
    async Task Both(string name, Vector2 window, Func<CanvasLayer, Vector2, bool, IEnumerable<int>> page)
    {
        var pictures = new Image[2];
        for (int form = 0; form < 2; form++)
        {
            var layer = new CanvasLayer { Offset = UiScale.MovieOrigin };
            AddChild(layer);
            foreach (int frames in page(layer, window, form == 1)) await Frames(frames);
            pictures[form] = await Drawn();
            // the lights of the apartments blink in the time of the machine here, the movie's in the frames it is given: the moment that fits counts
            for (int i = 0; i < 60 && form == 1 && name.EndsWith("apartments") && Beyond(pictures[0], pictures[1]) is var least and > 300; i++)
            {
                await Frames(1);
                var next = await Drawn();
                if (Beyond(pictures[0], next) < least) (pictures[1], next) = (next, pictures[1]);
                next.Dispose();
            }
            if (turnMarks != null)
            {
                turnMarks(true);
                using (var none = await Drawn())
                {
                    var one = none.GetPixel(1, 1);
                    int left = 0;
                    for (int y = 0; y < none.GetHeight(); y += 3) for (int x = 0; x < none.GetWidth(); x++) if (none.GetPixel(x, y) != one) left++;
                    if (left > 0) fails.Add($"{name}: {left} pixels are left of marks behind the camera");
                }
                turnMarks(false);
                turnMarks = null;
                using var back = await Drawn();
                var (off, _, third) = TargetBarLookDriver.Compare(pictures[form], back);
                third.Dispose();
                if (off > 0) fails.Add($"{name}: {off} pixels differ after the marks came back");
            }
            RemoveChild(layer);
            layer.QueueFree();
            await Frames(2);
        }
        var (apart, lines, picture) = TargetBarLookDriver.Compare(pictures[0], pictures[1], true);
        // texts may stand a part of a pixel beside the movie's: judged by what such a shift does not explain
        bool texts = !name.EndsWith("boxes");
        int moved = texts ? Beyond(pictures[0], pictures[1]) : apart;
        GD.Print($"place sign look: {name}: {apart} pixels differ clearly, {lines} in lines one pixel wide; {moved} by more than a pixel's shift");
        // a line wider than its field stands up to 0.75 of a pixel beside the movie's: thin strokes of it leave the range at a few places
        if (moved > (int.TryParse(Arg("--allow"), out int allow) ? allow : texts && !name.EndsWith("arrows") ? 300 : 60)) fails.Add($"{name}: {moved} pixels differ");
        if (Arg("--out") is { } dir) picture.SavePng(Path.Combine(dir, name + ".png"));
        picture.Dispose();
        foreach (var p in pictures) p.Dispose();
    }

    /// <summary>The pixels of either picture outside the range the other one has within a pixel of the place: what a shift by less than
    /// a pixel does not explain.</summary>
    static int Beyond(Image one, Image two)
    {
        int w = one.GetWidth(), h = one.GetHeight(), count = 0;
        byte[] a = one.GetData(), b = two.GetData();
        bool Outside(byte[] p, byte[] q, int x, int y)
        {
            for (int c = 0; c < 3; c++)
            {
                int low = 255, high = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int v = q[((y + dy) * w + x + dx) * 3 + c];
                        (low, high) = (Math.Min(low, v), Math.Max(high, v));
                    }
                int at = p[(y * w + x) * 3 + c];
                if (at < low - 40 || at > high + 40) return true;
            }
            return false;
        }
        for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int i = (y * w + x) * 3;
                if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 40 && (Outside(a, b, x, y) || Outside(b, a, x, y))) count++;
            }
        return count;
    }

    static readonly string[] Texts =
    {
        "Hi", "Party room\n00:59", "One\nTwo\nThree\nFour", "a<b> &amp; \"c\" <font color='#ff0000'>red</font>",
        "\uc548\ub155\ud558\uc138\uc694 \ubaa8\ud5d8\uac00\ub2d8, \uc624\ub298\uc740 \ub0a0\uc528\uac00 \ucc38 \uc88b\ub124\uc694.",
        "\u5192\u9669\u5c9b\u73a9\u5bb6\u4f60\u597d\uff0c\u4eca\u5929\u5929\u6c14\u771f\u4e0d\u9519\u3002", "\u0e2a\u0e27\u0e31\u0e2a\u0e14\u0e35 J\u00f6rg \u00c9lan\u00e7on",
        "One line of a text that is much wider than the box was made for",
    };

    // the names of placed cubes over their numbers, in both colours, some over their neighbours
    IEnumerable<int> LabelPage(CanvasLayer layer, Vector2 window, bool engine)
    {
        float u = UiScale.For(window);
        var stage = window / u;
        int columns = (int)(stage.X / 330);
        var all = Enumerable.Range(0, 32).Select(i =>
        {
            var head = new CubeUgcHead(i * 7919, new(200 + i % columns * 330.35f, 100 + i / columns * 82.15f + (i % 9 == 0 ? 30 : 0), 0), Texts[i % Texts.Length], 1, i % 2 == 0, true);
            head.Show(head.CellKey);
            return new CubeUgcHeadController(head);
        }).ToArray();
        LabelSigns signs = null;
        if (engine)
        {
            signs = new LabelSigns(layer, assets, native => { foreach (var c in all) c.Draw(native ? signs.New() : null); });
            signs.Start();
            while (signs.Unread) yield return 1;
            // the size comes after the texts: they are drawn again for it
            signs.Rescale(u);
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        else
            foreach (var c in all)
            {
                layer.AddChild(new MovieDialog(assets, c, new UiModel(tables), window));
                while (c.Host?.Entity == null) yield return 1;
            }
        for (int tick = 0; tick < 3; tick++)
        {
            foreach (var c in all) c.SyncFrame(true, false, At, 1);
            yield return 1;
        }
        if (signs?.Gap is { } gap) fails.Add("labels: " + gap);
        yield return 45;
    }

    static bool At(System.Numerics.Vector3 at, out float x, out float y)
    {
        (x, y) = (at.X, at.Y);
        return true;
    }

    // boxes that began one after the other: coming, standing and going, with texts of every length
    IEnumerable<int> BootyPage(CanvasLayer layer, Vector2 window, bool engine)
    {
        float u = UiScale.For(window);
        var stage = window / u;
        int columns = (int)(stage.X / 270);
        const int Boxes = 40;
        var popups = Enumerable.Range(0, Boxes).Select(i => new BootyPopup { Point = new(135 + i % columns * 265.35f, 130 + i / columns * 71.15f, 0), ItemId = i }).ToArray();
        var all = popups.Select(static p => new BootyPopupController(p)).ToArray();
        var movies = new List<MovieDialog>();
        BootySigns signs = null;
        if (engine)
        {
            signs = new BootySigns(layer, assets, native => { foreach (var c in all) c.Draw(native ? signs.New() : null); });
            signs.Rescale(u * 0.7f);
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        else
            foreach (var c in all)
            {
                var movie = new MovieDialog(assets, c, new UiModel(tables), window) { FrameSpeed = 0 };
                layer.AddChild(movie);
                movies.Add(movie);
                while (c.Host?.Entity == null) yield return 1;
            }
        for (int tick = 0; tick < 60; tick++)
        {
            // the interface gets its size while they stand
            if (tick == 45) signs?.Rescale(u);
            for (int i = 0; i < Boxes; i++)
            {
                var p = popups[i];
                if (tick == 0) p.Show();
                // the first twenty come, the others go; one goes before it has come
                if (tick == (i < 20 ? 59 - i : 20)) p.SetTextShown(true, static id => (Texts[(id * 3 + 1) % Texts.Length], Texts[id % Texts.Length]));
                if (i >= 20 && tick == (i == 39 ? 25 : 59 - (i - 20))) p.SetTextShown(false, null);
                var (w, h) = all[i].Size();
                p.Frame(true, static at => new System.Numerics.Vector2(at.X, at.Y), 1, w, h);
                all[i].SetVisible(p.Visible);
                if (movies.Count > 0) movies[i].Visible = p.Visible;
                if (p.Visible) all[i].Place(p.Position.X, p.Position.Y);
            }
            foreach (var m in movies) m.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
        }
        if (signs?.Gap is { } gap) fails.Add("boxes: " + gap);
        yield return 45;
    }

    // the marks of gathering nodes: every kind and state the recipes give, with and without the box of the near ones, each begun a
    // frame after the one before
    IEnumerable<int> MarkPage(CanvasLayer layer, Vector2 window, bool engine)
    {
        float u = UiScale.For(window);
        var stage = window / u;
        int columns = (int)(stage.X / 150);
        const int Marks = 40;
        bool behind = false;
        int tick = 0;
        var table = tables.MasteryRecipes;
        var ids = Enumerable.Range(3, 4).SelectMany(t => table.Recipes(t).Select(static r => r.Id).Take(5)).ToArray();
        var data = new Ms2.Ui.MasteryData();
        for (int t = 3; t <= 6; t++) data.Exp[t] = table.Value(t, 3);
        var nodes = Enumerable.Range(0, Marks).ToDictionary(static i => "node" + i, i => new MasteryObjectMarkController.Node { Name = "node" + i, RowId = i, RecipeId = ids[i % ids.Length], X = i % 3 == 2 ? 500 : 10 });
        var c = new MasteryObjectMarkController
        {
            Table = table, Data = data,
            PlayerPosition = static () => (0, 0, 0),
            FindNode = n => nodes.GetValueOrDefault(n),
            // those without a box are out of sight from their third frame almost to the end, and go on from there (the movie leaves a box where
            // it was, here it goes with its mark)
            Project = n => behind || n.X == 500 && tick - (Marks - 1 - n.RowId) > 2 && tick < 59 ? null : new MasteryObjectMarkController.Screen(80 + n.RowId % columns * 145.35f, 130 + n.RowId / columns * 131.15f, 0),
            Insufficient = id => id == ids[2] || id == ids[8],
            Gathered = () => ids.Where((_, i) => i % 4 != 0).ToDictionary(static id => id, id => (int)(table.Find(id).HighPropLimit + (Array.IndexOf(ids, id) % 4 - 1) * table.Find(id).NormalPropLimit)),
            // every fourth a letter longer than the one before it, about the width the box is made for
            ObjectName = static i => i % 4 == 1 ? "Some name o" + "f many letters"[..(1 + i / 4)] : Texts[i % Texts.Length],
        };
        MovieDialog movie = null;
        MarkSigns signs = null;
        if (engine)
        {
            c.Own = new UiModel(tables) { HasLocalPlayer = true };
            signs = new MarkSigns(layer, assets, native => { c.Make = native ? signs.New : null; c.Redraw(); });
            signs.Rescale(u * 0.7f);
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        else
        {
            movie = new MovieDialog(assets, c, new UiModel(tables) { HasLocalPlayer = true }, window) { FrameSpeed = 0 };
            layer.AddChild(movie);
            while (c.Host?.Entity == null) yield return 1;
        }
        for (; tick < 62; tick++)
        {
            if (tick == 45) signs?.Rescale(u);
            if (tick < Marks) c.AddNodeMark(nodes["node" + (Marks - 1 - tick)]);
            c.Process();
            movie?.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
        }
        if (signs?.Gap is { } gap) fails.Add("marks: " + gap);
        GD.Print("place sign look: marks " + string.Join(" ", c.Nodes.Values.Select(static m => $"{m.Type}/{m.Status}/{m.Prop}/{m.Enabled}{m.Shown}").Distinct()));
        yield return 45;
        if (signs == null) yield break;
        // behind the camera a mark goes with its box and its line, and comes back with them
        turnMarks = to => { behind = to; c.Process(); };
    }

    // sale signs in every state: those with a box come one after the other, stand or go; those above have none, some with the gauge
    IEnumerable<int> SalePage(CanvasLayer layer, Vector2 window, bool engine, bool apartments)
    {
        float u = UiScale.For(window);
        var stage = window / u;
        int columns = (int)(stage.X / 310), boxes = apartments ? 0 : 2 * columns, small = apartments ? 2 * (int)(stage.X / 110) : (int)(stage.X / 60);
        int tick = 0;
        var names = new[] { "Tria", "A map with a name wider than the box", "Lith Harbor" };
        var c = new HouseMarkController
        {
            TickMs = static () => 0, ServerTime = static () => 0, SaleWaitingTime = static () => 1000, PcPosition = static () => new(0, 0, -900), Project = static at => ((float)at.X, (float)at.Y), ShowDistance = 1e6f,
            IconState = i => (i % 4, apartments ? 2 : 0),
            SaleState = i => (4, -1000 + i / 4 % 7 * 160),
            SoldForMerets = apartments ? static i => i % 2 == 1 : null,
            Address = i => new HouseMarkController.AddressArgs(i % 4, names[i / 4 % 3], i % 3 == 0 ? "A rather long name" : "Somebody",
                i % 5 == 4 ? "3" : "1,234,567", i % 5 == 4 ? "Room Voucher" : "", i % 8 == 0 ? "On sale" : "Not sold, <font color='#ff0000'>come back</font>"),
            PlaySound = static _ => { },
        };
        for (int i = 0; i < boxes; i++) c.Add(i, new(160 + i % columns * 306.35f, 350 + i / columns * 330.15f, 0), true);
        for (int i = 0; i < small; i++)
            c.Add(100 + i, apartments ? new(60 + i % (small / 2) * 108.35f, 240 + i / (small / 2) * 240.15f, 0) : new(35 + i * 58.35f, 70, 0), !apartments || i % 5 != 0);
        MovieDialog movie = null;
        HouseSigns signs = null;
        if (engine)
        {
            movie = new MovieDialog(assets, c, new UiModel(tables) { HasLocalPlayer = true }, window, native: new NativePartHost(c, 1280, 720));
            layer.AddChild(movie);
            signs = new HouseSigns(layer, assets, native => { c.Make = native ? signs.New : null; c.Redraw(); });
            signs.Rescale(u * 0.7f);
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        else
        {
            movie = new MovieDialog(assets, c, new UiModel(tables) { HasLocalPlayer = true }, window) { FrameSpeed = 0 };
            layer.AddChild(movie);
            while (c.Host?.Entity == null) yield return 1;
        }
        while (c.PendingCount > 0) c.Tick();
        if (apartments && engine) for (int i = 0; i < 300 && signs.Waits; i++) yield return 1;
        for (; tick < 70; tick++)
        {
            if (tick == 45) signs?.Rescale(u);
            c.Tick();
            for (int i = 0; i < boxes; i++)
            {
                if (tick == (i % 3 == 0 ? 5 : 67 - i * 2)) c.OpenPopup(c.Marks[i]);
                if (i % 3 == 0 && tick == 69 - i * 2) c.ClosePopup(c.Marks[i]);
            }
            if (!engine) movie.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
        }
        if (signs?.Gap is { } gap) fails.Add("sale signs: " + gap);
        yield return 45;
    }

    IEnumerable<int> GuidePage(CanvasLayer layer, Vector2 window, bool engine)
    {
        float u = UiScale.For(window);
        var stage = window / u;
        var all = Enumerable.Range(0, 16).Select(i =>
        {
            var c = new BirdHeadController { Project = at => ((float)at.X, (float)at.Y) };
            c.SetData(Texts[i % Texts.Length].Split('\n')[0], i % 5 == 0 ? "" : Texts[(i * 3 + 1) % Texts.Length].Split('\n')[0]);
            c.SetAdditionalText("Below " + i);
            c.SetAt(new(stage.X * (0.25f + i % 2 * 0.5f), 70 + i / 2 * 80.35f, 0));
            c.Show();
            return c;
        }).ToArray();
        BirdSigns signs = null;
        if (engine)
        {
            signs = new BirdSigns(layer, assets, native => { foreach (var c in all) c.Draw(native ? signs.New() : null); });
            signs.Start();
            while (signs.Unread) yield return 1;
            signs.Rescale(u);
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        foreach (var c in all)
        {
            layer.AddChild(new MovieDialog(assets, c, new UiModel(tables), window, native: engine ? new NativePartHost(c, 1280, 720) : null));
            while (c.Host?.Entity == null) yield return 1;
        }
        for (int tick = 0; tick < 3; tick++)
        {
            for (int i = 0; i < all.Length; i++) { all[i].Tick(); if (tick == 1 && i % 3 == 0) all[i].ToggleAdditionalText(); }
            yield return 1;
        }
        if (signs?.Gap is { } gap) fails.Add("guides: " + gap);
        yield return 45;
    }

    // the quest guide: the distance over the player, arrows in full and at half, one over another, and the portal
    IEnumerable<int> ArrowPage(CanvasLayer layer, Vector2 window, bool engine)
    {
        float u = UiScale.For(window);
        const int Field = 1, Npcs = 24;
        const int Late = 6;
        int late = Late;      // comes after the others and stands over one of them
        var c = new QuestNavigationController
        {
            FieldId = static () => Field,
            CanShowBeam = static () => true,
            PlayerPosition = static () => new(400, 400, 0),
            NpcDead = id => id == late,
            NpcAnchor = static id => new(60 + id % 12 * 31.35f + (id == Late ? 50 : 0), 120 + id / 12 * 70.15f, 0),
            PortalPosition = static _ => new(560, 300, 200),
            PortalShown = static _ => true,
            Project = static p => (p.X, p.Y, 0),
        };
        var wide = new TraceContext { MapId = Field };
        var near = new TraceContext { MapId = Field };
        c.CompleteMyPc();
        for (int i = 0; i < Npcs; i++)
        {
            c.AddNpc(i, 11000001 + i);
            wide.NpcIds.Add(11000001 + i);
            if (i % 2 == 0) near.NpcIds.Add(11000001 + i);
        }
        c.AddPortal(1);
        MovieDialog movie = null;
        QuestArrowSigns signs = null;
        if (engine)
        {
            signs = new QuestArrowSigns(layer, assets, native => { c.Make = native ? signs.New : null; c.Redraw(); });
            signs.Rescale(u * 0.7f);
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
            NameSignArt.Still = 2;         // the clip over the portal stands where two steps bring the movie
        }
        else
        {
            movie = new MovieDialog(assets, c, new UiModel(tables) { HasLocalPlayer = true }, window) { FrameSpeed = 0 };
            layer.AddChild(movie);
            while (c.Host?.Entity == null) yield return 1;
        }
        foreach (string text in new[] { "7m", "128m" })
        {
            if (text == "128m") { signs?.Rescale(u); late = -1; }
            c.Tick(new TraceResult { Kind = TraceKind.Portal, X = 560, Y = 300, Z = 200, Context = near, DistanceText = text }, wide);
            movie?.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
            yield return 2;
        }
        GD.Print($"place sign look: arrows {c.Markers.Count(static m => m.Shown)} of {c.Markers.Count()} shown");
        if (signs?.Gap is { } gap) fails.Add("arrows: " + gap);
        if (c.Markers.Any(static m => m.Kind == QuestNavigationController.Kind.Portal && !m.Shown)) fails.Add("arrows: the portal's is not shown");
        yield return 45;
        NameSignArt.Still = -1;
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async Task<Image> Drawn()
    {
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return SeenPicture.Of(GetViewport());
    }
}
