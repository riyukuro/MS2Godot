using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Probe (res://tests/bloom_alloc.tscn, on a display: the passes need a RenderingDevice): a field's bloom (the bright,
/// two blur and combine passes) and a view's gamma conversion, each on its own camera, and the bytes their render callbacks
/// allocate on the render thread over 200 frames after a 100-frame warm-up. Quits 0 when both stay under
/// <see cref="Cap"/> bytes a frame.
/// </summary>
public partial class BloomAllocCheck : Node3D
{
    const int Warm = 100, Frames = 200;
    const long Cap = 1024;

    sealed partial class Counted : Ms2Bloom
    {
        public long Bytes;
        public int Calls;
        public override void _RenderCallback(int effectCallbackType, RenderData renderData)
        {
            long b0 = System.GC.GetAllocatedBytesForCurrentThread();
            base._RenderCallback(effectCallbackType, renderData);
            long b = System.GC.GetAllocatedBytesForCurrentThread() - b0;
            if (effectCallbackType == (int)EffectCallbackTypeEnum.PostTransparent) { Calls++; if (Calls > Warm) Bytes += b; }
        }
    }

    Counted bloom, convert;

    public override void _Ready()
    {
        bloom = new Counted();
        convert = new Counted { ConvertOnly = true };
        View(bloom, new Color(1, 0.9f, 0.6f));
        View(convert, new Color(0.3f, 0.6f, 1));
    }

    void View(Counted fx, Color c)
    {
        var vp = new SubViewport { Size = new Vector2I(320, 240), RenderTargetUpdateMode = SubViewport.UpdateMode.Always, OwnWorld3D = true };
        vp.AddChild(new Camera3D { Current = true, Position = new Vector3(0, 0, 3),
            Compositor = new Compositor { CompositorEffects = new Godot.Collections.Array<CompositorEffect> { fx } } });
        vp.AddChild(new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = new StandardMaterial3D { AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } });
        AddChild(vp);
    }

    int frame;

    public override void _Process(double delta)
    {
        if (++frame < Warm + Frames + 20) return;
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
        GetTree().Quit(b < Cap && cv < Cap ? 0 : 1);
        SetProcess(false);
    }
}
