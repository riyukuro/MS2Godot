using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The outlines of the emoticons' clips drawn as meshes (<see cref="ClipShapes"/>; needs the game data and a card). An opening lists one mesh
/// for a frame of the clip and no outline by itself, makes no buffer, and what is listed gives its meshes back. The pictures are the same with
/// the meshes and without, for the emoticons and every other picture with such clips that is drawn in the same way.
/// Arguments: --all compares every frame of the clips at 100, 150 and 200 %, not a few at 100 %; --times prints what the first and the later
/// openings take with meshes and without; --memory prints what the meshes of all emoticons take. The last two judge nothing.
/// --leave quits while workers make the meshes of all emoticons, --leave-asked while signs wait for them (--after=milliseconds the main thread
/// does nothing before it): the run has to end by itself with 0, and the engine tells of no mesh that is left.
/// --motion=seconds and --fields=times make these parts longer; --pipelines prints what the first drawing with a mesh takes.
/// </summary>
public sealed partial class EmoticonShapesCheck : Node
{
    readonly List<string> fails = new();
    UiAssets assets;
    EmoticonSignArt art;
    string[] names;
    DrawLayer root;

    static bool Has(string arg) => OS.GetCmdlineUserArgs().Contains(arg);

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.Print("emoticon shapes: FAIL " + f);
        GD.Print($"emoticon shapes: {(fails.Count == 0 ? "ALL OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        assets = FieldContents.Ui(packs);
        names = EmoticonSignArt.Names(new NativeArt(assets)).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
        art = EmoticonSignArt.Of(assets);
        await Until(() => art.Read, "the art of the emoticons");
        if (!art.Usable) { fails.Add(art.Gap); return; }
        GD.Print($"emoticon shapes: {names.Length} emoticons, data of the {(art.Pictures.Global ? "global" : "Korean")} client");
        plain = new NativePictures(new NativeArt(assets), EmoticonSignArt.Movie);
        var layer = new CanvasLayer();
        AddChild(layer);
        root = new DrawLayer(layer.GetCanvas(), 0);
        art.Opened();
        art.Came += Nothing;            // the pictures are only taken while a sign listens
        if (Has("--leave")) { Leave(); return; }
        if (Has("--leave-asked")) { await LeaveAsked(); return; }
        if (Has("--pipelines")) await Pipelines();
        if (Has("--times")) await Times();
        await Counts();
        if (Has("--memory")) await Memory();
        await Pixels();
        foreach (int rate in new[] { 60, 144 }) await Motion(rate, Number("--motion", 1));
        await Asked();
        await First();
        await Wrong();
        await Fields(Number("--fields", 3));
        art.Came -= Nothing;
        art.Closed();
        await Gone("the art is closed");
        if (ClipShapes.Idle != 0 || ClipShapes.Live != 0) fails.Add($"{ClipShapes.Live} meshes are left when the art is closed, {ClipShapes.Idle} of them kept");
        root.Free();
        await Frames(3);
    }

    static void Nothing() { }

    void Leave()
    {
        var all = names.Select(n => EmoticonSignArt.Of(plain, n)).ToList();
        int made = 0;
        for (int i = 0; i < 4; i++)
        {
            int from = i;
            Task.Run(() => { for (int n = from; n < all.Count; n += 4) { ClipShapes.Of(all[n]); System.Threading.Interlocked.Increment(ref made); } });
        }
        root.Free();
        System.Threading.Thread.Sleep(Number("--after", 3));      // the main thread does nothing else meanwhile
        GD.Print($"emoticon shapes: quits with {System.Threading.Volatile.Read(ref made)} of {all.Count} made");
    }

    // as in play: signs wait for theirs when the game is closed, the main thread busy or not
    async Task LeaveAsked()
    {
        foreach (string name in names) { var ink = new PopupInk(root, art.Fps, 0); art.Paint(ink, name, out _); ink.Free(); }
        await Frames(Number("--frames", 1));
        root.Free();
        System.Threading.Thread.Sleep(Number("--after", 3));
        GD.Print($"emoticon shapes: quits with {ClipShapes.Live} meshes made for emoticons somebody waits for");
    }

    // an emoticon opens: the first time it comes from a worker
    async Task<PopupInk> Open(string name)
    {
        PopupInk ink = null;
        int asked = 0;
        await Until(() =>
        {
            asked++;
            ink = new PopupInk(root, art.Fps, 0);
            art.Paint(ink, name, out bool waits);
            if (waits) ink.Free();
            return !waits;
        }, name);
        if (asked > 1) came.Add(asked - 1);
        return ink;
    }

    readonly List<double> came = new();     // the frames each one that was not there took to come

    static ulong Buffers() { RenderingServer.ForceSync(); return RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed); }

    async Task Counts()
    {
        int most = 0, meshes = 0, plains = 0;
        foreach (string name in names)
        {
            (await Open(name)).Free();
            var picture = Picture(name);
            int frames = picture.Loops.Sum(static l => l.Frames), made = picture.Shapes?.Meshes ?? 0, rectangles = picture.AllQuads().Count(static q => q.Outline == null);
            await Frames(1);
            ulong buffers = Buffers();
            (NativePicture.Listed, NativePicture.Alone) = (0, 0);
            var ink = new PopupInk(root, art.Fps, 0);
            art.Paint(ink, name, out bool waits);
            if (waits) fails.Add(name + ": does not stay ready");
            if (NativePicture.Alone > 0) fails.Add($"{name}: {NativePicture.Alone} outlines are drawn by themselves");
            if (NativePicture.Listed > frames + rectangles) fails.Add($"{name}: {NativePicture.Listed - rectangles} pieces with outlines are listed for {frames} frames");
            if (Buffers() is var after && after > buffers) fails.Add($"{name}: an opening makes {after - buffers} bytes of buffers");
            most = Math.Max(most, NativePicture.Listed);
            meshes += made;
            plains += rectangles;
            ink.Free();
        }
        GD.Print($"emoticon shapes: at most {most} pieces are listed for an opening, {plains} of all are plain rectangles; {meshes} meshes for all, {ClipShapes.Idle} are kept");
        if (ClipShapes.Idle > ClipShapes.MaxIdle) fails.Add($"{ClipShapes.Idle} meshes are kept, not {ClipShapes.MaxIdle}");

        // the pictures alone take two frames; the meshes are made behind them, not a frame later
        GD.Print($"emoticon shapes: a new one is there after {Median(came)} frames, {came.Average():0.0} on the average of {came.Count}");
        if (Median(came) > 2) fails.Add($"a new emoticon is there after {Median(came)} frames, not 2");

        // one that is drawn keeps its meshes, however many come after it
        var held = await Open(names[0]);
        var shapes = Picture(names[0]).Shapes;
        foreach (string name in names.Skip(1)) (await Open(name)).Free();
        if (shapes.Meshes == 0 || Picture(names[0]).Shapes != shapes) fails.Add("the meshes of a drawn emoticon are given back");
        held.Free();
    }

    NativePicture Picture(string name) => art.Pictures.Later(name, Transform2D.Identity, 0, _ => [], out var made) ? made[0] : throw new InvalidOperationException(name + " is not there");

    async Task Memory()
    {
        art.Pictures.LetGoPages();
        await Frames(10);
        var all = new List<ClipShapes>();
        var made = names.Select(n => EmoticonSignArt.Of(plain, n)).ToList();
        long managed = GC.GetTotalMemory(true);
        ulong buffers = Buffers(), engine = OS.GetStaticMemoryUsage();
        long resident = System.Environment.WorkingSet;
        foreach (var p in made) all.Add(ClipShapes.Of(p).Hold());
        await Frames(10);
        ulong with = Buffers();
        GD.Print($"emoticon shapes: all {all.Count}: {all.Sum(static s => s.Meshes)} meshes, {all.Sum(static s => s.Points)} points, {all.Sum(static s => s.Corners)} corners; "
            + $"{(with - buffers) / 1048576.0:0.0} MB of buffers, {((double)OS.GetStaticMemoryUsage() - engine) / 1048576:0.0} MB in the engine, {(GC.GetTotalMemory(true) - managed) / 1048576.0:0.0} MB managed, "
            + $"{(System.Environment.WorkingSet - resident) / 1048576.0:0.0} MB resident");
        foreach (var s in all) { s.LetGo(); s.Release(); }
        await Gone("the meshes of all");
        await Frames(10);
        GD.Print($"emoticon shapes: given back: {((double)Buffers() - buffers) / 1048576:0.0} MB of buffers, {((double)OS.GetStaticMemoryUsage() - engine) / 1048576:0.0} MB in the engine left");
    }

    NativePictures plain;

    async Task Times()
    {
        double Ms(long from) => Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        var first = new[] { new List<(double Caller, double Taken, double Free, int Waited)>(), new() };
        var later = new[] { new List<(double Caller, double Taken, double Free)>(), new() };
        // the atlas they share comes with the first one, which is not counted; a run with --swap has the two ways changed over
        (await Open(names[^1])).Free();
        for (int i = 0; i < names.Length - 1; i++)
        {
            int way = (i + (Has("--swap") ? 1 : 0)) % 2;        // 1: with meshes
            ClipShapes.Off = way == 0;
            await Frames(3);
            for (int waited = 0; ; waited++)
            {
                var ink = new PopupInk(root, art.Fps, FrameRateClock.RenderTime);
                RenderingServer.ForceSync();
                long from = Stopwatch.GetTimestamp();
                art.Paint(ink, names[i], out bool waits);
                double caller = Ms(from);
                if (waits)
                {
                    ink.Free();
                    await Frames(1);
                    continue;
                }
                RenderingServer.ForceSync();
                double taken = Ms(from);
                await Frames(7);
                RenderingServer.ForceSync();
                from = Stopwatch.GetTimestamp();
                ink.Free();
                RenderingServer.ForceSync();
                first[way].Add((caller, taken, Ms(from), waited));
                break;
            }
        }
        for (int i = 0; i < names.Length; i++)
        {
            var runs = new[] { new List<(double Caller, double Taken, double Free)>(), new() };
            for (int turn = 0; turn < 10; turn++)
            {
                int way = turn % 2;
                ClipShapes.Off = way == 0;
                if (turn < 2) (await Open(names[i])).Free();
                await Frames(1);
                RenderingServer.ForceSync();
                var ink = new PopupInk(root, art.Fps, FrameRateClock.RenderTime);
                long from = Stopwatch.GetTimestamp();
                art.Paint(ink, names[i], out _);
                double caller = Ms(from);
                RenderingServer.ForceSync();
                double taken = Ms(from);
                await Frames(1);
                RenderingServer.ForceSync();
                from = Stopwatch.GetTimestamp();
                ink.Free();
                RenderingServer.ForceSync();
                runs[way].Add((caller, taken, Ms(from)));
            }
            for (int way = 0; way < 2; way++)
                later[way].Add((Median(runs[way].Select(static r => r.Caller)), Median(runs[way].Select(static r => r.Taken)), Median(runs[way].Select(static r => r.Free))));
        }
        ClipShapes.Off = false;
        for (int way = 0; way < 2; way++)
        {
            string with = way == 1 ? "meshes  " : "outlines";
            Say($"first, {with}: calling thread", first[way].Select(static r => r.Caller));
            Say($"first, {with}: render thread", first[way].Select(static r => r.Taken - r.Caller));
            Say($"first, {with}: freeing, both", first[way].Select(static r => r.Free));
            GD.Print($"emoticon shapes: first, {with}: {first[way].Average(static r => r.Waited):0.0} frames until it is there");
            Say($"later, {with}: calling thread", later[way].Select(static r => r.Caller));
            Say($"later, {with}: render thread", later[way].Select(static r => r.Taken - r.Caller));
            Say($"later, {with}: freeing, both", later[way].Select(static r => r.Free));
        }
        var (worker, back) = (new List<double>(), new List<double>());
        foreach (string name in names)
        {
            var p = EmoticonSignArt.Of(plain, name);
            var (took, shapes) = await Task.Run(() => { long begun = Stopwatch.GetTimestamp(); var s = ClipShapes.Of(p); return (Ms(begun), s); });
            worker.Add(took);
            RenderingServer.ForceSync();
            await Frames(1);
            shapes.LetGo();
            while (ClipShapes.Going > 0)
            {
                RenderingServer.ForceSync();
                long from = Stopwatch.GetTimestamp();
                ClipShapes.GoOn(ClipShapes.GoPerFrame);
                RenderingServer.ForceSync();
                back.Add(Ms(from));
            }
        }
        Say("making the meshes, on a worker", worker);
        Say("a frame's share given back, both", back);
    }

    static double Median(IEnumerable<double> of) { var a = of.Order().ToArray(); return a[a.Length / 2]; }
    static void Say(string what, IEnumerable<double> of)
    {
        var a = of.Order().ToArray();
        GD.Print($"emoticon shapes: {what,-34} average {a.Average(),6:0.000} median {a[a.Length / 2],6:0.000} worst {a[^1],6:0.000} ms ({a.Length})");
    }

    async Task Pixels()
    {
        var pictures = names.Select(n => (Name: n, Picture: EmoticonSignArt.Of(plain, n))).ToList();
        pictures.AddRange(Others());
        var shapes = pictures.Select(static p => ClipShapes.Of(p.Picture)).ToList();
        int last = pictures.Max(static p => p.Picture.Loops.Max(static l => l.Frames));
        foreach (float scale in Has("--all") ? new[] { 1f, 1.5f, 2f } : [1f])
        {
            const int columns = 10;
            const float wide = 160, high = 150;
            var view = new SubViewport { Size = new Vector2I((int)(columns * wide * scale), (int)((pictures.Count + columns - 1) / columns * high * scale)), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            AddChild(view);
            view.AddChild(new ColorRect { Color = new Color(0.32f, 0.45f, 0.36f), Size = view.Size });
            var host = new Node2D { Scale = new Vector2(scale, scale) };
            view.AddChild(host);
            int looks = 0, apart = 0, most = 0, empty = 0;
            for (int frame = 0; frame < last; frame += Has("--all") ? 1 : 19)
            {
                var seen = new byte[2][];
                for (int way = 0; way < 2; way++)
                {
                    var items = new List<DrawLayer>();
                    NativePicture.Alone = 0;
                    for (int i = 0; i < pictures.Count; i++)
                    {
                        var p = pictures[i].Picture;
                        var box = BoxOf(p);
                        var at = new Vector2(i % columns * wide + wide / 2 + 0.35f, i / columns * high + high / 2 + 0.15f) - box.GetCenter();
                        for (int light = 0; light < 2; light++)
                        {
                            var item = new DrawLayer(host.GetCanvasItem(), items.Count, light == 1 ? glow : null);
                            RenderingServer.CanvasItemSetTransform(item.Id, new Transform2D(0, at));
                            p.Play(item.Id, Vector2.Zero, pictures[i].Picture.Loops[0].Frames, 0, light == 1, frame, way == 1 ? shapes[i] : null);
                            items.Add(item);
                        }
                    }
                    if (way == 1 && NativePicture.Alone > 0) fails.Add($"frame {frame}: {NativePicture.Alone} outlines are drawn by themselves");
                    await Frames(1);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = view.GetTexture().GetImage();
                    seen[way] = image.GetData();
                    foreach (var item in items) item.Free();
                }
                looks++;
                if (seen[0].AsSpan(4).SequenceEqual(seen[0].AsSpan(0, seen[0].Length - 4))) empty++;
                if (seen[0].AsSpan().SequenceEqual(seen[1])) continue;
                for (int i = 0; i < seen[0].Length; i += 4)
                {
                    int d = 0;
                    for (int c = 0; c < 4; c++) d = Math.Max(d, Math.Abs(seen[0][i + c] - seen[1][i + c]));
                    if (d == 0) continue;
                    apart++;
                    most = Math.Max(most, d);
                }
            }
            GD.Print($"emoticon shapes: {pictures.Count} pictures at {scale * 100:0} %, {looks} frames: {apart} pixels differ, by at most {most} of 255");
            if (apart > 0) fails.Add($"{apart} pixels differ with the meshes at {scale * 100:0} %");
            if (empty > 0) fails.Add($"{empty} frames are empty");
            view.QueueFree();
            await Frames(2);
        }
        foreach (var s in shapes) s.LetGo();
    }

    static readonly CanvasItemMaterial glow = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };

    async Task Until(Func<bool> there, string what)
    {
        ulong from = Time.GetTicksMsec();
        while (!there())
        {
            if (Time.GetTicksMsec() - from > 15000) throw new TimeoutException(what + " never comes");
            await Frames(1);
        }
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
}
