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
/// The emoticons over the heads drawn by the engine beside their movie (<see cref="EmoticonSigns"/>): every quest mark and npc emoticon at
/// several moments of its swing, a crowd of them over each other, and the cards of the finger game as they come, stand and go. Both forms are
/// worked by the same controller with the same calls. Then what they cost: nothing is painted again while they play, one out of the view
/// steps nothing, and the original way and back leaves the same picture.
/// Arguments: --out &lt;dir&gt; saves movie, engine and difference (four times as strong) one above the other;
/// --sizes=1280x720,1920x1080; --allow &lt;pixels&gt; per picture (default 160 at 1280x720: a light cut to its mask ends a pixel sooner or later). --scale 200: with that interface size, in percent.
/// --ages 61,90: only the emoticons, at these frames.
/// </summary>
public sealed partial class EmoticonLookCheck : Node
{
    readonly List<string> fails = new();
    UiAssets assets;
    GameTables tables;
    string[] names;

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
        foreach (var f in fails) GD.Print("emoticon look: FAIL " + f);
        GD.Print($"emoticon look: {(fails.Count == 0 ? "ALL OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        Settings.OriginalInventory = false;
        var packs = PackSet.Shared(Settings.DataDir);
        assets = FieldContents.Ui(packs);
        tables = GameTables.Shared(packs, GameOptions.StringLanguage);
        names = EmoticonSignArt.Names(new NativeArt(assets)).Distinct().OrderBy(n => n).Append("missing").ToArray();
        GD.Print($"emoticon look: {names.Length} emoticons");
        var back = new CanvasLayer { Layer = -5 };
        back.AddChild(new ColorRect { Color = new Color(0.32f, 0.45f, 0.36f), Size = new Vector2(8000, 5000) });
        AddChild(back);
        // a card runs through all its frames in one moment here: what it asks for ahead of its light has to be there before
        for (int card = 0; card < 3; card++)
        {
            var art = EmoticonCardArt.Of(assets, MicroGameRpsState.MovieOf(card));
            while (!art.Read) await Frames(1);
            if (!art.Usable) continue;
            art.Opened();
            art.Came += static () => { };
            while (!art.LightReady) await Frames(1);
        }
        foreach (string feeling in Feelings) for (var art = EmoteFilmArt.Of(assets, "Emo_" + feeling + ".swf"); !art.Read;) await Frames(1);
        foreach (string s in (Arg("--sizes") ?? "1280x720,1920x1080").Split(','))
        {
            var n = s.Split('x').Select(int.Parse).ToArray();
            GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;   // the window's own pixels, as in the game
            GetWindow().Size = new Vector2I(n[0], n[1]);
            UiScale.SetExtraScale(int.TryParse(Arg("--scale"), out int percent) ? percent : 100);
            await Frames(3);
            var window = GetViewport().GetVisibleRect().Size;
            if (window != new Vector2(n[0], n[1])) fails.Add($"the window is {window}, not {s}");
            if (Arg("--costs") != null) continue;
            int each = Columns(window) * Rows(window);
            for (int from = 0, page = 0; from < (Arg("--feelings") == null ? int.MaxValue : 0) && from < names.Length; from += each, page++)
            {
                int first = from;
                foreach (int age in Arg("--ages") is { } ages ? ages.Split(',').Select(int.Parse) : page == 0 ? [1, 23, 61] : new[] { 40 })
                    await Both($"{s}-emoticons{from}-{age}", window, (stand, i) => first + i < names.Length ? (names[first + i], false, age) : null, each, false);
            }
            foreach (int age in new[] { 1, 29, 31, 60, 75, 110 })
                await Both($"{s}-feelings-{age}", window, (stand, i) => ("Emo_" + Feelings[i] + ".swf", false, age), Feelings.Length, false, 0, FeelingAt);
            await Both(s + "-feelings-no-file", window, (stand, i) => ("Emo_" + Feelings[i], false, 30), Feelings.Length, false, 0, FeelingAt);
            if (Arg("--ages") != null || Arg("--feelings") != null) return;
            await Both(s + "-crowd", window, (stand, i) => (names[i % names.Length], false, 40), each * 3, true, 2500);
            foreach (int age in new[] { 1, 3, 8, 10, 14, 25, 33, 50, 61, 70, 78, 95 })
                await Both($"{s}-cards-{age}", window, (stand, i) => (MicroGameRpsState.MovieOf(i), true, age), 3, false);
        }
        await Costs();
    }

    const float Wide = 160, High = 150;

    // a feeling comes with a movie of its own, and some are wide: they stand further apart, one row under the other
    static readonly string[] Feelings = ["angry", "breakdown", "enjoy", "exclamation", "feelbad", "lovely", "panic", "question"];
    static (float, float, float)? FeelingAt(int i) => (150.35f + i % 4 * 300, 170.15f + i / 4 * 300, 0);

    static int Columns(Vector2 window) => Math.Max(1, (int)(window.X / UiScale.For(window) / Wide));
    static int Rows(Vector2 window) => Math.Max(1, (int)(window.Y / UiScale.For(window) / High));

    /// <summary>Emoticons of one form on a layer of their own.</summary>
    sealed class Stand
    {
        public readonly EmoticonController C = new() { TickMs = () => 10_000 };
        public CanvasLayer Layer;
        public MovieDialog Movie;
        public EmoticonSigns Signs;
        public Func<EmoticonController.Actor, (float, float, float)?> At;

        public void Step()
        {
            C.Process(At);
            Movie?.Step(1);
            Signs.Advance(1 / 60.0 + 1e-9);
        }

        public EmoticonController.Actor Show(int i, string name, bool card)
        {
            var a = new EmoticonController.Actor { ObjectId = i + 1, IsNpc = !card, IsPc = card, ActorAdded = true, NpcId = 11000004, Friendly = 2, Distance = 100, Icon = card ? "" : name };
            if (card) C.ShowKind(a, 3, name);
            else C.SpawnNpc(a, () => NpcQuestMarks.Mark.None);
            return a;
        }
    }

    async Task<Stand> Open(bool engine, Vector2 window)
    {
        var s = new Stand { Layer = new CanvasLayer { Offset = UiScale.MovieOrigin } };
        float u = UiScale.For(window);
        AddChild(s.Layer);
        s.C.Stage = (window.X / u, window.Y / u);
        s.Signs = new EmoticonSigns(s.Layer, assets, native =>
        {
            if (native && s.Movie != null) { s.Movie.QueueFree(); s.Movie = null; }
            else if (!native && s.Movie == null) s.Layer.AddChild(s.Movie = new MovieDialog(assets, s.C, new UiModel(tables), window) { FrameSpeed = 0 });
            s.C.Make = native ? s.Signs.New : null;
            s.C.Redraw();
        });
        s.Signs.Rescale(u * (engine ? 0.7f : 1));
        Settings.OriginalInventory = !engine;
        s.Signs.Start();
        while (s.Signs.Unread) await Frames(1);
        if (s.Signs.Drawn != engine) fails.Add(engine ? "the engine's way is not taken" : "the original way is not taken");
        for (int i = 0; !engine && s.C.Host?.Entity == null && i < 600; i++) await Frames(1);
        return s;
    }

    async Task Both(string name, Vector2 window, Func<Stand, int, (string Name, bool Card, int Age)?> of, int count, bool crowd, int moving = 0, Func<int, (float, float, float)?> place = null)
    {
        var pictures = new Image[2];
        float u = UiScale.For(window);
        int columns = Columns(window);
        for (int form = 0; form < 2; form++)
        {
            var s = await Open(form == 1, window);
            s.At = a =>
            {
                int i = a.ObjectId - 1;
                if (place != null) return place(i);
                return crowd ? (100 + i * 97 % (int)(window.X / u - 200) + 0.35f, 140 + i * 61 % (int)(window.Y / u - 160) + 0.15f, 0)
                    : (Wide / 2 + i % columns * Wide + 0.35f, High - 10 + i / columns * High + 0.15f, a.IsPc ? 105 : 0);
            };
            for (int tick = 200; tick > 0; tick--)
            {
                for (int i = 0; i < count; i++) if (of(s, i) is { } e && e.Age == tick) s.Show(i, e.Name, e.Card);
                // the clips inside stand where the movie has brought them by the end; those of a card's own parts are as old as the card
                NameSignArt.Still = of(s, 0) is { Card: true } c && tick == c.Age - EmoticonCardArt.Settled ? c.Age : tick;
                if (tick == 8 && form == 1) s.Signs.Rescale(u);     // the interface gets its size while they stand
                s.Step();
            }
            // an npc's emoticon is made on a worker and stands at the frame it was opened for
            NameSignArt.Still = (of(s, 0)?.Age ?? 1) + (int.TryParse(Arg("--still"), out int later) ? later : 0);
            await Settle();
            if (s.Signs.Gap is { } gap) fails.Add($"{name}: {gap}");
            pictures[form] = await Drawn();
            NameSignArt.Still = -1;
            s.Layer.QueueFree();
            await Frames(2);
        }
        var (apart, lines, picture) = TargetBarLookDriver.Compare(pictures[0], pictures[1], true);
        GD.Print($"emoticon look: {name}: {apart} pixels differ clearly, {lines} in lines one pixel wide");
        if (apart > (int.TryParse(Arg("--allow"), out int allow) ? allow : (160 + moving) * window.X * window.Y / (1280 * 720))) fails.Add($"{name}: {apart} pixels differ");
        if (Arg("--out") is { } dir) picture.SavePng(Path.Combine(dir, name + ".png"));
        picture.Dispose();
        foreach (var p in pictures) p.Dispose();
    }

    /// <summary>The workers have made what the signs asked for: however fast the frames are, they take their time.</summary>
    async Task Settle()
    {
        ulong until = Time.GetTicksMsec() + 700;
        for (int i = 0; i < 45 || Time.GetTicksMsec() < until; i++) await Frames(1);
    }

    /// <summary>Waits until something is drawn: the pictures come from a worker, and a sign takes them in one of its steps, as in the game.</summary>
    async Task Shown(Stand s, string what)
    {
        ulong from = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - from < 15000)
        {
            s.Step();
            await Frames(1);
            using var now = await Drawn();
            if (Plain(now)) continue;
            GD.Print($"emoticon look: {what}: the first is there after {Time.GetTicksMsec() - from} ms");
            return;
        }
        fails.Add(what + " never come");
    }

    /// <summary>What the emoticons cost while they stand, and while they are out of the view.</summary>
    async Task Costs()
    {
        var window = GetViewport().GetVisibleRect().Size;
        var s = await Open(true, window);
        bool away = false;
        s.Signs.Rescale(UiScale.For(window));
        s.At = a => (away ? 9000 : 80 + a.ObjectId * 30, 200, 0);
        for (int i = 0; i < 20; i++) s.Show(i, names[i * 3 % (names.Length - 1)], false);
        for (int i = 0; i < 60; i++) { s.Step(); await Frames(1); }
        await Shown(s, "twenty new ones");
        long Bytes()
        {
            long from = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) s.Step();
            return (GC.GetAllocatedBytesForCurrentThread() - from) / 300;
        }
        double Cost()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 300; i++) s.Step();
            return watch.Elapsed.TotalMicroseconds / 300;
        }
        Bytes();
        long seen = Bytes();
        double play = Cost();
        away = true;
        s.Step();
        await Frames(3);
        long gone = Bytes();
        double hidden = Cost();
        double draws = Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame);
        GD.Print($"emoticon look: twenty standing: {seen} B, {play:0.0} us a frame; out of the view {gone} B, {hidden:0.0} us, {draws:0} draws with the ground");
        if (seen != 0 || gone != 0) fails.Add($"a frame allocates {seen} B, out of the view {gone} B");
        if (draws > 2) fails.Add($"out of the view they are {draws:0} draws");
        away = false;
        s.Step();
        NameSignArt.Still = 30;
        s.C.Redraw();
        s.Step();
        await Shown(s, "the same ones redrawn");
        // as many steps in the swing as those after the switch
        s.C.Redraw();
        s.Step();
        await Settle();
        using var before = await Drawn();
        Settings.OriginalInventory = true;
        HeadSigns.ShowAsChosen();
        await Frames(30);
        if (s.Signs.Drawn || s.Movie == null) fails.Add("the option does not bring the movie");
        Settings.OriginalInventory = false;
        HeadSigns.ShowAsChosen();
        await Frames(5);
        s.Step();
        await Settle();
        using var after = await Drawn();
        var (apart, _, picture) = TargetBarLookDriver.Compare(before, after, true);
        if (Arg("--out") is { } dir) picture.SavePng(Path.Combine(dir, "switched.png"));
        picture.Dispose();
        GD.Print($"emoticon look: the original way and back: {apart} pixels differ");
        if (apart > 0 || !s.Signs.Drawn) fails.Add($"the original way and back: {apart} pixels differ");
        NameSignArt.Still = -1;
        s.Layer.QueueFree();
        await Frames(2);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    /// <summary>Only the ground: all of it has one colour.</summary>
    static bool Plain(Image i)
    {
        var first = i.GetPixel(0, 0);
        for (int y = 0; y < i.GetHeight(); y += 3) for (int x = 0; x < i.GetWidth(); x += 3) if (i.GetPixel(x, y) != first) return false;
        return true;
    }

    async Task<Image> Drawn()
    {
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return SeenPicture.Of(GetViewport());
    }
}
