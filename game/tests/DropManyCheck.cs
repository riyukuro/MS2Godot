using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/drop_many.tscn) of a hundred items of every grade that fall and vanish together: with a renderer no
/// pipeline is compiled from the first one's draw to the last one's fade; the materials are one per model part and icon, not one per
/// item; a frame frees a few of them, not all. "--msaa 2" changes the multisampling while it runs; "--display 0" draws into the float
/// buffer, which holds only with an engine whose pipelines made ahead are for its 8 bit target too. Prints the times and bytes of each step. Quits with 0 when all hold, else 1.
/// </summary>
public partial class DropManyCheck : Node3D
{
    const int Many = 100, Icons = 8;
    static bool Renders => DisplayServer.GetName() != "headless";
    static readonly RenderingServer.RenderingInfo[] Compilations =
    {
        RenderingServer.RenderingInfo.PipelineCompilationsMesh, RenderingServer.RenderingInfo.PipelineCompilationsSurface,
        RenderingServer.RenderingInfo.PipelineCompilationsDraw, RenderingServer.RenderingInfo.PipelineCompilationsSpecialization,
    };

    DropLayer layer;
    readonly List<string> fails = new();
    int frame, nodesBefore, mostFreed, nodesLast;
    ulong[] before, seen;
    long last;
    double worst;
    string step = "load";

    static ulong[] Compiled() => Compilations.Select(RenderingServer.GetRenderingInfo).ToArray();

    static int Arg(string name, int otherwise) => Array.IndexOf(TestHooks.Args(), name) is >= 0 and var i ? TestHooks.Args()[i + 1].ToInt() : otherwise;

    void Want(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        GlowPass.Wanted = Arg("--glow", 1) == 1;
        FieldShadows.Begin(packs, 0);
        FieldShadows.ApplyLevel(packs, Arg("--shadows", 2));
        // as a field: the scene in display colours, which its see-through surfaces' pipelines are made for
        RendererSettings.SetDisplayColours(GetViewport(), Arg("--display", 1) == 1);
        AddChild(new Camera3D { Position = new Vector3(0, 900, 900), Far = 10000, Current = true, Compositor = new Compositor { CompositorEffects = new Godot.Collections.Array<CompositorEffect> { new Ms2Bloom() } } });
        GetViewport().GetCamera3D().LookAt(Vector3.Zero);
        // as a field: the glow twins draw in the glow pass alone
        if (GlowPass.Wanted) GlowPass.Attach(this, GetViewport().GetCamera3D());
        // the lights and shadow passes a field has: what a pipeline is made for
        AddChild(new DirectionalLight3D { ShadowEnabled = Arg("--light", 1) == 1, RotationDegrees = new Vector3(-60, 30, 0) });
        var body = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0, Position = new Vector3(0, -5, 0) };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 10, 4000) } });
        AddChild(body);
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(4000, 4000) } });
    }

    void MakeLayer()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var field = new FieldStub(packs);
        AddChild(field);
        var icons = packs.List("Resource/Image").Where(static n => n.StartsWith("item/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).Order().Take(Icons).ToArray();
        long t = Stopwatch.GetTimestamp();
        layer = new DropLayer(field, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs), 1, _ => true, _ => false, d => icons.Length == 0 ? null : icons[d.ObjectId % icons.Length]);
        GD.Print($"drop many: the layer {Stopwatch.GetElapsedTime(t).TotalMilliseconds:0.0} ms, {icons.Length} icons");
    }

    static FieldAddItem Item(int i) => new()
    {
        ObjectId = 1000 + i, ItemId = 20000001, Amount = 1, Rarity = (short)Arg("--rarity", 1 + i % 6), OwnerType = 2,
        Position = new System.Numerics.Vector3(i % 10 * 60 - 300, i / 10 * 60 - 300, 0),
    };

    void Measure(string what, Action act)
    {
        long bytes = System.GC.GetAllocatedBytesForCurrentThread(), t = Stopwatch.GetTimestamp();
        act();
        GD.Print($"drop many: {what} {Stopwatch.GetElapsedTime(t).TotalMilliseconds:0.0} ms, {(System.GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB");
    }

    void Step(string next)
    {
        GD.Print($"drop many: {step}: the longest frame {worst:0.0} ms");
        step = next;
        worst = 0;
    }

    public override void _Process(double delta)
    {
        frame++;
        long now = Stopwatch.GetTimestamp();
        if (last != 0) worst = Math.Max(worst, Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
        last = now;
        if (frame == 10 && Arg("--msaa", 0) is > 0 and var samples) RendererSettings.ApplyMultisample(GetViewport(), (samples - 1) << 16);   // the option's mode number
        if (frame == 30) GD.Print($"drop many: multisampling {GetViewport().Msaa3D}");
        if (frame == 30) MakeLayer();   // the renderer has drawn: it knows which passes a pipeline is for
        if (layer == null) return;
        int nodes = layer.GetChildCount();
        if (step == "free") mostFreed = Math.Max(mostFreed, nodesLast - nodes);
        nodesLast = nodes;
        if (before != null && Compiled() is var by && !by.SequenceEqual(seen))
        {
            GD.Print($"drop many: frame {frame}: pipelines {string.Join(' ', by.Zip(seen, static (a, b) => a - b))} (mesh, surface, draw, special)");
            seen = by;
        }
        if (Arg("--one", 0) == 1) { OneByOne(); return; }
        switch (frame)
        {
            case 60:
                Step("fall");
                seen = before = Compiled();
                nodesBefore = nodes;
                Measure($"{Many} items made", () => { for (int i = 0; i < Many; i++) layer.Add(Item(i)); });
                Want(layer.Count == Many, $"{layer.Count} drops, {layer.Skipped} skipped, {layer.NoModel} without a model");
                break;
            case 239:
                Unready("fall");
                break;
            case 240:
                Step("fade");
                Measure($"{Many} items told to go", () => { for (int i = 0; i < Many; i++) layer.OnRemovePacket(1000 + i); });
                Measure("the fade's first step", () => layer._Process(0.01));
                Measure("its second step", () => layer._Process(0.01));
                Want(layer.Count == 0, $"{layer.Count} drops left after all were removed");
                break;
            case 249:
                Unready("fade");
                break;
            case 250:
                Step("free");
                // to the fade's end at once, however long the frames take
                layer._Process(1);
                Want(layer.GetChildren().OfType<Node3D>().All(static n => !n.Visible || !n.Name.ToString().StartsWith("Drop10")), "a faded item is still shown");
                break;
            case 330:
                Step("end");
                End();
                break;
        }
    }

    // --one 1: every form of the lying and of the fading items shown alone for some frames, to name the one that compiles at its draw
    readonly List<(string Name, List<GeometryInstance3D> Meshes)> forms = new();
    void OneByOne()
    {
        if (frame is 60 or 400)
        {
            if (frame == 60) for (int i = 0; i < 6; i++) layer.Add(Item(i));
            else { for (int i = 0; i < 6; i++) layer.OnRemovePacket(1000 + i); layer._Process(0.01); }
            layer.SetProcess(false);
            seen = before = Compiled();
            forms.Clear();
            void Walk(Node n)
            {
                if (n is GeometryInstance3D g && g.Visible)
                {
                    var mesh = n switch { MeshInstance3D m => m.Mesh, MultiMeshInstance3D m => m.Multimesh?.Mesh, _ => null };
                    var s = ((g.MaterialOverride ?? (mesh is { } a && a.GetSurfaceCount() > 0 ? (n as MeshInstance3D)?.GetSurfaceOverrideMaterial(0) ?? a.SurfaceGetMaterial(0) : null)) as ShaderMaterial)?.Shader;
                    string name = $"{n.GetClass()} layers {g.Layers:x} {(s == null ? "no shader" : ModelBuilder.NameOfForm(s) + s.ResourcePath)} {(mesh == null ? "" : FormatOf(mesh, 0).ToString("x"))} shadow {g.CastShadow} seethrough {g.Transparency}".ReplaceLineEndings(" ");
                    if (!forms.Exists(f => f.Name == name)) forms.Add((name, new()));
                    forms.Find(f => f.Name == name).Meshes.Add(g);
                    g.Visible = false;
                }
                foreach (var c in n.GetChildren()) Walk(c);
            }
            Walk(layer);
        }
        int at = frame - (frame >= 400 ? 410 : 70);
        if (at < 0 || at % 6 != 0) return;
        if (at / 6 is var i1 && i1 > 0 && i1 <= forms.Count) GD.Print($"drop one: ^ {forms[i1 - 1].Name} x{forms[i1 - 1].Meshes.Count}");
        if (at / 6 < forms.Count) foreach (var g in forms[at / 6].Meshes) g.Visible = true;
        else if (frame > 400) { Want(false, "named only"); End(); }
        else if (frame < 380) frame = 399;
    }

    // a surface's format as the lists name it: the wrapper hands the engine's 64 bits back as 32, and the draws' shared buffers are a bit
    // of their own that no vertex layout depends on
    static ulong FormatOf(Mesh mesh, int i) => mesh is ArrayMesh a
        ? (ulong)(uint)a.SurfaceGetFormat(i) & 0x7fffffff | (ulong)RenderingServer.ArrayFormat.FlagFormatCurrentVersion : EffectInstance.QuadFormat;

    // the shaders the shown meshes draw with, in their vertex format, that no worker made ready
    void Unready(string when)
    {
        var missing = new SortedDictionary<string, int>();
        void Walk(Node n)
        {
            var mesh = n switch { MeshInstance3D m => m.Mesh, MultiMeshInstance3D m => m.Multimesh?.Mesh, _ => null };
            if (n is GeometryInstance3D { Visible: true } mi && mesh != null)
                for (int i = 0; i < mesh.GetSurfaceCount(); i++)
                    if ((mi.MaterialOverride ?? (mi as MeshInstance3D)?.GetSurfaceOverrideMaterial(i) ?? mesh.SurfaceGetMaterial(i)) is ShaderMaterial { Shader: { } s }
                        && !ShaderStore.Drawable(s, FormatOf(mesh, i)))
                    {
                        string name = $"{ModelBuilder.NameOfForm(s).ToString().ReplaceLineEndings(" ")} {s.ResourcePath} format {FormatOf(mesh, i):x}{(mi.GlobalBasis.Determinant() < 0 ? " mirrored" : "")} (translated: {ShaderStore.IsReady(s)})";
                        missing[name] = missing.GetValueOrDefault(name) + 1;
                    }
            for (int i = 0; i < n.GetChildCount(); i++) Walk(n.GetChild(i));
        }
        Walk(layer);
        foreach (var (name, count) in missing) GD.Print($"drop many: {when}: not ready: {name} x{count}");
        Want(missing.Count == 0, $"{missing.Count} forms drawn that no worker made ready ({when})");
    }

    void End()
    {
        var made = Compiled().Zip(before, static (a, b) => a - b).ToArray();
        GD.Print($"drop many: pipelines compiled in play: mesh {made[0]}, surface {made[1]}, draw {made[2]}, special {made[3]}; at most {mostFreed} items freed in a frame; {layer.MaterialsMade} materials");
        // the specialised ones are made beside the draw, which takes the general one meanwhile
        if (Renders) Want(made.Take(3).All(static n => n == 0), "a pipeline was compiled while the items fell or faded");
        Want(layer.GetChildCount() <= nodesBefore + 1, $"{layer.GetChildCount() - nodesBefore} items never freed");
        Want(mostFreed <= Many / 5, $"{mostFreed} items freed in one frame");
        Want(layer.MaterialsMade <= Many * 2, $"{layer.MaterialsMade} materials for {Many} items");
        foreach (var f in fails) GD.PrintErr("drop many: " + f);
        GD.Print(fails.Count == 0 ? "drop many: OK" : "drop many: FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
