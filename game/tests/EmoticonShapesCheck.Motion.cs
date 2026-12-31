using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

// the clips while the renderer steps through them, and the meshes over fields that come and go
public sealed partial class EmoticonShapesCheck
{
    static int Number(string arg, int otherwise) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(arg + "=", StringComparison.Ordinal)) is { } a ? int.Parse(a[(arg.Length + 1)..]) : otherwise;

    // every other picture whose clips have outlines and that is drawn with a PopupInk: the marks of the houses, the arrow of a portal and the
    // cards of the finger game with their light
    List<(string Name, NativePicture Picture)> Others()
    {
        var others = new List<(string, NativePicture)>();
        foreach (string movie in new[] { HouseSignArt.Movie, QuestArrowSignArt.Movie })
        {
            var layouts = new NativeArt(assets);
            var pics = new NativePictures(layouts, movie);
            foreach (string name in layouts.ClassesOf(movie, "").Distinct().OrderBy(static n => n, StringComparer.Ordinal))
                if (pics.Playing(name, Transform2D.Identity) is { LacksShapes: true } p) others.Add((name, p));
        }
        foreach (string card in new[] { "rock", "paper", "scissors" })
        {
            string movie = EmoticonCardArt.Prefix + card;
            var pics = new NativePictures(new NativeArt(assets), movie);
            if (EmoticonCardArt.LightOf(pics) is { LacksShapes: true } light) others.Add((movie, light));
        }
        return others;
    }

    /// <summary>The arrow over a portal and the light over a card, which their signs ask for before they draw them: they come after a wait, with
    /// their meshes, so that their first drawing has no outline by itself.</summary>
    async Task First()
    {
        var arrow = QuestArrowSignArt.Of(assets);
        var card = EmoticonCardArt.Of(assets, EmoticonCardArt.Prefix + "rock");
        await Until(() => arrow.Read && card.Read, "the arrow and the card");
        if (!arrow.Usable || !card.Usable) { fails.Add(arrow.Gap ?? card.Gap ?? "no arrow or no card"); return; }
        await One("the arrow over a portal", arrow, () => arrow.Ready(true), ink => arrow.Paint(ink, true));
        await One("the light over a card", card, () => card.LightReady, card.PaintLight);

        async Task One(string what, HeadSignArt of, Func<bool> ready, Action<PopupInk> paint)
        {
            of.Opened();
            of.Came += Nothing;
            if (ready()) fails.Add(what + " is there at once: the check sees nothing");
            await Until(ready, what);
            NativePicture.Listed = NativePicture.Alone = 0;
            var ink = new PopupInk(root, art.Fps, FrameRateClock.RenderTime);
            paint(ink);
            GD.Print($"emoticon shapes: {what}, first drawing: {NativePicture.Listed} pieces, {NativePicture.Alone} outlines by themselves");
            if (NativePicture.Listed == 0) fails.Add(what + " draws nothing");
            if (NativePicture.Alone > 0) fails.Add($"{what}: {NativePicture.Alone} outlines are drawn by themselves");
            await Frames(2);
            ink.Free();
            of.Came -= Nothing;
            of.Closed();
        }
    }

    /// <summary>What goes wrong while a sign waits: a picture that cannot be made is answered with none, once, so that nobody waits for ever; and
    /// an atlas that was read for a window and let go with it before the picture took it is read once more, not in the frame that shows it.</summary>
    async Task Wrong()
    {
        int told = 0;
        void Told() => told++;
        art.Came += Told;
        foreach (var (what, make) in new (string, Func<NativePictures, NativePicture[]>)[]
        {
            ("a picture whose making fails", static _ => throw new InvalidOperationException("the check's own")),
            ("a picture whose outlines fail", static _ => [new NativePicture { Loops = [null] }]),
        })
        {
            told = 0;
            NativePicture[] got = null;
            await Until(() => art.Pictures.Later(what, Transform2D.Identity, 0, make, out got), what);
            if (got.Length != 0 || told != 1) fails.Add($"{what}: {got.Length} pictures, told {told} times");
        }
        art.Came -= Told;

        // an atlas no sign draws from, as a piece of a picture whose meshes take a while
        var (name, picture) = Others()[^1];
        string file = assets.Packs.List("Resource/Gfx").First(f => f.EndsWith("_i1.dds", StringComparison.OrdinalIgnoreCase) && !assets.AtlasThere(f, out _) && !assets.AtlasNamed(f));
        var piece = picture.AllQuads().First(static q => q.Outline == null);
        (piece.File, piece.Tex) = (file, null);
        picture.Quads.Add(piece);
        picture.Ready = false;
        foreach (var loop in picture.Loops)
            foreach (var (from, to, quads) in loop.Runs.ToArray())
                for (int i = 0; i < 100; i++) loop.Runs.Add((from, to, (PictureQuad[])quads.Clone()));
        var window = assets.ReadAtlases([file], "a window of the check");
        await Until(() => !assets.AtlasOnItsWay(file), file);
        bool Asked() => art.Pictures.Later("let go " + name, Transform2D.Identity, 0, _ => [picture], out _);
        Asked();
        await Frames(2);
        if (Asked() || !assets.AtlasNamed(file)) fails.Add($"{name}: is there before the window lets {file} go: the check sees nothing");
        UiAssets.DropAtlasReads(window);
        int named = UiAssets.AtlasReadsNamed;
        await Until(Asked, name);
        GD.Print($"emoticon shapes: an atlas let go while a picture waited for it was read ahead {UiAssets.AtlasReadsNamed - named} times more");
        if (UiAssets.AtlasReadsNamed == named) fails.Add($"{file}, let go while a picture waited for it, is read by the main thread");
        picture.Shapes?.LetGo();
    }

    static Rect2 BoxOf(NativePicture p) => p.AllQuads().Where(static q => !q.Turned).Select(static q => q.Dst).Aggregate(static (a, b) => a.Merge(b));

    /// <summary>One view has the outlines by themselves, the other the meshes, at the same places, drawn by the same code as in the game and begun
    /// in the same moment: whatever moment the renderer shows, the two are the same. All of it drifts, as over somebody who walks.</summary>
    async Task Motion(int rate, double seconds)
    {
        int step = Math.Max(1, names.Length / 10);
        var pictures = Enumerable.Range(0, 10).Select(i => names[(i * step + rate) % names.Length]).Distinct().Select(n => (Name: n, Picture: EmoticonSignArt.Of(plain, n))).ToList();
        pictures.AddRange(Others());
        const int wide = 160, high = 170, columns = 7;
        int rows = (pictures.Count + columns - 1) / columns;
        var views = new SubViewport[2];
        var layers = new List<(DrawLayer Layer, Vector2 At)>();
        var inks = new List<PopupInk>();
        double start = FrameRateClock.RenderTime;
        for (int way = 0; way < 2; way++)
        {
            var view = views[way] = new SubViewport { Size = new Vector2I(columns * wide, rows * high), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            AddChild(view);
            view.AddChild(new ColorRect { Color = new Color(0.32f, 0.45f, 0.36f), Size = view.Size });
            var host = new Node2D();
            view.AddChild(host);
            ClipShapes.Off = way == 0;
            NativePicture.Alone = 0;
            for (int i = 0; i < pictures.Count; i++)
            {
                var p = pictures[i].Picture;
                if (way == 1) ClipShapes.Of(p).Ready();
                var layer = new DrawLayer(host.GetCanvasItem(), i);
                var ink = new PopupInk(layer, art.Fps, start);
                ink.Put(p);
                inks.Add(ink);
                layers.Add((layer, new Vector2(i % columns * wide + wide / 2, i / columns * high + high / 2) - BoxOf(p).GetCenter()));
            }
            if (way == 1 && NativePicture.Alone > 0) fails.Add($"in motion {NativePicture.Alone} outlines are drawn by themselves");
        }
        ClipShapes.Off = false;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        var size = GetWindow().Size;
        GetWindow().Size = new Vector2I(160, 90);       // showing the window itself takes longer than all of this
        int before = Engine.MaxFps, looks = 0, apart = 0, most = 0, changes = 0;
        Engine.MaxFps = rate;
        await Frames(4);
        byte[] last = null;
        ulong frame = Engine.GetProcessFrames();
        long from = Stopwatch.GetTimestamp();
        var next = 0.0;
        while (Stopwatch.GetElapsedTime(from).TotalSeconds < seconds)
        {
            float t = (float)Stopwatch.GetElapsedTime(from).TotalSeconds;
            var drift = new Vector2(5 * MathF.Sin(t * 2.1f), 4 * MathF.Sin(t * 3.3f));
            foreach (var (layer, at) in layers) RenderingServer.CanvasItemSetTransform(layer.Id, new Transform2D(0, at + drift));
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (t < next) continue;
            next = t + 6.0 / rate;        // reading back holds the renderer up: between the looks it runs free
            // both textures are of the frame drawn last: nothing is drawn between the two reads
            RenderingServer.ForceSync();
            using var one = views[0].GetTexture().GetImage();
            using var other = views[1].GetTexture().GetImage();
            var (a, b) = (one.GetData(), other.GetData());
            looks++;
            if (last == null || !a.AsSpan().SequenceEqual(last)) changes++;
            last = a;
            if (a.AsSpan().SequenceEqual(b)) continue;
            for (int i = 0; i < a.Length; i++)
            {
                int d = Math.Abs(a[i] - b[i]);
                if (d == 0) continue;
                apart++;
                most = Math.Max(most, d);
            }
            if (Has("--keep"))
            {
                string to = $"{System.Environment.GetEnvironmentVariable("MS2_CHECK_OUT")}/motion-{rate}-{looks}";
                one.SavePng(to + "-outlines.png");
                other.SavePng(to + "-meshes.png");
            }
        }
        double shown = (Engine.GetProcessFrames() - frame) / Stopwatch.GetElapsedTime(from).TotalSeconds;
        Engine.MaxFps = before;
        GetWindow().Size = size;
        ClipShapes.Off = false;
        GD.Print($"emoticon shapes: {pictures.Count} pictures in motion at {shown:0} pictures a second (limit {rate}): {looks} looks, {changes} of them new; {apart} values differ, by at most {most} of 255");
        if (apart > 0) fails.Add($"in motion {apart} values differ with the meshes, limit {rate}");
        if (changes < looks * 3 / 4) fails.Add($"only {changes} of {looks} looks in motion are new: nothing plays");
        foreach (var ink in inks) ink.Free();
        foreach (var (layer, _) in layers) layer.Free();
        foreach (var (_, p) in pictures) p.Shapes?.LetGo();
        foreach (var view in views) view.QueueFree();
        await Frames(2);
    }

    async Task Gone(string when)
    {
        int waited = 0, most = 0, before = ClipShapes.Going;
        while (ClipShapes.Going > 0 && waited++ < 600)
        {
            int had = ClipShapes.Going;
            await Frames(1);
            most = Math.Max(most, had - ClipShapes.Going);
        }
        int share = Math.Max(ClipShapes.GoPerFrame, before / ClipShapes.GoFrames);
        if (most > share) fails.Add($"{when}: a frame gives {most} meshes back, not {share}");
        if (ClipShapes.Going > 0) fails.Add($"{when}: {ClipShapes.Going} meshes still wait to be given back");
    }

    void CloseField() { art.Came -= Nothing; art.Closed(); }
    void OpenField() { art.Opened(); art.Came += Nothing; }

    /// <summary>The field is left and entered: while emoticons are drawn, while meshes are being made, and with none in the air. Nothing of
    /// it adds up.</summary>
    async Task Fields(int changes)
    {
        ulong bufferBase = 0, engineBase = 0;
        async Task All() { foreach (string name in names) (await Open(name)).Free(); }
        await All();
        for (int i = 0; i <= changes; i++)
        {
            var drawn = new List<PopupInk>();
            for (int k = 0; k < 6; k++) drawn.Add(await Open(names[(i * 7 + k * 5) % names.Length]));
            if (i % 3 == 0) foreach (var ink in drawn) ink.Free();
            if (i % 3 == 2) for (int k = 0; k < 6; k++) { var ink = new PopupInk(root, art.Fps, 0); art.Paint(ink, names[(i * 11 + k * 3 + 1) % names.Length], out _); ink.Free(); }
            int held = ClipShapes.Live;
            CloseField();
            if (i % 3 != 0)
            {
                if (ClipShapes.Live == 0 || ClipShapes.Live - ClipShapes.Going <= 0) fails.Add("the meshes of a drawn emoticon go with its art");
                await Frames(2);
                foreach (var ink in drawn) ink.Free();
            }
            for (int w = 0; w < 30; w++) await Frames(1);       // what is still being made comes and goes
            await Gone($"field change {i}");
            if (ClipShapes.Live != 0) fails.Add($"field change {i}: {ClipShapes.Live} of {held} meshes are left");
            await Frames(4);
            // the first change is the measure: pages and pools have grown by then
            if (i == 0) (bufferBase, engineBase) = (Buffers(), OS.GetStaticMemoryUsage());
            else if (i == changes || i % 30 == 0)
                GD.Print($"emoticon shapes: {i} field changes: {(long)Buffers() - (long)bufferBase} bytes of buffers and {((double)OS.GetStaticMemoryUsage() - engineBase) / 1048576:0.00} MB in the engine more, {ClipShapes.Live} meshes left");
            if (Buffers() > bufferBase + 65536) fails.Add($"field change {i}: {Buffers() - bufferBase} bytes of buffers are left");
            OpenField();
        }
        for (int turn = 0; turn < 2; turn++)
        {
            await All();
            await Gone("all of them");
            GD.Print($"emoticon shapes: all opened, turn {turn + 1}: {ClipShapes.Live} meshes, {(long)Buffers() - (long)bufferBase} bytes of buffers more");
            if (ClipShapes.Live != ClipShapes.Idle) fails.Add($"{ClipShapes.Live} meshes are there, {ClipShapes.Idle} of them kept");
        }
        CloseField();
        await Gone("the end");
        await Frames(4);
        if (ClipShapes.Live != 0 || Buffers() > bufferBase + 65536) fails.Add($"at the end {ClipShapes.Live} meshes and {(long)Buffers() - (long)bufferBase} bytes of buffers are left");
        OpenField();
    }

    /// <summary>Two ask for the same emoticon in the same frame: both get it in the same one, with one set of meshes. And how soon a new one is there.</summary>
    async Task Asked()
    {
        CloseField();
        await Gone("before two ask");
        OpenField();
        int before = ClipShapes.Live;
        var inks = new PopupInk[2];
        var there = new bool[2];
        await Until(() =>
        {
            for (int i = 0; i < 2; i++)
            {
                inks[i] = new PopupInk(root, art.Fps, 0);
                art.Paint(inks[i], names[3], out bool waits);
                there[i] = !waits;
                if (waits) inks[i].Free();
            }
            if (there[0] != there[1]) fails.Add("of two who ask for the same emoticon one gets it later");
            return there[0] && there[1];
        }, names[3]);
        if (ClipShapes.Live - before != Picture(names[3]).Shapes.Meshes) fails.Add($"two who ask for the same emoticon have {ClipShapes.Live - before} meshes made, not {Picture(names[3]).Shapes.Meshes}");
        foreach (var ink in inks) ink.Free();
    }

    /// <summary>The frame in which an outline is first drawn with a mesh: whether the renderer has to make its pipelines there.</summary>
    async Task Pipelines()
    {
        static ulong Made() => RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        await Frames(30);
        for (int i = 0; i < 6; i++)
        {
            ClipShapes.Off = i < 3 != Has("--swap");
            (await Open(names[i])).Free();
            await Frames(8);
            RenderingServer.ForceSync();
            ulong before = Made();
            var ink = new PopupInk(root, art.Fps, FrameRateClock.RenderTime);
            art.Paint(ink, names[i], out _);
            double worst = 0;
            for (int f = 0; f < 6; f++)
            {
                long from = Stopwatch.GetTimestamp();
                await Frames(1);
                RenderingServer.ForceSync();
                worst = Math.Max(worst, Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            }
            GD.Print($"emoticon shapes: {names[i]} {(ClipShapes.Off ? "outlines" : "meshes")}: {Made() - before} pipelines, longest frame {worst:0.00} ms");
            ink.Free();
        }
        ClipShapes.Off = false;
    }
}
