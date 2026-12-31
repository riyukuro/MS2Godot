using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// The films of the cut scenes drawn by the engine beside their movies, at the same frames. Arguments: --measure FILM: only tells where the
/// running movie has its parts, frame by frame; --only 3,8-12: the films with these numbers; --steps N: how many even steps of a film are
/// compared beside the first, middle and last frame of each of its pictures; --seed S: N frames anywhere in the film instead of all these, and it is left while it runs;
/// --costs: what the frames of a film take, instead of the
/// pictures; --memory ours|movie: what the films hold in that form alone, and what is left of it seconds after they are gone;
/// --times N: whole frames as fast as they come, the forms in turn N times, --seconds S of a film at the most; --size WxH; --text PERCENT: the player's text size; --language XX; --languages kr,en: the films once in each of these that the data has; --out DIR: movie, engine and difference of what differs (--all: of every picture); --allow N:
/// pixels that may differ in a picture.
/// </summary>
public sealed partial class CutSceneFilmCheck : Node
{
    const double Frame = 1000.0 / 60;
    readonly List<string> fails = new();
    double now = 1_000_000.5;
    UiAssets assets;
    UiModel model;
    CanvasLayer layer;

    static string Arg(string name) => MailWindowCheck.Arg(name);
    static void Say(string what) => GD.Print("cut scene film: " + what);

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) Say("FAIL " + f);
        Say(fails.Count == 0 ? "ALL OK" : "FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async Task Run()
    {
        LetterLine.AsTheMovies = true;
        GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
        if (Arg("--size")?.Split('x') is [var w, var h]) GetWindow().Size = new Vector2I(int.Parse(w), int.Parse(h));
        await Frames(3);
        assets = UiAssets.Shared(PackSet.Shared(Settings.DataDir));
        if (Arg("--language") is { } language) assets.Language = language;
        if (int.TryParse(Arg("--text"), out int percent)) Settings.TextSize = percent;
        UiCode.Load(Settings.DataDir);
        model = new UiModel(GameTables.Shared(assets.Packs, assets.Language));
        AddChild(layer = new CanvasLayer());
        if (Arg("--measure") is { } film) { await Measure(film); return; }
        paneArt = NativeWindowArt.Finish(NativeWindowArt.StartPart(assets, CutSceneFilmCanvas.Movie, CutSceneFilmCanvas.Ask), assets, CutSceneFilmCanvas.Movie, CutSceneFilmCanvas.Ask);
        if (paneArt.Pictures.Broken is { } broken) { fails.Add(broken); return; }
        bool costs = OS.GetCmdlineUserArgs().Contains("--costs");
        string memory = Arg("--memory");
        int pairs = int.TryParse(Arg("--times"), out int n) ? n : 0;
        if (memory != null) await Drain();
        int shown = 0;
        var languages = Arg("--languages")?.Split(',') ?? [assets.Language];
        foreach (string folder in languages)
        {
            if (!assets.Packs.Exists("Xml", $"string/{folder}/stringcommon.xml")) { Say($"no texts in {folder}"); continue; }
            assets.Language = folder;
            for (int i = 0; i < Films.Length; i++)
            {
                if (!Asked(i + 1)) continue;
                if (assets.Packs.FindByFileName("Resource/Gfx", Films[i] + ".gfx") == null) { Say($"{i + 1} {Films[i]}: not shipped"); continue; }
                shown++;
                if (pairs > 0) await Times(i + 1, Films[i], pairs); else if (memory != null) await Holds(i + 1, Films[i], memory == "ours"); else if (costs) await Costs(i + 1, Films[i]); else await Look(i + 1, Films[i]);
            }
        }
        Say($"{shown} films at {GetViewport().GetVisibleRect().Size}, {string.Join(' ', languages)}");
        if (shown == 0) fails.Add("no film");
    }

    /// <summary>Every film a field's script plays, in the order of their names.</summary>
    static readonly string[] Films =
    {
        "Aftermath_Madria", "awaken", "Cut_BeyondLink_CCTV", "Cut_Blackstar_Crash", "Cut_Farewell_Vision", "Cut_Remember_Vision", "Cut_Vivid_Dream", "DestinyofMika", "jobChangeStory",
        "jobChange_Assassin", "jobChange_berserker", "jobChange_heavy", "jobChange_knight", "jobChange_priest", "jobChange_ranger", "jobChange_RBlader", "jobChange_soul", "jobChange_striker",
        "jobChange_thief", "jobChange_wizard", "KatvanIntroMovie", "Kritias_EpicCutScene07_01", "Kritias_EpicCutScene07_02", "Kritias_EpicCutScene_second_01", "lumieragonhistory",
        "MasterSkill_Assassin", "MasterSkill_berserker", "MasterSkill_heavy", "MasterSkill_knight", "MasterSkill_priest", "MasterSkill_ranger", "MasterSkill_RBlader", "MasterSkill_soul",
        "MasterSkill_striker", "MasterSkill_thief", "MasterSkill_wizard", "MemoryofDragon", "Nutaman_intro", "ProphecyofFall", "Royal_IshuraRemember", "Starlight_expedition", "the_empress_of_a_dungeon",
    };

    static bool Asked(int number)
    {
        if (Arg("--only") is not { } only) return true;
        foreach (string some in only.Split(','))
        {
            var ends = some.Split('-');
            if (number >= int.Parse(ends[0]) && number <= int.Parse(ends[^1])) return true;
        }
        return false;
    }

    // ---- both forms

    NativeWindowArt paneArt, filmArt;
    MovieDialog movie, ours;
    CutSceneMovieController first, second;

    void Close()
    {
        if (movie == null) return;
        movie.Free();
        ours.Free();
        filmArt?.EndReads();
        (movie, ours, filmArt) = (null, null, null);
    }

    /// <summary>Both panes with a film in them, at its first frame.</summary>
    async Task Open(string film)
    {
        Close();
        var window = GetViewport().GetVisibleRect().Size;
        CutSceneMovieController New() => new(new CutSceneMovie(static _ => { }), static () => false, static () => null) { SwfFrameRate = 60, TickMs = () => (uint)now };
        (first, second) = (New(), New());
        movie = new MovieDialog(assets, first, model, window) { OwnMovie = true };
        ours = new MovieDialog(assets, second, model, window, native: NativeCutSceneFilm.NewHost(second));
        var part = second.Native;
        ours.View.AddNative(part.Root, () => new CutSceneFilmCanvas(part, assets, paneArt, () => filmArt, ours.View.ResolveImage, fails.Add));
        foreach (var d in new[] { movie, ours })
        {
            layer.AddChild(d);
            d.View.AutoPlay = false;
            d.Player.Clock = () => now;
        }
        first.Play(film + ".swf");
        second.Play(film + ".swf");
        ulong from = Time.GetTicksUsec();
        var made = NativeWindowArt.StartPart(assets, film, CutSceneFilmCanvas.AskFilm);
        while (!NativeWindowArt.AtlasesTaken(made, assets)) await Frames(1);
        ulong read = Time.GetTicksUsec();
        filmArt = NativeWindowArt.Finish(made, assets, film, CutSceneFilmCanvas.AskFilm);
        Say($"{film}: read in {(read - from) / 1000.0:0.0} ms beside the frames, {(Time.GetTicksUsec() - read) / 1000.0:0.00} ms in a frame");
        if (filmArt.Pictures.Broken is { } broken) { fails.Add($"{film}: {broken}"); return; }
        part.FilmReady(filmArt.Pictures.Timeline(NativeArt.Stage).Frames);
        for (int i = 0; i < 40; i++) { Step(0); await Frames(1); }
        // the movie runs by itself until its clock takes it: both from the first frame
        if (ContentOfMovie is { Frame: > 0 } ahead) movie.Player.GotoFrame(ahead, 0);
        if (!first.SwfContentUp || !second.SwfContentUp) fails.Add($"{film}: the film is not up: movie {first.SwfContentUp}, ours {second.SwfContentUp}");
    }

    /// <summary>A frame of the display; the films go on by so many seconds.</summary>
    void Step(double film)
    {
        now += Frame;
        first.StepSwf(film);
        second.StepSwf(film);
        movie.Player.Advance(Frame, 1);
        ours.Player.Advance(Frame, 1);
    }

    AsMovieClip ContentOfMovie => (first.Host.Get(first.Host.Entity, "m_swfLoader") as AsLoader)?.Children[0] as AsMovieClip;
    static int TextsIn(AsContainer of) => of == null ? 0 : of.Children.Sum(c => c is AsTextField { text.Length: > 0 } ? 1 : TextsIn(c as AsContainer));
    int FrameOfMovie => ContentOfMovie?.Frame ?? -1;

    async Task<Image> Drawn(bool own)
    {
        (movie.Visible, ours.Visible) = (!own, own);
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        return all;
    }

    /// <summary>The frames that are compared: even steps, and the first, the middle and the last frame of each picture.</summary>
    SortedSet<int> Stops(int frames)
    {
        int steps = int.TryParse(Arg("--steps"), out int n) ? n : 8;
        var stops = new SortedSet<int> { 0, frames - 1 };
        if (int.TryParse(Arg("--seed"), out int seed))
        {
            var any = new Random(seed);
            for (int i = 0; i < steps; i++) stops.Add(any.Next(frames));
            stops.Remove(frames - 1);       // and it is left there
            return stops;
        }
        for (int i = 1; i < steps; i++) stops.Add(i * frames / steps);
        if (steps > 0)
            foreach (var part in filmArt.Pictures.Tracks(NativeArt.Stage, true).Parts)
            {
                int last = part.Frames.Length - 1;
                while (last > part.First && part.Frames[last].Mul.A <= 0) last--;
                stops.UnionWith([part.First, (part.First + last) / 2, last]);
            }
        return stops;
    }

    async Task Look(int number, string film)
    {
        await Open(film);
        if (filmArt.Pictures.Broken != null) return;
        int allow = int.TryParse(Arg("--allow"), out int n) ? n : 60, frames = second.Native.FilmFrames, worst = 0, at = 0, over = 0, all = 0, lines = 0;
        double mean = 0;
        async Task Judge(string of, int f)
        {
            using var own = await Drawn(true);
            using var its = await Drawn(false);
            var (apart, thin, picture) = TargetBarLookDriver.Compare(its, own, true);
            all++;
            lines = Math.Max(lines, thin);
            mean = Math.Max(mean, Mean(its, own));
            if (apart > worst) (worst, at) = (apart, f);
            if (apart > allow) { over++; Say($"{number} {film} {of}: {apart} pixels differ"); }
            if (Arg("--out") is { } dir && (apart > allow || OS.GetCmdlineUserArgs().Contains("--all"))) picture.SavePng(System.IO.Path.Combine(dir, $"{number:00}-{assets.Language}-{of}.png"));
            picture.Dispose();
        }
        int stood = 0, texts = 0;
        foreach (int stop in Stops(frames))
        {
            Step((stop - stood) / 60.0);
            stood = stop;
            if (FrameOfMovie != stop || second.Native.Frame != stop) { fails.Add($"{film}: at frame {stop} the movie shows {FrameOfMovie}, ours {second.Native.Frame}"); return; }
            await Judge($"{stop:0000}", stop);
            texts = Math.Max(texts, TextsIn(ContentOfMovie));
        }
        // the way out of the last frame, or of a film that still runs
        bool runs = stood < frames - 1;
        first.Stop();
        second.Stop();
        for (int i = 1; i <= 50; i++)
        {
            Step(runs ? 1 / 60.0 : 0);
            if (i is 10 or 30 or 50) await Judge($"leaves-{i}", stood + i);
        }
        Say($"{number} {film} {assets.Language}: {frames} frames, {all} pictures, {over} differ; the worst {worst} pixels at {at}, thin lines at most {lines}, the mean difference at most {mean:0.000} of 255, at most {texts} texts; stops {first.SwfStops}/{second.SwfStops}");
        if (over > 0) fails.Add($"{number} {film}: {over} of {all} pictures differ, the worst by {worst} pixels at {at}");
        if (first.SwfStops != second.SwfStops || !runs && second.SwfStops != 1) fails.Add($"{film}: it said {first.SwfStops} and {second.SwfStops} times that it is over");
        Close();
    }

    static double Mean(Image a, Image b)
    {
        byte[] p = a.GetData(), q = b.GetData();
        long sum = 0;
        for (int i = 0; i < p.Length; i++) sum += Math.Abs(p[i] - q[i]);
        return sum / (double)p.Length;
    }

    /// <summary>Every frame of the film in both forms, one after the other as in the game, without the renderer's part.</summary>
    async Task Costs(int number, string film)
    {
        await Open(film);
        if (filmArt.Pictures.Broken != null) return;
        var canvas = ours.View.FindChild("CutSceneFilm", true, false) as CutSceneFilmCanvas;
        movie.Visible = ours.Visible = true;
        await Frames(2);
        int frames = second.Native.FilmFrames;
        double[] sum = { 0, 0 }, most = { 0, 0 };
        long[] bytes = { 0, 0 }, one = { 0, 0 };
        for (int f = 1; f < frames; f++)
        {
            now += Frame;
            for (int k = 0; k < 2; k++)
            {
                long b0 = GC.GetAllocatedBytesForCurrentThread(), t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                if (k == 0)
                {
                    first.StepSwf(1 / 60.0);
                    movie.View.AutoPlay = true;
                    movie.View._Process(Frame / 1000);
                    movie.View.AutoPlay = false;
                }
                else
                {
                    second.StepSwf(1 / 60.0);
                    if (canvas.IsProcessing()) canvas._Process(Frame / 1000);
                }
                double us = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMicroseconds;
                long b = GC.GetAllocatedBytesForCurrentThread() - b0;
                sum[k] += us;
                bytes[k] += b;
                (most[k], one[k]) = (Math.Max(most[k], us), Math.Max(one[k], b));
            }
        }
        if (second.Native.Frame != frames - 1) fails.Add($"{film}: ours stands at {second.Native.Frame} of {frames}");
        Say($"{number} {film}: {frames} frames; the movie {sum[0] / frames:0.0} us a frame, the longest {most[0]:0}, {bytes[0] / frames} bytes; ours {sum[1] / frames:0.0} us, the longest {most[1]:0}, {bytes[1]} bytes in all, the most in one {one[1]}");
        Close();
    }

    // ---- whole frames

    const double Begins = 1;        // seconds from the asking on that are told apart: the film is read in them

    /// <summary>Both forms in turn, by the real clock and as fast as the frames come: what a player's frames take while a film runs.</summary>
    async Task Times(int number, string film, int pairs)
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        var screen = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(screen, true);
        double seconds = double.TryParse(Arg("--seconds"), out double s) ? s : 12;
        var all = new List<double[]>[] { new(), new() };
        for (int pair = 0; pair < pairs; pair++)
            for (int turn = 0; turn < 2; turn++)
            {
                int k = (turn + pair) % 2;
                all[k].Add(await Run(k == 1));
                if (fails.Count > 0) return;
            }
        for (int k = 0; k < 2; k++)
        {
            string Mid(int i, string form = "0.000")
            {
                var of = all[k].Select(r => r[i]).Order().ToArray();
                return $"{of[of.Length / 2].ToString(form)} ({of[0].ToString(form)}-{of[^1].ToString(form)})";
            }
            Say($"{number} {film} {(k == 1 ? "ours " : "movie")} x{pairs}: frame ms average {Mid(0)}, median {Mid(1)}, worst 1% {Mid(2)}, worst 0.1% {Mid(3)}; the first second's average {Mid(4)}, its longest {Mid(5)}; "
                + $"renderer {Mid(6)}, card {Mid(7)}; draw calls {Mid(8, "0.0")}, frames {Mid(9, "0")}");
        }

        async Task<double[]> Run(bool own)
        {
            await Drain();
            var c = new CutSceneMovieController(new CutSceneMovie(static _ => { }), static () => false, static () => null) { SwfFrameRate = 60 };
            NativeWindowArt art = null;
            Task<NativeWindowArt> made = null;
            List<double> first = new(), rest = new(), cpu = new(), gpu = new();
            double calls = 0, clock = 0;
            long last = System.Diagnostics.Stopwatch.GetTimestamp();
            var dialog = new MovieDialog(assets, c, model, GetViewport().GetVisibleRect().Size, native: own ? NativeCutSceneFilm.NewHost(c) : null) { OwnMovie = !own };
            if (own)
            {
                dialog.View.AddNative(c.Native.Root, () => new CutSceneFilmCanvas(c.Native, assets, paneArt, () => art, dialog.View.ResolveImage, fails.Add));
                made = NativeWindowArt.StartPart(assets, film, CutSceneFilmCanvas.AskFilm);
            }
            layer.AddChild(dialog);
            c.Play(film + ".swf");
            int read = ReadInFrames;
            while (clock < Begins + seconds && c.SwfStops == 0 && fails.Count == 0)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                long at = System.Diagnostics.Stopwatch.GetTimestamp();
                double ms = System.Diagnostics.Stopwatch.GetElapsedTime(last, at).TotalMilliseconds;
                last = at;
                (clock < Begins ? first : rest).Add(ms);
                clock += ms / 1000;
                cpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(screen) + RenderingServer.GetFrameSetupTimeCpu());
                gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(screen));
                calls += RenderingServer.ViewportGetRenderInfo(screen, RenderingServer.ViewportRenderInfoType.Canvas, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
                if (made != null && NativeWindowArt.AtlasesTaken(made, assets))
                {
                    art = NativeWindowArt.Finish(made, assets, film, CutSceneFilmCanvas.AskFilm);
                    made = null;
                    if (art.Pictures.Broken is { } broken) fails.Add($"{film}: {broken}");
                    else c.Native.FilmReady(art.Pictures.Timeline(NativeArt.Stage).Frames);
                }
                c.StepSwf(ms / 1000);
            }
            if (own) NoneRead(film, read);
            if (rest.Count < 100) fails.Add($"{film}: only {rest.Count} frames");
            if (own && c.Native.Frame < 60 || !c.SwfContentUp) fails.Add($"{film}: it did not play");
            dialog.Free();
            art?.EndReads();
            rest.Sort();
            cpu.Sort();
            gpu.Sort();
            double Worst(double part) => rest.TakeLast(Math.Max(1, (int)(rest.Count * part))).Average();
            return [rest.Average(), rest[rest.Count / 2], Worst(.01), Worst(.001), first.Average(), first.Max(), cpu[cpu.Count / 2], gpu[gpu.Count / 2], calls / cpu.Count, rest.Count];
        }
    }

    // the atlases a frame read itself or waited for
    static int ReadInFrames => UiAssets.AtlasMainReads + UiAssets.AtlasWaits;

    void NoneRead(string film, int before)
    {
        if (ReadInFrames != before) fails.Add($"{film}: frames read {ReadInFrames - before} atlases themselves or waited for them");
    }

    // ---- what a film holds

    static (double Texture, double Managed, double Own, double Resident) Held()
    {
        double resident = 0;
        foreach (string line in System.IO.File.ReadLines("/proc/self/status"))
            if (line.StartsWith("VmRSS:", StringComparison.Ordinal)) resident = double.Parse(line[6..^2]) / 1024;
        return (Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed) / 1048576, GC.GetTotalMemory(false) / 1048576.0, Performance.GetMonitor(Performance.Monitor.MemoryStatic) / 1048576, resident);
    }

    /// <summary>What nobody holds any more is gone: the parsed movies go some seconds after their last use.</summary>
    async Task Drain()
    {
        await ToSignal(GetTree().CreateTimer(6.5), SceneTreeTimer.SignalName.Timeout);
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await Frames(3); }
    }

    /// <summary>One form of a film alone, from its asking to its last frame and gone again.</summary>
    async Task Holds(int number, string film, bool own)
    {
        var before = Held();
        var c = new CutSceneMovieController(new CutSceneMovie(static _ => { }), static () => false, static () => null) { SwfFrameRate = 60, TickMs = () => (uint)now };
        var dialog = new MovieDialog(assets, c, model, GetViewport().GetVisibleRect().Size, native: own ? NativeCutSceneFilm.NewHost(c) : null) { OwnMovie = !own };
        NativeWindowArt art = null;
        if (own) dialog.View.AddNative(c.Native.Root, () => new CutSceneFilmCanvas(c.Native, assets, paneArt, () => art, dialog.View.ResolveImage, fails.Add));
        layer.AddChild(dialog);
        dialog.View.AutoPlay = false;
        dialog.Player.Clock = () => now;
        c.Play(film + ".swf");
        int read = ReadInFrames;
        if (own)
        {
            var made = NativeWindowArt.StartPart(assets, film, CutSceneFilmCanvas.AskFilm);
            while (!NativeWindowArt.AtlasesTaken(made, assets)) await Frames(1);
            art = NativeWindowArt.Finish(made, assets, film, CutSceneFilmCanvas.AskFilm);
            if (art.Pictures.Broken is { } broken) { fails.Add($"{film}: {broken}"); dialog.Free(); return; }
            c.Native.FilmReady(art.Pictures.Timeline(NativeArt.Stage).Frames);
        }
        var most = before;
        int f = 0;
        for (; f < 6000 && c.SwfStops == 0; f++)
        {
            now += Frame;
            c.StepSwf(Frame / 1000);
            dialog.Player.Advance(Frame, 1);
            if (f % 60 != 20) { if (f % 8 == 0) await Frames(1); continue; }
            await Frames(2);
            GC.Collect();
            var at = Held();
            most = (Math.Max(most.Texture, at.Texture), Math.Max(most.Managed, at.Managed), Math.Max(most.Own, at.Own), Math.Max(most.Resident, at.Resident));
        }
        if (c.SwfStops != 1) fails.Add($"{film}: it did not end");
        if (own) NoneRead(film, read);
        dialog.Free();
        art?.EndReads();
        art = null;
        await Drain();
        var after = Held();
        Say($"{number} {film} {(own ? "ours" : "movie")}: {f} frames; at most +{most.Texture - before.Texture:0.0} MB of pictures, +{most.Managed - before.Managed:0.0} MB managed, +{most.Own - before.Own:0.0} MB of the engine, +{most.Resident - before.Resident:0} MB resident; "
            + $"left after it {after.Texture - before.Texture:+0.0;-0.0;0} / {after.Managed - before.Managed:+0.0;-0.0;0} / {after.Own - before.Own:+0.0;-0.0;0} / {after.Resident - before.Resident:+0;-0;0} MB");
    }

    async Task Measure(string film)
    {
        var state = new CutSceneMovie(static _ => { });
        var c = new CutSceneMovieController(state, static () => Arg("--key") != null, static () => Arg("--key")) { SwfFrameRate = 60 };
        var movie = new MovieDialog(assets, c, model, GetViewport().GetVisibleRect().Size) { OwnMovie = true };
        layer.AddChild(movie);
        movie.View.AutoPlay = false;
        movie.Player.Clock = () => now;
        int leave = int.Parse(Arg("--answer") ?? "-1"), until = int.Parse(Arg("--until") ?? "6000");
        Say($"window {GetViewport().GetVisibleRect().Size} stage {movie.Player.StageW}x{movie.Player.StageH} view {movie.View.GetGlobalTransformWithCanvas()}");
        c.Play(film + ".swf");
        bool gone = false;
        c.HideComplete += () => gone = true;
        var was = new Dictionary<string, string>();
        int f = 0, last = -1;
        for (; f < until && !gone; f++)
        {
            if (f == leave) { Say($"{f}: the exit is answered"); Answer(c); }
            now += Frame;
            c.StepSwf(Frame / 1000);
            movie.Player.Advance(Frame, 1);
            if (f % 8 == 0) await Frames(1);
            Tell(f, c, was);
            if (c.SwfStops > 0 && last < 0) { last = f; Say($"{f}: the film says it is over"); }
            if (last > 0 && f == last + 30) { c.Stop(); Say($"{f}: stop"); }
        }
        Say($"{f}: gone {gone}");
    }

    /// <summary>What the box's yes does to the pane.</summary>
    static void Answer(CutSceneMovieController c) =>
        typeof(CutSceneMovieController).GetMethod("OnExitAnswered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(c, null);

    static void Tell(int f, CutSceneMovieController c, Dictionary<string, string> was)
    {
        void Line(string name, object o, int deep)
        {
            string now = "none";
            if (o is AsDisplayObject d)
            {
                var b = d.GetBounds(null);
                now = $"visible {d.visible} alpha {d.alpha:0.####} at {d.x:0.##},{d.y:0.##} scale {d.scaleX:0.####},{d.scaleY:0.####} box {b.X:0.##},{b.Y:0.##} {b.W:0.##}x{b.H:0.##}{(d is AsMovieClip m && deep < 2 ? $" frame {m.Frame}" : "")}{(d is AsTextField t ? $" text '{t.text}' {t.textWidth:0.##}x{t.textHeight:0.##} {t.autoSize} fits {t.TextAutoSize} first line at {t.FirstLineTop(1, 1, null) - t.Box.Y:0.##}" : "")}";
                // the frames of the film itself are its own
                if (name == "film") now = now[..now.IndexOf(" box", StringComparison.Ordinal)] + (((AsMovieClip)d).Frame == 0 ? " first" : "");
            }
            if (!was.TryGetValue(name, out var old) || old != now) { was[name] = now; Say($"{f}: {name} {now}"); }
            if (name != "film" && deep > 0 && o is AsContainer box)
                for (int i = 0; i < box.Children.Count; i++) Line($"{name}/{i}:{box.Children[i].name}", box.Children[i], deep - 1);
        }
        if (c.Host?.Entity is not { } e) return;
        foreach (string child in new[] { "m_bg", "m_videoPlayer" }) Line(child, c.Host.Child(child), 0);
        Line("m_exit", c.Host.Child("m_exit"), 3);
        var loader = c.Host.Get(e, "m_swfLoader") as AsLoader;
        Line("loader", loader, 0);
        if (loader is { Children.Count: > 0 }) Line("film", loader.Children[0], 0);
        Line("pane", e, 0);
    }
}
