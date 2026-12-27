using System;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/sort_order.tscn, on a display, no game data; any renderer): which of two blended draws the engine puts on
/// top when they have sort bounds (<see cref="NativeSort"/>), read from the picture. Two quads fill the view, one red, one blue, and
/// neither writes depth, so the colour in the middle is the one drawn last: the smaller key, WorldBound.Center . dir -
/// WorldBound.Radius. Two cameras look at them in the same frame, from the front and from behind, so each needs keys of its own.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class SortOrderCheck : Node
{
    int failures;
    SubViewport front, back;
    Node3D world;
    StandardMaterial3D red, blue;

    void Check(bool ok, string what)
    {
        if (!ok) failures++;
        GD.Print("sort order: " + (ok ? "OK " : "FAIL ") + what);
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print(failures == 0 ? "sort order: PASS" : $"sort order: FAIL ({failures})");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    async Task Run()
    {
        if (!NativeSort.On) { Check(false, "this engine has the client's sort key: " + NativeSort.Fault); return; }
        front = new SubViewport { Size = new Vector2I(16, 16), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(front);
        front.AddChild(world = new Node3D());
        back = new SubViewport { Size = new Vector2I(16, 16), World3D = front.FindWorld3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(back);
        red = Colour(new Color(1, 0, 0));
        blue = Colour(new Color(0, 0, 1));

        Look(orthogonal: false);
        // red at 100 from the front and 140 from behind, blue at 120 from both
        var r = Quad(red, 20);
        var b = Quad(blue, 0);
        await Is("no bound: the nearer", 'r', 'b');
        NativeSort.Sphere(r.GetInstance(), Vector3.Zero, 0f);
        NativeSort.Sphere(b.GetInstance(), Vector3.Zero, 0f);
        await Is("bounds of no size: the nearer", 'r', 'b');
        NativeSort.Sphere(b.GetInstance(), Vector3.Zero, 30f);
        await Is("a large bound comes nearer on both sides", 'b', 'b');
        NativeSort.Sphere(b.GetInstance(), new Vector3(0, 0, 30), 0f);
        await Is("a bound beside its draw", 'b', 'r');
        b.Scale = Vector3.One * 2f;
        NativeSort.Sphere(b.GetInstance(), Vector3.Zero, 15f);
        await Is("a scaled bound", 'b', 'b');
        b.Scale = Vector3.One * -2f;
        await Is("a scale below 0 turns the size over, as NiBound::Update", 'r', 'r');
        b.Scale = Vector3.One;
        NativeSort.Sphere(b.GetInstance(), Vector3.Zero, 30f);
        RenderingServer.InstanceSetPivotData(b.GetInstance(), -60f, true);
        await Is("the sorting offset on top of the bound", 'r', 'r');
        RenderingServer.InstanceSetPivotData(b.GetInstance(), 0f, true);
        red.RenderPriority = 1;
        await Is("the render priority before the bound", 'r', 'r');
        red.RenderPriority = 0;
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            NativeSort.Sphere(b.GetInstance(), new Vector3(bad, 0, 0), 30f);
            await Is($"a bound at {bad}: by the distance", 'r', 'b');
            NativeSort.Sphere(b.GetInstance(), Vector3.Zero, bad);
            await Is($"a bound of size {bad}: by the distance", 'r', 'b');
        }
        NativeSort.Sphere(b.GetInstance(), Vector3.Zero, 30f);
        NativeSort.Clear(b.GetInstance());
        await Is("the bound taken back", 'r', 'b');
        b.QueueFree();

        // copies in one draw: the bound is the draw's, wherever its copies are
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = r.Mesh, InstanceCount = 2 };
        mm.SetInstanceTransform(0, new Transform3D(Basis.Identity, new Vector3(0, 0, -10)));
        mm.SetInstanceTransform(1, new Transform3D(Basis.Identity, new Vector3(0, 0, 10)));
        var copies = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = blue };
        world.AddChild(copies);
        NativeSort.Sphere(copies.GetInstance(), Vector3.Zero, 30f);
        await Is("copies in one draw", 'b', 'b');
        copies.QueueFree();

        // a camera without perspective counts from its near plane: a draw with a bound and one without still compare
        Look(orthogonal: true);
        b = Quad(blue, 0);
        NativeSort.Sphere(b.GetInstance(), Vector3.Zero, 30f);
        await Is("no perspective, both with a bound", 'b', 'b');
        NativeSort.Clear(b.GetInstance());
        await Is("no perspective, one with a bound: the nearer", 'r', 'b');
        NativeSort.Sphere(b.GetInstance(), Vector3.Zero, 0f);
        NativeSort.Clear(r.GetInstance());
        await Is("no perspective, the other with a bound: the nearer", 'r', 'b');
        b.QueueFree();

        Look(orthogonal: false);
        NativeSort.Sphere(r.GetInstance(), Vector3.Zero, 0f);
        await Threads(r.Mesh);
    }

    // bounds given by four threads while the renderer draws, and to draws that are gone by then
    async Task Threads(Mesh mesh)
    {
        for (int round = 0; round < 20; round++)
        {
            var quads = new MeshInstance3D[200];
            var ids = new Rid[quads.Length];
            for (int i = 0; i < quads.Length; i++) { quads[i] = Quad(blue, -i * 0.1f); ids[i] = quads[i].GetInstance(); }
            var give = new Task[4];
            for (int t = 0; t < give.Length; t++)
            {
                int from = t;
                give[t] = Task.Run(() => { for (int n = 0; n < 20; n++) for (int i = from; i < ids.Length; i += 4) NativeSort.Sphere(ids[i], Vector3.Zero, n == 19 ? i == 150 ? 300f : 0f : n); });
            }
            await Frame();
            foreach (var g in give) await g;
            if (round == 19) await Is("bounds from four threads, 200 draws", 'b', 'b');
            foreach (var q in quads) q.Free();
            foreach (var id in ids) NativeSort.Clear(id);      // gone: nothing happens
        }
        await Is("after they are gone", 'r', 'r');
    }

    static StandardMaterial3D Colour(Color c) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = c,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    MeshInstance3D Quad(Material m, float z)
    {
        var q = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One * 1000f }, MaterialOverride = m, Position = new Vector3(0, 0, z) };
        world.AddChild(q);
        return q;
    }

    void Look(bool orthogonal)
    {
        foreach (var (view, z, turn) in new[] { (front, 120f, 0f), (back, -120f, Mathf.Pi) })
        {
            if (view.GetCamera3D() is { } old) old.Free();
            var c = new Camera3D { Position = new Vector3(0, 0, z), Rotation = new Vector3(0, turn, 0), Near = 60f, Far = 1000f };
            if (orthogonal) { c.Projection = Camera3D.ProjectionType.Orthogonal; c.Size = 50f; }
            view.AddChild(c);
            c.MakeCurrent();
        }
    }

    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    async Task Is(string what, char fromFront, char fromBack)
    {
        for (int i = 0; i < 3; i++) await Frame();
        char f = Seen(front), k = Seen(back);
        Check(f == fromFront && k == fromBack, $"{what}: {f} from the front, {k} from behind (should be {fromFront}, {fromBack})");
    }

    static char Seen(SubViewport v)
    {
        var c = v.GetTexture().GetImage().GetPixel(8, 8);
        return c.R > 0.5f && c.B < 0.5f ? 'r' : c.B > 0.5f && c.R < 0.5f ? 'b' : '?';
    }
}
