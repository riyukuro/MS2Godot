using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The shield gauges and the stamina hexagon drawn by the engine beside their movies (<see cref="GaugeSigns"/>), frame by frame: many
/// gauges that began one frame after the other, so one picture shows every part of their coming, their flash and their going. Both forms
/// are worked by the same controllers with the same calls.
/// Arguments: --out &lt;dir&gt; saves movie, engine and difference (four times as strong) one above the other;
/// --sizes=1280x720,1920x1080; --allow &lt;pixels&gt; per picture (default 60).
/// --hdr: under the linear 2D of an HDR display. --scale 200: with that interface size, in percent.
/// </summary>
public sealed partial class HeadGaugeLookCheck : Node
{
    const int Shields = 72, Hexagons = 12, Tamings = 88;
    const int Over = 28;   // the local player's: above the later ones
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
        foreach (var f in fails) GD.Print("head gauge look: FAIL " + f);
        GD.Print($"head gauge look: {(fails.Count == 0 ? "ALL OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        Settings.OriginalInventory = false;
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
            await Both(s + "-shields", window, ShieldPage);
            await Both(s + "-hexagon", window, HexagonPage);
            await Both(s + "-taming", window, TamingPage);
            await Both(s + "-tombs", window, (layer, size, engine) => TombPage(layer, size, engine, false));
            // the numbers stand at another part of a pixel; of a number a little too wide for its line the movie shows only the first digit
            await Both(s + "-tombs-seconds", window, (layer, size, engine) => TombPage(layer, size, engine, true), 48 * 60);
        }
    }

    // each page: puts the gauges on the layer in one of the two forms and brings them to the frame that is compared
    async Task Both(string name, Vector2 window, Func<CanvasLayer, Vector2, bool, IEnumerable<int>> page, int most = 60)
    {
        var pictures = new Image[2];
        for (int form = 0; form < 2; form++)
        {
            var layer = new CanvasLayer { Offset = UiScale.MovieOrigin };
            AddChild(layer);
            foreach (int frames in page(layer, window, form == 1)) await Frames(frames);
            pictures[form] = await Drawn();
            RemoveChild(layer);
            layer.QueueFree();
            await Frames(2);
        }
        var (apart, lines, picture) = TargetBarLookDriver.Compare(pictures[0], pictures[1], true);
        GD.Print($"head gauge look: {name}: {apart} pixels differ clearly, {lines} in lines one pixel wide");
        if (apart > (int.TryParse(Arg("--allow"), out int allow) ? allow : most)) fails.Add($"{name}: {apart} pixels differ");
        if (Arg("--out") is { } dir) picture.SavePng(Path.Combine(dir, name + ".png"));
        picture.Dispose();
        foreach (var p in pictures) p.Dispose();
    }

    IEnumerable<int> ShieldPage(CanvasLayer layer, Vector2 window, bool engine)
    {
        float u = UiScale.For(window);
        var stage = window / u;
        var c = new ShieldBarController { IsUpperTarget = id => id == Over };
        MovieDialog movie = null;
        ShieldSigns signs = null;
        if (engine)
        {
            signs = new ShieldSigns(layer, assets, native => { c.Make = native ? signs.New : null; c.Redraw(); });
            signs.Rescale(u * 0.7f);
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        else
        {
            movie = new MovieDialog(assets, c, new UiModel(tables), window) { FrameSpeed = 0 };
            layer.AddChild(movie);
            while (c.Host?.Entity == null) yield return 1;
        }
        int columns = (int)(stage.X / 140);
        int tick = 0;
        // the local player's stands over the lower half of the bar that came later; some are out of sight for a while in their coming, their flash and their going
        (float, float, float)? At(ShieldBarController.Actor a) =>
            a.ObjectId % 6 == 2 && (tick - a.ObjectId + 1) is > 3 and < 11 or > 52 and < 57 or > 77 and < 83 ? null
            : (80 + (a.ObjectId - 1) % columns * 140.35f, 60 + (a.ObjectId - 1) / columns * 45.15f + (a.ObjectId == Over ? 38 : 0), 0);
        var bars = new ShieldBarController.Entity[Shields];
        for (; tick < 100; tick++)
        {
            // the interface gets its size while they stand
            if (tick == 40) signs?.Rescale(u);
            for (int i = 0; i < Shields; i++)
            {
                int age = tick - i;
                if (age == 0)
                {
                    // the local player gets the bar of one who left: only that brings it over the others
                    if (i + 1 == Over) { c.GetEntity(new ShieldBarController.Actor { ObjectId = 900 }); c.Release(900); }
                    bars[i] = c.BarOf(new ShieldBarController.Actor { ObjectId = i + 1 }, true);
                    bars[i].Set(100 - i, 100);
                    bars[i].SetShown(true);
                }
                if (age is 50 or 58) bars[i].Change(age == 50 ? 60 - i / 2 : 20, 100);
                if (age == 75) bars[i].Change(0, 100);
            }
            c.Process(At);
            movie?.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
        }
        if (signs?.Gap is { } gap) fails.Add("shields: " + gap);
        yield return 2;
    }

    IEnumerable<int> TamingPage(CanvasLayer layer, Vector2 window, bool engine)
    {
        float u = UiScale.For(window);
        var stage = window / u;
        var c = new TamingBarController { SelfObjectId = () => 1000, IsUpperTarget = id => id == Over };
        MovieDialog movie = null;
        TamingSigns signs = null;
        if (engine)
        {
            signs = new TamingSigns(layer, assets, native => { c.Make = native ? signs.New : null; c.Redraw(); });
            signs.Rescale(u * 0.7f);
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        else
        {
            movie = new MovieDialog(assets, c, new UiModel(tables), window) { FrameSpeed = 0 };
            layer.AddChild(movie);
            while (c.Host?.Entity == null) yield return 1;
        }
        int columns = (int)(stage.X / 100), tick = 0;
        // some are out of sight for a while and open again
        (float, float, float)? At(TamingBarController.Actor a) =>
            a.ObjectId % 6 == 2 && tick is > 10 and < 20 ? null
            : (60 + (a.ObjectId - 1) % columns * 100.35f, 40 + (a.ObjectId - 1) / columns * 31.15f + (a.ObjectId == Over ? 12 : 0), 0);
        var pets = Enumerable.Range(1, Tamings).Select(i => new TamingBarController.Actor { ObjectId = i, GradeFx = 1 + i % 4, Point = i * 113 }).ToArray();
        for (; tick < 40; tick++)
        {
            if (tick == 15) signs?.Rescale(u);
            for (int i = 0; i < Tamings; i++)
            {
                if (tick == i % 10) c.SetKind(pets[i], 1000);
                if (tick == 25 && i % 3 == 0) c.SetTamingPoint(pets[i], i % 2 == 0 ? 10000 - i * 7 : i % 9 == 0 ? 0 : i * 60);
            }
            c.Process(At);
            movie?.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
        }
        if (signs?.Gap is { } gap) fails.Add("taming gauges: " + gap);
        yield return 2;
    }

    /// <summary>The movie of the gauges over tombs, which nothing in the client works as a dialog.</summary>
    sealed class TombMovie : UiController
    {
        public override string Movie => TombGaugeBar.Movie;
        protected override string EntityMethod => "createEntity";
    }

    // every frame of the coming and of each hit, hits during hits among them
    IEnumerable<int> TombPage(CanvasLayer layer, Vector2 window, bool engine, bool numbers)
    {
        const int Tombs = 48;
        int[] seconds = { 0, 12, 5, 24, 7, 52, 8, 56 };
        float u = UiScale.For(window);
        int columns = (int)(window.X / u / 200);
        var movie = engine ? null : new MovieDialog(assets, new TombMovie(), new UiModel(tables), window) { FrameSpeed = 0 };
        var clips = new object[Tombs];
        var signs = engine ? new TombSigns(layer, assets, _ => { }) : null;
        var own = new TombSign[Tombs];
        if (engine)
        {
            signs.Rescale(u * 0.7f);
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        else
        {
            layer.AddChild(movie);
            while (movie.Host?.Entity == null) yield return 1;
        }
        for (int i = 0; i < Tombs; i++)
        {
            float x = 100 + i % columns * 200.35f, y = 50 + i / columns * 100.15f;
            if (engine)
            {
                own[i] = signs.New();
                own[i].Place(x, y);
                own[i].SetVisible(true);
                own[i].Start();
                if (numbers) own[i].SetSeconds(seconds[i % seconds.Length].ToString());
                continue;
            }
            clips[i] = movie.Host.Invoke(movie.Host.Entity, "createEntity", (double)i + 1, TombGaugeBar.Linkage, false);
            movie.Host.Invoke(clips[i], "validateNow");
            movie.Host.Set(clips[i], "x", (double)x);
            movie.Host.Set(clips[i], "y", (double)y);
            movie.Host.SetVisible(clips[i], true);
            movie.Host.Invoke(clips[i], "gotoAndPlay", "start");
            movie.Host.Set(movie.Host.Child("m_remainTime", clips[i]), "text", numbers ? seconds[i % seconds.Length].ToString() : "");
        }
        void Hit(int i, int stage)
        {
            if (engine) own[i].Hit(stage);
            else movie.Host.Invoke(clips[i], "gotoAndPlay", "hit" + stage);
        }
        for (int tick = 0; tick < 60; tick++)
        {
            if (tick == 15) signs?.Rescale(u);
            for (int i = 0; i < Tombs; i++)
            {
                if (tick == 30 && i % 5 == 1) Hit(i, 4);
                // the last calls lie from 1 to 24 frames back
                if (tick != 59 - i / 2) continue;
                if (i % 6 < 5) Hit(i, i % 6);
                else if (engine) own[i].Start();
                else movie.Host.Invoke(clips[i], "gotoAndPlay", "start");
            }
            movie?.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
        }
        if (signs?.Gap is { } gap) fails.Add("tombs: " + gap);
        yield return 2;
    }

    IEnumerable<int> HexagonPage(CanvasLayer layer, Vector2 window, bool engine)
    {
        float u = UiScale.For(window);
        var gauges = Enumerable.Range(0, Hexagons).Select(_ => new EpProgressController { Enabled = () => true }).ToArray();
        var movies = new List<MovieDialog>();
        EpSigns signs = null;
        if (engine)
        {
            signs = new EpSigns(layer, assets, native => { foreach (var c in gauges) c.DrawWith(native ? signs.New() : null); });
            signs.Rescale(u * 0.7f);
            signs.Start();
            while (signs.Unread) yield return 1;
            if (!signs.Drawn) fails.Add("the engine's way is not taken");
        }
        else
            foreach (var c in gauges)
            {
                var movie = new MovieDialog(assets, c, new UiModel(tables), window) { FrameSpeed = 0 };
                layer.AddChild(movie);
                movies.Add(movie);
                while (c.Host?.Entity == null) yield return 1;
            }
        foreach (var c in gauges) c.Start(1);
        for (int tick = 0; tick < 100; tick++)
        {
            if (tick == 40) signs?.Rescale(u);
            for (int i = 0; i < Hexagons; i++)
            {
                // the last calls lie from 1 to 92 frames back
                if (tick == 0) gauges[i].SetEp(120, 120);
                if (tick == 99 - i * i * 3 / 4) gauges[i].OnEp(i * 9, 120);
                gauges[i].Process(new EpProgressController.Frame { Projected = true, X = 90 + i % 6 * 110.35f, Y = 120 + i / 6 * 120.15f });
            }
            foreach (var m in movies) m.Step(1);
            signs?.Advance(1 / 60.0 + 1e-9);
        }
        if (signs?.Gap is { } gap) fails.Add("hexagon: " + gap);
        yield return 2;
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async Task<Image> Drawn()
    {
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return SeenPicture.Of(GetViewport());
    }
}
