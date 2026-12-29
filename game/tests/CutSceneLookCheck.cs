using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// The bars, texts, captions and prompt of a cut scene drawn by the engine (<see cref="CutSceneCanvas"/>) beside their movie, in the same
/// frames; then every line of the language's own table in the speaker's field, and what a scene that stands costs. Arguments: --out DIR
/// saves movie, engine and difference; --only a,b: the cases whose name starts so; --language XX; --size WxH; --allow N: pixels that may
/// differ in a picture; --ours: no comparison (a wide screen, where the movie stretches words).
/// </summary>
public sealed partial class CutSceneLookCheck : Node
{
    const double Frame = 1000.0 / 60;
    readonly List<string> fails = new();
    double now = 1_000_000.5;
    MovieDialog movie, ours;
    CutSceneCinematicController first, second;
    UiAssets assets;
    UiModel model;
    CanvasLayer layer;

    static string Arg(string name) => MailWindowCheck.Arg(name);
    static bool Asked(string name) => Arg("--only") is not { } only || only.Split(',').Any(name.StartsWith);
    static void Say(string what) => GD.Print("cut scene look: " + what);

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) Say("FAIL " + f);
        Say(fails.Count == 0 ? "ALL OK" : "FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static readonly (string Name, string Text)[] Letters =
    {
        ("en", "I have waited here since the first snow fell. Will you come with me, or do you want to stay behind these walls for ever?"),
        ("ko", "\uC11C\uBC84\uB098 \uD018\uC2A4\uD2B8\uAC00 \uBCF4\uB0BC \uC218 \uC788\uB294 \uC544\uC8FC \uAE34 \uC904\uC774\uB77C\uC11C \uD55C \uC904\uC5D0 \uB2E4 \uB4E4\uC5B4\uAC00\uC9C0 \uC54A\uACE0 \uB2E4\uC74C \uC904\uB85C \uB118\uC5B4\uAC00\uC57C \uD569\uB2C8\uB2E4."),
        ("th", "\u0E19\u0E35\u0E48\u0E04\u0E37\u0E2D\u0E02\u0E49\u0E2D\u0E04\u0E27\u0E32\u0E21 \u0E17\u0E35\u0E48\u0E22\u0E32\u0E27\u0E21\u0E32\u0E01 \u0E0B\u0E36\u0E48\u0E07\u0E40\u0E0B\u0E34\u0E23\u0E4C\u0E1F\u0E40\u0E27\u0E2D\u0E23\u0E4C"),
        ("de", "Eine sehr lange Zeile mit Benachrichtigungseinstellungsm\u00F6glichkeiten, die in keine Reihe passen."),
    };
    const string Illust = "./Data/Resource/Image/Quest/illust/Neirin_normal.dds";

    static CinematicPacket.Caption Caption(string type, string a, string b, string align, float scale = 1, int lasts = 0) => new(type, a, b, align, lasts, 0, 0, scale);

    static IEnumerable<(string Name, Action<CutSceneCinematicController, int> Do, int[] At)> Cases()
    {
        static Action<CutSceneCinematicController, int> Once(Action<CutSceneCinematicController> what) => (c, f) => { if (f == 0) what(c); };
        yield return ("bars", Once(c => c.SetCinematic(3, "The gate opens.")), new[] { 3, 8, 15, 40 });
        yield return ("bars-again", (c, f) => { if (f == 0) c.SetCinematic(3, "The gate opens."); if (f == 50) c.SetCinematic(3, "And nobody is there."); }, new[] { 53, 70, 95 });
        yield return ("bars-close", (c, f) => { if (f == 0) c.SetCinematic(3, "The gate opens."); if (f == 50) c.Close(); }, new[] { 53, 70 });
        yield return ("bars-to-fade", (c, f) => { if (f == 0) c.SetCinematic(3, "The gate opens."); if (f == 12) c.SetCinematic(4, ""); }, new[] { 14, 30 });
        yield return ("fade", Once(c => c.SetCinematic(4, "")), new[] { 2, 6, 20 });
        yield return ("cut-h", Once(c => c.SetCinematic(5, "")), new[] { 5, 15, 40 });
        yield return ("cut-v", Once(c => c.SetCinematic(6, "")), new[] { 5, 15, 40 });
        yield return ("shade", Once(c => c.SetCinematic(9, "Only a shade below.")), new[] { 5, 40 });
        yield return ("title", (c, f) => { if (f == 0) c.SetOpening("The Land of Darkness", true); if (f == 90) c.SetOpening("", true); }, new[] { 10, 30, 60, 85, 100, 115, 135 });
        yield return ("story", (c, f) => { if (f == 0) c.SetOpening("Long ago three stars fell into the sea.\nNobody saw where.", false); if (f == 90) c.SetOpening("", false); }, new[] { 10, 30, 60, 85, 100, 115, 135 });
        yield return ("intro", Once(c => c.SetIntro("Long ago three stars fell into the sea.\nNobody saw where.\n\nThe first one was found by a child.")), new[] { 10, 60, 240, 280, 320, 400, 620 });
        // the client hands its texts over as they are: what the movie makes of the marks in them
        yield return ("intro-marks", Once(c => c.SetIntro(Marked)), new[] { 60, 280, 400 });
        yield return ("story-marks", Once(c => c.SetOpening(Marked, false)), new[] { 60, 85 });
        yield return ("title-marks", Once(c => c.SetOpening("The <b>Land</b> of <font size='60'>Darkness</font>", true)), new[] { 60, 85 });
        yield return ("direct-marks", Once(c => c.SetCinematic(3, "The <b>gate</b> <font color='#ffcc00'>opens</font>.")), new[] { 60 });
        foreach (var (name, text) in Letters)
        {
            yield return ("script-" + name, Once(c => c.SetScript("Neirin", text, "", 0)), new[] { 2, 12, 40 });
            yield return ("direct-" + name, Once(c => c.SetCinematic(3, text)), new[] { 60 });
        }
        yield return ("script-marks", Once(c => c.SetScript("Guard", "<font size='40'><b>Stop!</b></font>\nWho is <font color='#ffcc00'>there</font>?", "", 1)), new[] { 40 });
        for (int side = 0; side < 3; side++)
        {
            int at = side;
            yield return ("picture-" + side, (c, f) => { if (f == 0) { c.SetCinematic(3, ""); c.SetScript("Neirin", "This way.", Illust, at); } if (f == 60) c.HideScript(); }, new[] { 4, 12, 50, 64, 80 });
        }
        // the sizes there are, beside 700 x 700: 700 x 840, 712, 816, 800
        foreach (string of in new[] { "infernog_nomal", "cladia_angry", "queencbean_normal", "mushking_normal" })
            yield return ("picture-of-" + of, Once(c => c.SetScript("A", "B", Illust.Replace("Neirin_normal", of), 0)), new[] { 4, 50 });
        foreach (string type in new[] { "VerticalCaption", "NameCaption", "HorizonCaption" })
        {
            yield return (type, Once(c => c.SetCaption(Caption(type, "Madria", "Seven of the dark one", "center", 1, 1208), "Madria", "Seven of the dark one")), new[] { 5, 15, 30, 60, 80, 95 });
            yield return (type + "-short", Once(c => c.SetCaption(Caption(type, "A", "", "bottomLeft"), "A", "")), new[] { 60 });
            yield return (type + "-large", Once(c => c.SetCaption(Caption(type, "Madria", "Seven of the dark one", "topRight", 2), "Madria", "Seven of the dark one")), new[] { 60 });
            yield return (type + "-wide", Once(c => c.SetCaption(Caption(type, "A town of iron and rain", "Where the last train of the night stands", "bottomRight"), "A town of iron and rain", "Where the last train of the night stands")), new[] { 60 });
        }
        // what is up goes on when the scene does: three captions and a talk while the bars, a fade, an opening, an intro and the end come
        foreach (var (then, what) in new (string, Action<CutSceneCinematicController>)[]
        {
            ("bars", c => c.SetCinematic(3, "The gate opens.")), ("fade", c => c.SetCinematic(4, "")), ("title", c => c.SetOpening("The Land of Darkness", true)),
            ("intro", c => c.SetIntro("Long ago three stars fell into the sea.\nNobody saw where.\n\nThe first one was found by a child.")), ("close", c => c.Close()),
        })
            yield return ("over-" + then, (c, f) =>
            {
                if (f == 0) { c.SetCinematic(3, ""); c.SetScript("Neirin", "This way.", "", 0); }
                if (f == 2) foreach (var (type, align) in Three) c.SetCaption(Caption(type, "Madria", "Seven of the dark one", align), "Madria", "Seven of the dark one");
                if (f == 80) what(c);
            }, new[] { 79, 95, 200, 330 });
        yield return ("prompt", (c, f) => { if (f == 0) c.SetSkip(true, "$s_cutscene_skip_key", "$s_cutscene_skip_scene", true); if (f == 40) c.SetSkip(false, "", "", false); }, new[] { 5, 12, 35, 45, 52 });
    }

    static readonly (string Type, string Align)[] Three = { ("VerticalCaption", "topLeft"), ("NameCaption", "centerRight"), ("HorizonCaption", "topRight") };

    const string Marked = "<b>Long ago</b> three stars\n<font size='60'>fell into</font> the sea.\nNobody <font color='#ffcc00'>saw</font> where.";

    /// <summary>What ours has otherwise than the movie, on purpose: those pictures are saved and not judged.</summary>
    static bool Otherwise(string name) =>
        // the words of a long line are all there, where the movie leaves a row out
        name is "direct-en-060" or "direct-ko-060" or "direct-de-060"
        // the prompt goes with its words, the movie's loses them first
        || name is "prompt-045" or "prompt-052";

    /// <summary>How many times the pixels a case may have: a word of its own size inside a line stands a part of a pixel beside the movie's, and
    /// the captions at the right edge up to two pixels, as their own cases allow; one that is missing is more than twice as many.</summary>
    static int Loose(string name) => name.StartsWith("over-") ? 150 : name switch { "script-marks" => 8, "title-marks" => 14, _ => 1 };

    static readonly Color Back = new(0.45f, 0.55f, 0.4f);

    /// <summary>The box of what is drawn over the plain ground.</summary>
    static Rect2I Ink(Image image)
    {
        var p = image.GetData();
        int w = image.GetWidth(), l = int.MaxValue, t = 0, r = -1, b = -1;
        for (int i = 0; i + 2 < p.Length; i += 3)
        {
            if (Math.Abs(p[i] - Back.R8) + Math.Abs(p[i + 1] - Back.G8) + Math.Abs(p[i + 2] - Back.B8) < 48) continue;
            int x = i / 3 % w, y = i / 3 / w;
            if (r < 0) t = y;
            (l, r, b) = (Math.Min(l, x), Math.Max(r, x), y);
        }
        return r < 0 ? default : new Rect2I(l, t, r - l + 1, b - t + 1);
    }

    void Fresh()
    {
        movie?.QueueFree();
        ours?.QueueFree();
        var window = GetViewport().GetVisibleRect().Size;
        first = new CutSceneCinematicController(new CutSceneCinematic()) { TickMs = () => (uint)now, ClientSize = () => UiScale.ClientSize(GetWindow()) };
        second = new CutSceneCinematicController(new CutSceneCinematic()) { TickMs = () => (uint)now, ClientSize = first.ClientSize };
        movie = new MovieDialog(assets, first, model, window) { OwnMovie = true };
        ours = new MovieDialog(assets, second, model, window, native: NativeCutScene.NewHost(second));
        ours.View.AddNative(second.Native.Root, () => new CutSceneCanvas(second.Native, assets, art, ours.View.ResolveImage, fails.Add));
        foreach (var d in new[] { movie, ours })
        {
            layer.AddChild(d);
            d.View.AutoPlay = false;
            d.Player.Clock = () => now;
        }
    }
    NativeWindowArt art;

    void Step(int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            now += Frame;
            second.Native.Step();
            movie.Player.Advance(Frame, 1);
            ours.Player.Advance(Frame, 1);
        }
    }

    CutSceneCanvas Canvas => ours.View.FindChild("CutScene", true, false) as CutSceneCanvas;

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async Task<Image> Drawn(bool own)
    {
        (movie.Visible, ours.Visible) = (!own, own);
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        return all;
    }

    async Task Run()
    {
        LetterLine.AsTheMovies = true;
        Settings.OriginalInventory = false;
        GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
        if (Arg("--size")?.Split('x') is [var w, var h]) GetWindow().Size = new Vector2I(int.Parse(w), int.Parse(h));
        await Frames(3);
        assets = UiAssets.Shared(PackSet.Shared(Settings.DataDir));
        if (Arg("--language") is { } language) assets.Language = language;
        UiCode.Load(Settings.DataDir);
        model = new UiModel(GameTables.Shared(assets.Packs, assets.Language));
        var window = GetViewport().GetVisibleRect().Size;
        var back = new CanvasLayer { Layer = -5 };
        back.AddChild(new ColorRect { Color = Back, Size = window });
        AddChild(back);
        layer = new CanvasLayer();
        AddChild(layer);
        ulong from = Time.GetTicksMsec();
        art = NativeWindowArt.Finish(NativeWindowArt.StartPart(assets, CutSceneCanvas.Movie, CutSceneCanvas.Ask), assets, CutSceneCanvas.Movie, CutSceneCanvas.Ask);
        if (art.Pictures.Broken is { } broken) { fails.Add(broken); return; }
        Say($"the pictures are there after {Time.GetTicksMsec() - from} ms");
        await Look(window);
        await Texts();
        await Costs();
    }

    async Task Look(Vector2 window)
    {
        bool alone = OS.GetCmdlineUserArgs().Contains("--ours");
        int allow = int.TryParse(Arg("--allow"), out int n) ? n : 60, count = 0;
        foreach (var (name, act, at) in Cases())
        {
            if (!Asked(name) || name == "shade" && !art.Pictures.Has("cscinematic_movie_movieCinematicLight")) continue;
            Fresh();
            await Frames(2);
            Step(45);       // the movie's own prompt goes away once as it is loaded, without any words
            int f = 0;
            foreach (int stop in at)
            {
                for (; f < stop; f++) { act(first, f); act(second, f); Step(1); }
                // a speaker's picture is read beside the frames
                if (name.StartsWith("picture") && stop == at[0]) await ToSignal(GetTree().CreateTimer(.5), Godot.Timer.SignalName.Timeout);
                string of = $"{name}-{stop:000}";
                using var own = await Drawn(true);
                count++;
                if (alone) { if (Arg("--out") is { } to) own.SavePng(Path.Combine(to, of + ".png")); continue; }
                using var its = await Drawn(false);
                var (apart, lines, picture) = TargetBarLookDriver.Compare(its, own, true);
                Say($"{of}: {apart} pixels differ clearly, {lines} in lines one pixel wide");
                if (Arg("--out") is { } dir) picture.SavePng(Path.Combine(dir, of + ".png"));
                picture.Dispose();
                if (name.Contains("Caption") || name == "prompt")
                {
                    // the movie rounds their places in window pixels, so that the letters stand at another part of a pixel
                    Rect2I a = Ink(its), b = Ink(own);
                    var off = new[] { b.Position.X - a.Position.X, b.Position.Y - a.Position.Y, b.End.X - a.End.X, b.End.Y - a.End.Y };
                    // at another size the movie counts their height otherwise, up to one that lies half over the window's edge; ours stands as at this one
                    bool sized = window is { X: 1920, Y: 1080 };
                    // a name of nearly the field's width the movie makes a hair smaller; ours has room for it, on the same middle
                    if (sized && b.Size.X > a.Size.X && b.Size.X <= a.Size.X * 1.015f) { int half = (b.Size.X - a.Size.X) / 2; off[0] += half; off[2] -= half; }
                    if (!Otherwise(of) && (sized ? off.Any(o => Math.Abs(o) > 2) : Math.Max(Math.Abs(off[0]), Math.Abs(off[2])) > 4 || a.Position.Y > 0 && Math.Abs(off[1] - off[3]) > 4)) fails.Add($"{of}: its edges are off by {string.Join(" ", off)}");
                }
                else if (apart > allow * Loose(name) && !Otherwise(of)) fails.Add($"{of}: {apart} pixels differ");
            }
        }
        Say($"{count} pictures at {window}");
    }

    /// <summary>Every text a field's script may say, in the speaker's field: none loses a word, and none is too small to read.</summary>
    async Task Texts()
    {
        if (!Asked("texts")) return;
        Fresh();
        second.SetScript("A", "B", "", 0);
        Step(1);
        await Frames(3);
        int all = 0, smaller = 0, cut = 0, tiny = 0;
        float least = 1, letters = float.MaxValue, px = Math.Abs(Canvas.GetGlobalTransformWithCanvas().Scale.X);
        string worst = "";
        foreach (string raw in model.Tables.TriggerStrings.Texts)
        {
            if (raw.Length == 0) continue;
            all++;
            var (size, filled) = Canvas.ScriptSize(raw);
            if (size < 1) smaller++;
            if (size < least) (least, worst) = (size, raw);
            // what a mark in the text makes small is as small in the movie
            float high = Canvas.ScriptLetters("A") * size;
            letters = Math.Min(letters, high);
            if (high < CutSceneCanvas.LeastOnPc) { tiny++; Say($"small: {high * px:0.0} px, {raw.Length} chars, {raw.Count(c => c == '\n')} breaks"); }
            if (filled > 1.01f) fails.Add($"text {raw}: {filled:0.00} of the field");
            if (Canvas.RowsLost(raw).Lost is > 0 and var lost && cut++ < 8) fails.Add($"text {raw}: {lost} rows are not on the screen");
        }
        Say($"texts {assets.Language}: {all}, {smaller} are drawn smaller, {cut} lose rows, {tiny} have letters under {CutSceneCanvas.LeastOnPc * px:0.0} px (the smallest {letters * px:0.0}), the least at {least:0.00}: {worst.Replace('\n', '|')}");
        if (all == 0) fails.Add("no texts");
        if (tiny > 0) fails.Add($"{tiny} texts are too small to read");
        if (Arg("--out") is not { } dir || worst == "") return;
        second.SetScript("Neirin", worst, "", 0);
        second.SetSkip(true, "$s_cutscene_skip_key", "$s_cutscene_skip_scene", true);
        Step(60);
        using var picture = await Drawn(true);
        picture.SavePng(Path.Combine(dir, $"text-{assets.Language}.png"));
    }

    /// <summary>What the scene costs in both forms while its bars move, and when it stands.</summary>
    async Task Costs()
    {
        if (!Asked("cost")) return;
        Fresh();
        movie.Visible = ours.Visible = true;
        await Frames(2);
        void Begin(CutSceneCinematicController c, int round)
        {
            c.SetCinematic(round % 2 == 0 ? 3 : 4, "The gate opens.");
            c.SetScript("Neirin", "This way.", "", 0);
        }
        var canvas = Canvas;
        double[] fast = { double.MaxValue, double.MaxValue };
        long rest = 0;
        int turned = 0;
        for (int round = 0; round < 6; round++)
        {
            double[] spent = { 0, 0 };
            Begin(first, round);
            Begin(second, round);
            for (int f = 0; f < 80; f++)
            {
                now += Frame;
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                movie.View.AutoPlay = true;
                movie.View._Process(Frame / 1000);
                movie.View.AutoPlay = false;
                long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                second.Native.Step();
                if (canvas.IsProcessing()) canvas._Process(Frame / 1000);
                spent[0] += System.Diagnostics.Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds / 80;
                spent[1] += System.Diagnostics.Stopwatch.GetElapsedTime(t1).TotalMicroseconds / 80;
            }
            if (round > 0) (fast[0], fast[1]) = (Math.Min(fast[0], spent[0]), Math.Min(fast[1], spent[1]));
            await Frames(1);
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                now += Frame;
                second.Native.Step();
                if (canvas.IsProcessing()) { turned++; canvas._Process(Frame / 1000); }
            }
            if (round > 0) rest += GC.GetAllocatedBytesForCurrentThread() - b0;
        }
        Say($"cost: the movie {fast[0]:0} us a frame, ours {fast[1]:0}; at rest {rest} bytes, {turned} frames drawn");
        if (rest > 0) fails.Add($"{rest} bytes at rest");
        if (turned > 0) fails.Add($"{turned} frames drawn at rest");
        if (fast[1] > fast[0] + 1) fails.Add("ours costs more than the movie");
    }
}
