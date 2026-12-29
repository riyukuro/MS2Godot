using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// The mouse pointer drawn by the engine (<see cref="PointerCanvas"/>) beside the cursor movie: every type at rest, through a press and a
/// release, the talking hand's loop, and hints of several lengths. Then what the engine's costs: nothing at rest or when it moves.
/// Arguments: --out DIR saves movie, engine and difference; --scale 200: that interface size in percent; --cursor 150: that pointer size;
/// --allow N: differing pixels per picture at 100 % (default 12, more with a hint).
/// </summary>
public sealed partial class PointerLookCheck : Node
{
    static readonly Vector2 At = new(90, 70);
    readonly List<string> fails = new();

    static string Arg(string name)
    {
        var args = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    static int Number(string name, int other) => int.TryParse(Arg(name), out int n) ? n : other;

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.Print("pointer look: FAIL " + f);
        GD.Print($"pointer look: {(fails.Count == 0 ? "ALL OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static IEnumerable<(string Name, int Type, CursorFace.Acts Act, int Frame, string Hint)> Cases()
    {
        for (int type = 0; type < CursorFace.Labels.Length; type++)
        {
            string name = $"{type:00}-{CursorFace.Labels[type]}";
            if (SystemCursorShapes.KeepsMovie(type))
            {
                foreach (int frame in new[] { 2, 6, 7, 8, 9, 13, 14, 15, 20 }) yield return ($"{name}-loop{frame:00}", type, CursorFace.Acts.Rest, frame, "");
                foreach (string hint in new[] { "A", "Talk", "Guard of the western gate, retired", "$s_cursor_talk", "Ä 話 Ж" }) yield return ($"{name}-hint{hint.Length:00}", type, CursorFace.Acts.Rest, 3, hint);
                continue;
            }
            yield return (name, type, CursorFace.Acts.Rest, 0, "");
            foreach (var act in new[] { CursorFace.Acts.Down, CursorFace.Acts.Up })
                for (int frame = 0; frame < CursorFace.Frames(type, act); frame++) yield return ($"{name}-{act}{frame:00}", type, act, frame, "");
        }
    }

    async Task Run()
    {
        Settings.OriginalInventory = true;
        var wanted = GetWindow().Size;
        GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;   // the window's own pixels, as in the game
        UiScale.SetExtraScale(Number("--scale", 100));
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        float size = Number("--cursor", 100) / 100f;
        var assets = UiAssets.Shared(PackSet.Shared(Settings.DataDir));
        var window = GetViewport().GetVisibleRect().Size;
        if (window != wanted) fails.Add($"the canvas is {window}, the window {wanted}");
        float unit = UiScale.For(window), scale = unit * size;
        var back = new CanvasLayer { Layer = -5 };
        back.AddChild(new ColorRect { Color = new Color(0.32f, 0.45f, 0.36f), Size = window });
        AddChild(back);
        var layer = new CanvasLayer();
        AddChild(layer);
        UiCode.Load(Settings.DataDir);
        var controller = new MouseCursorController { Scale = size };
        var movie = new MovieDialog(assets, controller, new UiModel(GameTables.Shared(assets.Packs, assets.Language)), window) { OwnMovie = true };
        layer.AddChild(movie);
        movie.View.AutoPlay = false;
        movie.View.SetProcess(false);
        movie.View.SetProcessUnhandledInput(false);
        movie.Player.MouseMove(At.X * size, At.Y * size);
        var art = NativeWindowArt.Finish(NativeWindowArt.StartPart(assets, PointerCanvas.Movie, PointerCanvas.Ask), assets, PointerCanvas.Movie, PointerCanvas.Ask);
        if (art.Pictures.Broken is { } broken) { fails.Add(broken); return; }
        var pointer = new PointerCanvas(art, assets) { Scale = Vector2.One * scale };
        layer.AddChild(pointer);
        int worst = 0, count = 0;
        foreach (var (name, type, act, frame, hint) in Cases())
        {
            controller.ChangeType(type == 0 ? 1 : 0);
            controller.ChangeType(type);
            if (act != CursorFace.Acts.Rest) controller.MouseDown();
            if (act == CursorFace.Acts.Up) { movie.Step(12); controller.Call("fireCursorMouseEvent", ["up"]); }
            controller.SetText(hint);
            if (frame > 0) movie.Step(frame);
            movie.View.Sync();
            pointer.Position = movie.View.GetGlobalTransformWithCanvas() * (At * size);
            (movie.Visible, pointer.Visible) = (true, false);
            using var first = await Drawn(scale);
            (movie.Visible, pointer.Visible) = (false, true);
            pointer.Paint(type, act, frame, hint, still: frame);
            using var second = await Drawn(scale);
            if (Plain(first) || Plain(second)) fails.Add(name + ": nothing is drawn");
            var (apart, _, picture) = TargetBarLookDriver.Compare(first, second, true);
            if (Arg("--out") is { } dir) picture.SavePng(Path.Combine(dir, name + ".png"));
            picture.Dispose();
            worst = Math.Max(worst, apart);
            count++;
            // a hint's letters may stand a fraction of a pixel apart: its line is measured at the size it is drawn, the movie's at the stage's
            int allowed = Number("--allow", hint == "" ? 12 : 30 + 60 * hint.Length);
            if (apart > allowed * Math.Max(1, scale * scale)) fails.Add($"{name}: {apart} pixels differ");
        }
        GD.Print($"pointer look: {count} pictures at {window}, scale {scale:0.###}: at most {worst} pixels differ");
        movie.QueueFree();
        pointer.QueueFree();
        await Costs();
    }

    static bool Plain(Image image)
    {
        var bytes = image.GetData();
        int size = bytes.Length / (image.GetWidth() * image.GetHeight());
        for (int i = size; i < bytes.Length; i++) if (bytes[i] != bytes[i - size]) return false;
        return true;
    }

    async Task<Image> Drawn(float scale)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var all = GetViewport().GetTexture().GetImage();
        return all.GetRegion(new Rect2I(0, 0, Math.Min(all.GetWidth(), (int)(520 * scale)), Math.Min(all.GetHeight(), (int)(160 * scale))));
    }

    /// <summary>The layer as the game has it: how soon the pointer is there, that it stands where the mouse is in the same frame, and what it costs.</summary>
    async Task Costs()
    {
        Settings.OriginalInventory = false;
        ulong from = Time.GetTicksMsec();
        var layer = MouseCursorLayer.Ensure(this);
        while (layer.Pointer == null && Time.GetTicksMsec() - from < 10000) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (layer.Pointer == null) { fails.Add("the engine's pointer never comes"); return; }
        GD.Print($"pointer look: the pointer is there after {Time.GetTicksMsec() - from} ms");
        for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (layer.IsProcessing()) fails.Add("a pointer at rest is still stepped");
        using var motion = new InputEventMouseMotion();
        long Moves()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                motion.Position = motion.GlobalPosition = new Vector2(100 + i, 90);
                layer._Input(motion);
                if (layer.PointerAt != motion.Position) { fails.Add($"the pointer is at {layer.PointerAt}, the mouse at {motion.Position}"); break; }
            }
            return (GC.GetAllocatedBytesForCurrentThread() - before) / 200;
        }
        Moves();
        long bytes = Moves();
        if (bytes != 0) fails.Add($"a move allocates {bytes} B");
        long Draws() => (long)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        await ToSignal(GetTree().CreateTimer(0.3), Godot.Timer.SignalName.Timeout);
        long with = Draws();
        layer.Pointer.Visible = false;
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        long without = Draws();
        layer.Pointer.Visible = true;
        GD.Print($"pointer look: a move {bytes} B; at rest {with - without} draw calls");
        if (with - without > 1) fails.Add($"the pointer at rest is {with - without} draw calls");
    }
}
