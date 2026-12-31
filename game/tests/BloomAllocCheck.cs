using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Probe (res://tests/bloom_alloc.tscn, on a display: the passes need a RenderingDevice): a field's bloom (the bright,
/// two blur and combine passes) and a view's gamma conversion, each on its own camera, and the bytes their render callbacks
/// allocate on the render thread over 200 frames after a 100-frame warm-up. Quits 0 when both stay under
/// <see cref="Cap"/> bytes a frame, the field's bloom keeps one wrapper of its view's buffers (as <see cref="Field"/> sets it)
/// and lets go of it when another view draws with it and when it is released, and the conversion keeps none. A view whose size,
/// antialiasing and 3D scale change in play goes on drawing, with no more than one new wrapper a change.
/// </summary>
public partial class BloomAllocCheck : Node3D
{
    const int Warm = 100, Frames = 200;
    const long Cap = 1024;

    sealed partial class Counted : Ms2Bloom
    {
        public long Bytes;
        public int Calls, Made, Left;   // wrappers of the buffers seen; those of a view before that were not let go
        public RenderSceneBuffers Last;
        public volatile bool Done;
        public override void _RenderCallback(int effectCallbackType, RenderData renderData)
        {
            if (Done) { base._RenderCallback(effectCallbackType, renderData); return; }   // nobody would let go of a wrapper asked for now
            long b0 = System.GC.GetAllocatedBytesForCurrentThread();
            var buffers = renderData.GetRenderSceneBuffers();   // the wrapper the callback gets too: the engine keeps one per object
            base._RenderCallback(effectCallbackType, renderData);
            long b = System.GC.GetAllocatedBytesForCurrentThread() - b0;
            if (effectCallbackType == (int)EffectCallbackTypeEnum.PostTransparent) { Calls++; if (Calls > Warm) Bytes += b; }
            if (ReferenceEquals(buffers, Last)) return;
            Made++;
            if (IsInstanceValid(Last)) Left++;
            Last = buffers;
        }
    }

    Counted bloom, convert, moved, changed;
    SubViewport changing;
    int changes;

    public override void _Ready()
    {
        bloom = new Counted { OneView = true };
        moved = new Counted { OneView = true };
        convert = new Counted { ConvertOnly = true };
        changed = new Counted { OneView = true };
        View(bloom, new Color(1, 0.9f, 0.6f));
        View(convert, new Color(0.3f, 0.6f, 1));
        View(moved, new Color(1, 0, 0));
        View(moved, new Color(0, 1, 0));   // two views take turns: each wrapper goes when the other view's comes
        changing = View(changed, new Color(0, 0, 1));
    }

    SubViewport View(Counted fx, Color c)
    {
        var vp = new SubViewport { Size = new Vector2I(320, 240), RenderTargetUpdateMode = SubViewport.UpdateMode.Always, OwnWorld3D = true };
        vp.AddChild(new Camera3D { Current = true, Position = new Vector3(0, 0, 3),
            Compositor = new Compositor { CompositorEffects = new Godot.Collections.Array<CompositorEffect> { fx } } });
        vp.AddChild(new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = new StandardMaterial3D { AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } });
        AddChild(vp);
        return vp;
    }

    /// <summary>What the options and the window change in a field's view while it draws.</summary>
    void Change()
    {
        switch (changes++)
        {
            case 0: changing.Size = new Vector2I(480, 270); break;
            case 1: changing.Msaa3D = Viewport.Msaa.Msaa4X; break;
            case 2: changing.Scaling3DScale = 0.5f; break;
            case 3: changing.Msaa3D = Viewport.Msaa.Disabled; break;
            case 4: changing.Size = new Vector2I(320, 240); break;
            case 5: changing.Scaling3DScale = 1; break;
        }
    }

    int frame;

    public override void _Process(double delta)
    {
        if (++frame % 40 == 0 && changes < 6) Change();
        if (frame < Warm + Frames + 20) return;
        if (bloom.Calls < Warm + Frames || convert.Calls < Warm + Frames)
        {
            if (frame < 4 * (Warm + Frames)) return;
            GD.Print($"bloom alloc: too few callbacks (bloom {bloom.Calls}, convert {convert.Calls}); ready {bloom.Ready} failed {bloom.Failed}");
            GetTree().Quit(1);
            SetProcess(false);
            return;
        }
        double b = bloom.Bytes / (double)(bloom.Calls - Warm), cv = convert.Bytes / (double)(convert.Calls - Warm);
        GD.Print($"bloom alloc: bloom {b:F0} B/frame over {bloom.Calls - Warm} frames, convert {cv:F0} B/frame over {convert.Calls - Warm}");
        GD.Print($"bloom alloc: wrappers of the buffers: bloom {bloom.Made} in {bloom.Calls} calls, convert {convert.Made} in {convert.Calls}, " +
            $"two views {moved.Made} in {moved.Calls}, a view changed {changes} times {changed.Made} in {changed.Calls}; " +
            $"not let go {bloom.Left}, {convert.Left}, {moved.Left}, {changed.Left}");
        bool ok = b < Cap && cv < Cap && bloom.Made == 1 && convert.Made == convert.Calls && moved.Made > 2 && bloom.Left + convert.Left + moved.Left + changed.Left == 0
            && changes == 6 && changed.Made <= 1 + changes && changed.Calls >= Warm + Frames && !changed.Failed;
        SetProcess(false);
        bloom.Done = convert.Done = moved.Done = changed.Done = true;
        bloom.Release();
        moved.Release();
        changed.Release();
        RenderingServer.ForceSync();   // the release runs on the render thread
        bool freed = !IsInstanceValid(bloom.Last) && !IsInstanceValid(moved.Last) && !IsInstanceValid(changed.Last);
        GD.Print($"bloom alloc: {(ok && freed ? "ok" : "FAIL")}, let go at the release: {freed}");
        GetTree().Quit(ok && freed ? 0 : 1);
    }
}
