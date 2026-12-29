using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Formats.Model;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/scaled_to_nothing.tscn; no game data): a draw whose transform has a scale of 0 on an axis, or one so small that
/// its inverse is not finite, throws nowhere it is inverted, and what is really there is still found: the sort bound of a field's draw
/// and of a character's mesh, the occlusion's capsule, the prop under a camera ray and the cube under the mouse. Prints the time
/// of a ray against a prop. Quits with 0 when all hold, else 1.
/// </summary>
public partial class ScaledToNothingCheck : Node
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly Vector3[] Nothing = { Vector3.Zero, new(1, 0, 1), new(0, 1, 1), Vector3.One * 1e-20f };
    int failures;

    void Check(bool ok, string what)
    {
        if (!ok) failures++;
        GD.Print("scaled to nothing: " + (ok ? "OK " : "FAIL ") + what);
    }

    void Try(string what, Func<string> wrong)
    {
        string bad;
        try { bad = wrong(); }
        catch (Exception e) { bad = (e.InnerException ?? e).Message; }
        Check(bad == null, bad == null ? what : $"{what}: {bad}");
    }

    static MethodInfo Method(Type t, string name, params Type[] args) => t.GetMethod(name, All, args) ?? throw new MissingMethodException(t.Name, name);
    static Transform3D At(Vector3 scale) => new(Basis.FromScale(scale), new Vector3(3, 4, 5));

    public override void _Ready()
    {
        var mesh = new BoxMesh { Size = Vector3.One * 100 };
        var world = new Node3D();
        AddChild(world);
        Vector3 from = new(3, 4, 1000), ahead = new(0, 0, -1);

        // a field's own draw: the model bound moved by its place, as the field's build makes it
        GD.Print($"scaled to nothing: the engine {(NativeSort.On ? "has" : "does not have")} the sort key");
        float[] bound = { 1, 2, 3, 50 };
        foreach (var scale in new[] { Vector3.One * 2 }.Concat(Nothing))
            Try($"field draw, scale {scale}", () =>
            {
                var node = new MeshInstance3D { Mesh = mesh, Transform = At(scale) };
                world.AddChild(node);
                var (c, r) = AlphaSort.WorldBound(bound, new[] { At(scale) });
                var e = new AlphaSort.Entry { Node = node, Center = c, Radius = r, Bound = bound };
                AlphaSort.Give(new List<AlphaSort.Entry> { e }, world);
                node.QueueFree();
                return !NativeSort.On || e.GivenCenter.DistanceTo(new Vector3(1, 2, 3)) < 0.01f && Math.Abs(e.GivenRadius - 50) < 0.01f ? null : $"given {e.GivenCenter}, {e.GivenRadius}";
            });

        // a character's mesh with a bound under its skeleton
        var skel = new Skeleton3D();
        world.AddChild(skel);
        foreach (var scale in Nothing)
            Try($"character mesh, scale {scale}", () =>
            {
                var mi = new MeshInstance3D { Mesh = mesh, Transform = At(scale) };
                skel.AddChild(mi);
                CharacterAlphaSort.Register(mi, new ModelMesh { Name = "one", Bound = bound, Skinned = true, AlphaFlags = 237 }, skel, static b => b);
                bool Given() => CharacterAlphaSort.Listed().Any(kv => kv.Key == mi && kv.Value.Given);
                bool early = Given();
                mi.Transform = At(Vector3.One);
                CharacterAlphaSort.Rebox(mi);       // grown again: given its bound now
                bool given = Given();
                mi.QueueFree();
                return !NativeSort.On || !early && given ? null : early ? "given a bound" : "no bound when it has grown";
            });

        // the occlusion's capsule of a character
        var ao = new RtAmbientOcclusion();
        AddChild(ao);
        var body = typeof(RtAmbientOcclusion).GetNestedType("Body", All)!;
        var model = new Node3D();
        world.AddChild(model);
        model.AddChild(new MeshInstance3D { Mesh = mesh });
        float Fit(Vector3 scale)
        {
            model.Transform = At(scale);
            var b = Activator.CreateInstance(body, true);
            body.GetField("Model", All)!.SetValue(b, model);
            Method(typeof(RtAmbientOcclusion), "Fit", body, typeof(int)).Invoke(ao, new[] { b, 0 });
            return (float)body.GetField("Radius", All)!.GetValue(b)!;
        }
        Try("occlusion, whole", () => Fit(Vector3.One) > 0 ? null : "no capsule");
        foreach (var scale in Nothing) Try($"occlusion, scale {scale}", () => Fit(scale) < 0 ? null : "a capsule");

        // the prop under a ray from the camera
        var fade = new FieldFade(new(), static () => null, static () => null);
        var hits = Method(typeof(FieldFade), "HitsFaces", typeof(Mesh), typeof(Transform3D), typeof(Vector3), typeof(Vector3))
            .CreateDelegate<Func<Mesh, Transform3D, Vector3, Vector3, bool>>(fade);
        Try("prop, whole", () => hits(mesh, At(Vector3.One), from, ahead) ? null : "not met");
        foreach (var scale in Nothing) Try($"prop, scale {scale}", () => hits(mesh, At(scale), from, ahead) ? "met" : null);

        // the cube under the mouse: only its records, so without a field
        var cubes = (FieldCubes)RuntimeHelpers.GetUninitializedObject(typeof(FieldCubes));
        GC.SuppressFinalize(cubes);
        foreach (var name in new[] { "pickMeshes", "pickRecords" })
        {
            var f = typeof(FieldCubes).GetField(name, All)!;
            f.SetValue(cubes, Activator.CreateInstance(f.FieldType));
        }
        var records = (ICollection)typeof(FieldCubes).GetField("pickRecords", All)!.GetValue(cubes)!;
        var record = Method(typeof(FieldCubes), "Record", typeof(Mesh), typeof(Transform3D), typeof(Transform3D), typeof(Vector3), typeof(Vector3))
            .CreateDelegate<Action<Mesh, Transform3D, Transform3D, Vector3, Vector3>>(cubes);
        int Records(Vector3 scale) { int was = records.Count; record(mesh, At(scale), Transform3D.Identity, from, ahead); return records.Count - was; }
        Try("cube, whole", () => Records(Vector3.One) == 1 ? null : "no record");
        foreach (var scale in Nothing) Try($"cube, scale {scale}", () => Records(scale) == 0 ? null : "a record");

        // what the camera's ray costs for a prop it comes near
        hits(mesh, At(Vector3.One), from, ahead);
        var at = At(Vector3.One);
        double best = double.MaxValue;
        for (int round = 0; round < 40; round++)
        {
            long t = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < 20000; i++) hits(mesh, at, from, -ahead);
            best = Math.Min(best, System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalNanoseconds / 20000);
        }
        GD.Print($"scaled to nothing: a ray past a prop of 12 triangles takes {best:0.0} ns");

        fade.Free();
        GD.Print($"scaled to nothing: {(failures == 0 ? "all hold" : failures + " FAILED")}");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
