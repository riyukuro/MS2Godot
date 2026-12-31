using System;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Probe (res://tests/render_data_kept.tscn, on a display: the passes need a RenderingDevice): two views, each with a field's bloom,
/// over 300 frames after 100 warm-up frames. The engine hands every render callback the same RenderData and scene data object, so C#
/// makes one wrapper of each for all of them, as long as no effect disposes it (tools/perflint). Quits 0 when it saw one of each and
/// both held each view's own size. It also prints the objects with a finalizer that died per frame: each wrapper leaves one (the weak
/// reference GodotSharp keeps to it), and they are what lengthens a collection's pause.
/// </summary>
public partial class RenderDataKeptCheck : Node3D
{
    const int Warm = 100, Frames = 300;

    sealed partial class Watched : Ms2Bloom
    {
        public Vector2I Size;
        public int Calls, Wrong;
        public static int DataMade, SceneMade;   // only the render thread writes them
        static RenderData lastData;
        static RenderSceneData lastScene;

        public override void _RenderCallback(int effectCallbackType, RenderData renderData)
        {
            var scene = renderData.GetRenderSceneData();
            if (!ReferenceEquals(renderData, lastData)) { DataMade++; lastData = renderData; }
            if (!ReferenceEquals(scene, lastScene)) { SceneMade++; lastScene = scene; }
            Calls++;
            using (var buffers = (RenderSceneBuffersRD)renderData.GetRenderSceneBuffers())
                if (buffers.GetInternalSize() != Size || Math.Abs(Math.Abs(scene.GetCamProjection().GetAspect()) - Size.X / (float)Size.Y) > 0.01f) Wrong++;   // y is flipped in it
            base._RenderCallback(effectCallbackType, renderData);
        }
    }

    readonly Watched a = new() { Size = new(320, 240) }, b = new() { Size = new(400, 200) };
    int frame, firstCalls;

    public override void _Ready()
    {
        View(a);
        View(b);
    }

    void View(Watched fx)
    {
        var vp = new SubViewport { Size = fx.Size, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, OwnWorld3D = true };
        vp.AddChild(new Camera3D { Current = true, Position = new Vector3(0, 0, 3),
            Compositor = new Compositor { CompositorEffects = new Godot.Collections.Array<CompositorEffect> { fx } } });
        vp.AddChild(new MeshInstance3D { Mesh = new BoxMesh() });
        AddChild(vp);
    }

    public override void _Process(double delta)
    {
        if (++frame == Warm)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            firstCalls = a.Calls + b.Calls;
        }
        if (frame < Warm + Frames) return;
        SetProcess(false);
        GC.Collect();
        double dead = GC.GetGCMemoryInfo(GCKind.Any).FinalizationPendingCount / (double)Frames;
        int calls = a.Calls + b.Calls - firstCalls;
        bool ok = a.Calls > Frames && b.Calls > Frames && a.Wrong + b.Wrong == 0 && Watched.DataMade == 1 && Watched.SceneMade == 1;
        GD.Print($"render data kept: {(ok ? "ok" : "FAIL")}, {a.Calls + b.Calls} callbacks: wrappers of the render data {Watched.DataMade}, of the scene data {Watched.SceneMade}, " +
            $"wrong view {a.Wrong + b.Wrong}; {calls / (double)Frames:F1} callbacks a frame, {dead:F1} finalizable objects died a frame");
        a.Release();
        b.Release();
        GetTree().Quit(ok ? 0 : 1);
    }
}
