using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/shared_effects.tscn, needs a renderer) that the items' rarity effects look the same drawn from a
/// shared leader (SharedEffects) as each with an effect of its own: every drop effect lies at five places, the glow masks in the
/// picture with the colours, both ways with the same seeds and steps, and the pictures of ten times and three cameras are held
/// against each other. Then what sharing is for and may not break: 300 places run on a handful of leaders, a place is gone when
/// it is stopped and no engine instance is left. "--shots folder" keeps the pairs. Quits with 0 when all hold, else 1.
/// </summary>
public partial class SharedEffectsCheck : Node3D
{
    string[] Effects;   // the grades' effects (ItemDropTable.GradeEffect)
    static readonly float[] Times = { 0.05f, 0.4f, 0.9f, 1.3f, 1.9f, 2.4f, 3.1f, 3.7f, 4.6f, 7.2f };
    const float Step = 1f / 60;
    /// <summary>A colour step of a pixel that is not seen: the turn to the camera is worked out on the graphics chip.</summary>
    const int Near = 3;
    /// <summary>The colour values past it a picture may have, and how far: edge pixels of the pillars, whose vertices the two ways round
    /// differently.</summary>
    const int Edge = 400, EdgeStep = 16;

    static string Arg(string name) => Array.IndexOf(TestHooks.Args(), name) is >= 0 and var i ? TestHooks.Args()[i + 1] : null;

    readonly List<string> fails = new();
    PackSet packs; ModelBuilder builder; Camera3D camera; RegionSkills own, shared;
    readonly List<int> ownHandles = new(), sharedHandles = new();
    Image first; int effect = -1, shot, wait = -30, lit, worst; float time;

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless") { GD.Print("shared effects: FAIL needs a renderer"); SetProcess(false); GetTree().Quit(2); return; }
        GlowPass.Wanted = true;
        packs = PackSet.Shared(Settings.DataDir);
        var table = new Ms2.Formats.World.ItemDropTable(packs);
        Effects = Enumerable.Range(0, 12).Select(table.GradeEffect).Where(static e => !string.IsNullOrEmpty(e)).Distinct().ToArray();
        GD.Print($"shared effects: {string.Join(", ", Effects)}");
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        // surfaces at the same depth are drawn in the order of the renderer's slots: ended effects the pool keeps would change it
        EffectPool.Paused = true;
        AddChild(camera = new Camera3D { Far = 5000, Fov = 40, Current = true, CullMask = Arg("--masks") != null ? GlowPass.Bit : 1 });
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(6000, 6000) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.3f, 0.32f, 0.28f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }, Layers = 1 | GlowPass.Bit });
        var body = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0, Position = new Vector3(0, -5, 0) };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(6000, 10, 6000) } });
        AddChild(body);
        AddChild(own = new RegionSkills(packs, builder) { Name = "Own", ProcessMode = ProcessModeEnum.Disabled });
        AddChild(shared = new RegionSkills(packs, builder) { Name = "Shared", ProcessMode = ProcessModeEnum.Disabled });
    }

    static readonly System.Numerics.Vector3[] Spots = { new(0, 0, 0), new(-260, 40, 0), new(250, -90, 0), new(-90, 230, 0), new(110, 200, 0) };
    static Xform At(System.Numerics.Vector3 p) => new(new Vec3(p.X, p.Y, p.Z), new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, 1);

    void Look(int from)
    {
        var turn = Basis.FromEuler(new Vector3(0, from * 1.3f + 0.2f, 0));
        camera.Position = turn * new Vector3(0, 300 + 260 * from, 900 - 120 * from);
        camera.LookAt(new Vector3(0, 60, 0));
    }

    void Begin()
    {
        foreach (int h in ownHandles) own.FadeOut(h, 0);
        foreach (int h in sharedHandles) shared.Shared.FadeOut(h, 0);
        ownHandles.Clear(); sharedHandles.Clear();
        var seed = typeof(RegionSkills).GetField("seed", BindingFlags.NonPublic | BindingFlags.Instance);
        shared.Shared.Seed = 11;
        foreach (var p in Spots)
        {
            seed.SetValue(own, 11);
            ownHandles.Add(own.Spawn(Effects[effect], At(p), false, 0));
            sharedHandles.Add(shared.Shared.Spawn(Effects[effect], At(p), false, 0));
        }
        if (ownHandles.Contains(0)) fails.Add($"{Effects[effect]}: no effect of its own");
        if (shared.Shared.PlaceCount != Spots.Length || shared.Shared.LeaderCount != effect + 1) fails.Add($"{Effects[effect]}: {shared.Shared.PlaceCount} places, {shared.Shared.LeaderCount} leaders");
        time = 0;
    }

    void RunTo(float until)
    {
        for (; time < until - Step / 2; time += Step)
        {
            foreach (var n in own.GetChildren()) if (n is EffectInstance { Finished: false } fx && !fx.IsQueuedForDeletion()) fx.StepBy(Step);
            shared.Shared._Process(Step);
        }
    }

    // the bounds the draws sort by, each way
    void Keys()
    {
        var fx = own.GetChildren().OfType<EffectInstance>().Where(static f => !f.IsQueuedForDeletion()).ToList();
        for (int i = 0; i < Spots.Length; i++)
        {
            var keys = new List<(GeometryInstance3D node, Vector3 c, float r, string kind, float[] bound)>();
            fx[i].KeyedDraws(keys);
            foreach (var k in keys) k.node.SortingOffset = k.node.GetIndex() * SharedEffects.TieStep;   // equal keys in the file's order, as the shared draws
            var mine = shared.Shared.KeyedAt(sharedHandles[i]);
            for (int k = 0; k < Math.Max(keys.Count, mine.Count); k++)
                if (k >= keys.Count || k >= mine.Count || (keys[k].c - mine[k].C).Length() > 0.01f || Math.Abs(keys[k].r - mine[k].R) > 0.01f)
                    GD.Print($"shared effects: key {i}.{k} at {time:0.00}: {(k < keys.Count ? $"{keys[k].kind} {keys[k].c} {keys[k].r}" : "none")} shared {(k < mine.Count ? $"{mine[k].C} {mine[k].R}" : "none")}");
        }
    }

    void Show(bool mine)
    {
        own.Visible = mine;
        foreach (int h in sharedHandles) shared.Shared.SetVisible(h, !mine);
    }

    public override void _Process(double delta)
    {
        if (++wait < 0) return;
        if (wait == 0) { shot = 0; if (++effect == Effects.Length) { Many(); return; } Look(0); Begin(); RunTo(Times[0]); Keys(); Show(true); return; }
        if (wait == 4) { first = GetViewport().GetTexture().GetImage(); Show(false); return; }
        if (wait < 8) return;
        Compare(first, GetViewport().GetTexture().GetImage());
        wait = 1;
        if (++shot == Times.Length) { wait = -1; return; }
        Look(shot % 3); RunTo(Times[shot]); Keys(); Show(true);
    }

    void Compare(Image a, Image b)
    {
        a.Convert(Image.Format.Rgb8); b.Convert(Image.Format.Rgb8);
        byte[] x = a.GetData(), y = b.GetData();
        int w = 0, off = 0, bright = 0; long sum = 0;
        for (int i = 0; i < x.Length; i++)
        {
            int d = Math.Abs(x[i] - y[i]);
            if (d > w) w = d;
            if (d > Near) off++;
            sum += d;
            if (Math.Abs(x[i] - x[0]) > 12) bright++;
        }
        lit += bright; worst = Math.Max(worst, w);
        bool bad = w > EdgeStep || off > Edge || bright < 100 && Arg("--masks") == null;
        GD.Print($"shared effects: {Effects[effect]} at {Times[shot]:0.00} s: worst step {w}, {off / 3.0:0} pixels past {Near}, {bright / 3} lit{(bad ? "  <--" : "")}");
        if (bad) fails.Add($"{Effects[effect]} at {Times[shot]:0.00} s: worst step {w} ({off / 3} pixels), {bright / 3} lit");
        if (Arg("--shots") is { } dir && (bad || shot == 2)) { a.SavePng($"{dir}/{effect}-{shot}-own.png"); b.SavePng($"{dir}/{effect}-{shot}-shared.png"); }
    }

    void Many()
    {
        foreach (int h in ownHandles) own.FadeOut(h, 0);
        foreach (int h in sharedHandles) shared.Shared.FadeOut(h, 0);
        var fx = shared.Shared;
        if (fx.PlaceCount != 0) fails.Add($"{fx.PlaceCount} places left after the stop");
        var handles = new List<int>();
        var rng = new Random(5);
        for (int i = 0; i < 300; i++)
        {
            handles.Add(fx.Spawn(Effects[i % Effects.Length], At(new(rng.Next(-900, 900), rng.Next(-900, 900), 0)), false, 0));
            if (i % 4 == 0) fx._Process(Step);
        }
        if (fx.LeaderCount > Effects.Length * SharedEffects.Most) fails.Add($"300 places run {fx.LeaderCount} leaders");
        long show = SharedEffects.ShowWrites, bound = SharedEffects.BoundWrites, move = SharedEffects.MoveWrites;
        long bytes = GC.GetAllocatedBytesForCurrentThread(), t = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = 0; i < 240; i++) fx._Process(Step);
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds / 240;
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        GD.Print($"shared effects: 300 places on {fx.LeaderCount} leaders, a step {ms * 1000:0} us, {bytes / 240} bytes, writes a step: show {(SharedEffects.ShowWrites - show) / 240.0:0.0}, bound {(SharedEffects.BoundWrites - bound) / 240.0:0.0}, move {(SharedEffects.MoveWrites - move) / 240.0:0.0}");
        if (SharedEffects.MoveWrites != move) fails.Add("places on still ground were moved");
        t = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (int h in handles) fx.FadeOut(h, 0);
        GD.Print($"shared effects: 300 places stopped in {System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds:0.00} ms");
        if (fx.PlaceCount != 0) fails.Add($"{fx.PlaceCount} places left after the stop");
        foreach (var f in fails) GD.Print("FAIL " + f);
        GD.Print($"shared effects: {(fails.Count == 0 ? "OK" : "FAILED")}, worst step {worst}");
        SetProcess(false);
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
