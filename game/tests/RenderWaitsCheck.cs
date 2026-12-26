using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/render_waits.tscn, needs a real renderer with its own render thread) of what the game asks the renderer
/// while it loads: the render thread is held by a queued call, and each question must be answered while it is held, with the
/// answer the renderer gives:
/// 1) a shader's uniform list, asked on the main thread and on a worker (and the new list after its code was set again);
/// 2) a new SubViewport and its texture, which then shows the viewport's picture, also after a change of size;
/// 3) the box of a MultiMesh written through <see cref="InstanceRows"/>, and the centres of a real field's composites
///    (<see cref="AlphaSort"/>), equal to the renderer's.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when every check holds, else 1.
/// </summary>
public partial class RenderWaitsCheck : Node
{
    const string Code = "shader_type spatial;\nuniform float first = 1.0;\nuniform sampler2D second;\nuniform vec4 third;\nvoid fragment() { ALBEDO = vec3(first) + third.rgb + texture(second, UV).rgb; }\n";
    const string Code2 = "shader_type spatial;\nuniform float other = 1.0;\nvoid fragment() { ALBEDO = vec3(other); }\n";
    static readonly int HoldMs = 2000;
    int fails;

    void Expect(bool ok, string what)
    {
        if (!ok) fails++;
        GD.Print($"render waits: {(ok ? "OK" : "FAIL")} {what}");
    }

    async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Runs <paramref name="ask"/> while the render thread stands still in a queued call; false when it was over before
    /// the answer came. The call ends by itself after a while, so that a question that waits for it does come back.</summary>
    static bool Held(Action ask)
    {
        using var inside = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        using var gone = new ManualResetEventSlim();
        bool byItself = false;
        RenderingServer.CallOnRenderThread(Callable.From(() => { inside.Set(); byItself = !go.Wait(HoldMs); gone.Set(); }));
        inside.Wait();
        ask();
        go.Set();
        gone.Wait();
        return !byItself;
    }

    static string Names(Shader s)
    {
        using var list = s.GetShaderUniformList();
        return string.Join(",", list.Select(i => i.AsGodotDictionary()["name"].AsString()));
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception ex) { fails++; GD.PrintErr("render waits: " + ex); }
        GD.Print(fails == 0 ? "render waits: PASS" : $"render waits: FAIL ({fails})");
        GetTree().Quit(fails == 0 ? 0 : 1);
    }

    async Task Run()
    {
        int own = System.Environment.CurrentManagedThreadId, render = own;
        using (var said = new ManualResetEventSlim())
        {
            RenderingServer.CallOnRenderThread(Callable.From(() => { render = System.Environment.CurrentManagedThreadId; said.Set(); }));
            said.Wait(5000);
        }
        Expect(render != own, "the renderer has a thread of its own");
        if (render == own) return;
        await Frames(3);
        Uniforms();
        await Pictures();
        Boxes();
        Field();
    }

    void Uniforms()
    {
        const string want = "first,second,third";
        string got = null;
        var s = new Shader { Code = Code };
        Expect(Held(() => got = Names(s)) && got == want, $"uniform list of a new shader without a wait: {got}");
        var s2 = new Shader { Code = Code + "// 2\n" };
        Expect(Held(() => { var t = new System.Threading.Thread(() => got = Names(s2)); t.Start(); t.Join(); }) && got == want, $"the same on a worker: {got}");
        s.Code = Code2;
        got = Names(s);
        Expect(got == "other", $"the list after the code was set again: {got}");
        Expect(Names(new Shader()) == "", "a shader with no code has no list");
        // what the names of the characters' shader cost where they are first asked (MaterialCopy keeps them): a time, no check
        for (int i = 0; i < 3; i++)
        {
            var c = new Shader { Code = GD.Load<Shader>("res://shaders/character_lit.gdshader").Code + $"// {i}\n" };
            c.GetRid();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int n = MaterialCopy.UniformNames(c).Length;
            GD.Print($"render waits: the characters' {n} uniform names in {clock.Elapsed.TotalMilliseconds:0.00} ms");
        }
    }

    async Task Pictures()
    {
        SubViewport view = null;
        ViewportTexture tex = null;
        Rid rid = default;
        Expect(Held(() =>
        {
            view = new SubViewport { Size = new Vector2I(32, 16), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            tex = view.GetTexture();
            rid = tex.GetRid();
        }) && rid.IsValid, "a new viewport and its texture without a wait");
        view.AddChild(new ColorRect { Color = new Color(1, 0, 0), Size = new Vector2(400, 400) });
        AddChild(view);
        // the texture drawn by another viewport, as a pass's is
        var outer = new SubViewport { Size = new Vector2I(64, 64), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        outer.AddChild(new TextureRect { Texture = tex, Size = new Vector2(64, 64), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize });
        AddChild(outer);
        await Frames(4);
        foreach (var size in new[] { new Vector2I(32, 16), new Vector2I(80, 50) })
        {
            view.Size = size;
            await Frames(4);
            using var img = tex.GetImage();
            using var shown = outer.GetTexture().GetImage();
            Expect(img.GetSize() == size && img.GetPixel(5, 5).IsEqualApprox(new Color(1, 0, 0)), $"its picture at {size}: {img.GetSize()} {img.GetPixel(5, 5)}");
            Expect(shown.GetPixel(30, 30).IsEqualApprox(new Color(1, 0, 0)), $"and drawn by another viewport: {shown.GetPixel(30, 30)}");
            Expect(RenderingServer.ViewportGetTexture(view.GetViewportRid()).IsValid, "the renderer knows its texture");
        }
        outer.QueueFree();
        view.QueueFree();
        await Frames(3);
        ulong before = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed);
        for (int i = 0; i < 100; i++) new SubViewport { Size = new Vector2I(256, 256) }.Free();
        await Frames(3);
        ulong after = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed);
        Expect(after <= before, $"100 viewports made and freed leave no texture: {before} -> {after} B");
    }

    void Boxes()
    {
        var rnd = new Random(1);
        var mesh = new ArrayMesh();
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new[] { new Vector3(-3, 1, 2), new Vector3(5, 7, -1), new Vector3(0, -2, 9) };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        float R() => (float)rnd.NextDouble() * 200 - 100;
        foreach (var (n, shown) in new[] { (0, -1), (1, -1), (37, 0), (37, 5), (37, -1) })
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = n };
            mm.VisibleInstanceCount = shown;
            for (int i = 0; i < n; i++)
                InstanceRows.SetTransform(mm, i, new Transform3D(Basis.FromEuler(new Vector3(R(), R(), R())).Scaled(new Vector3(1.5f, 0.3f, 2)), new Vector3(R(), R(), R())));
            Aabb box = default;
            bool free = Held(() => box = InstanceRows.Box(mm));
            Expect(free && box.IsEqualApprox(mm.GetAabb()), $"box of {n} instances ({shown} shown) without a wait: {box}");
            if (n == 37 && shown < 0) Expect(!Held(() => mm.GetAabb()), "the renderer asked for the box itself does wait (the check sees a wait)");
        }
    }

    void Field()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var map = FieldMap.Load(packs, new FlatLibrary(packs), "02000001_tw_tria");
        var fb = new FieldBuilder(packs, AssetIndex.For(packs), builder);
        foreach (var _ in fb.BuildSteps(map)) { }
        AddChild(fb.World);
        var composites = fb.AlphaEntries.Where(e => e.Composite).ToList();
        var centres = new Vector3[composites.Count];
        bool free = Held(() => { for (int i = 0; i < centres.Length; i++) centres[i] = AlphaSort.BoxCenter(composites[i].Node); });
        float worst = 0;
        for (int i = 0; i < centres.Length; i++) worst = Math.Max(worst, centres[i].DistanceTo(Engine(composites[i].Node).GetCenter()));
        Expect(free && centres.Length > 0, $"centres of {centres.Length} composites of a town without a wait");
        Expect(worst < 0.01f, $"equal to the renderer's (worst {worst} units)");
        var sm = composites.Select(e => e.Node).OfType<MultiMeshInstance3D>().Count();
        GD.Print($"render waits: {sm} of them are MultiMeshes");
        fb.World.QueueFree();
    }

    static Aabb Engine(GeometryInstance3D node) => node.CustomAabb.Size != Vector3.Zero ? node.CustomAabb : node.GetAabb();
}
