using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Skills;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Perf probe (res://tests/boss_fx_perf.tscn, on a display, game data) of the texture override and the additional tails on a
/// heavy boss: MS2_BOSS_NIF (a Resource/Model/Npc entry, default Black Bean's model) is built, walked round a circle every
/// frame, with vsync off and no fps cap. Two windows of 600 frames after a 300 frame warm-up each: first without the effects,
/// then with the freeze texture override on the boss and a tail of MS2_BOSS_TAILS links (default 10) following it (the links
/// on a world effect node as PcTails puts them). Each window records wall frame time (median, p95), the viewport's render CPU
/// and GPU time, main-thread bytes per frame and ObjectCount; the effects window also the tails' Update time and bytes.
/// Prints one "boss fx perf:" line per window and quits 0.
/// </summary>
public partial class BossFxPerfCheck : Node3D
{
    const string Npc = "Resource/Model/Npc", Freeze = "additional/freeze/eff_additional_freeze_keep.xml";
    const int Warm = 300, Window = 600;
    readonly List<double> frameMs = new(Window), cpuMs = new(Window), gpuMs = new(Window);
    readonly Stopwatch sw = new();
    Node3D boss, effectRoot;
    EffectPart freeze;
    ModelBuilder builder;
    RegionSkills skills;
    BuffTailSet tails;
    Links tailLinks;
    TailEffectTable table;
    TextureOverrideEffect overrideFx;
    int frame, phase, tailCount;
    long bytes0, objects0, tailTicks, tailBytes;
    float angle;
    Rid vp;
    string name;

    /// <summary>The links on a world effect node under the RegionSkills node, as <see cref="PcTails"/> does.</summary>
    sealed class Links : ITailLinks
    {
        readonly RegionSkills fx;
        readonly Dictionary<int, (Node3D Node, int Handle)> links = new();
        int next = 1;
        public Links(RegionSkills fx) => this.fx = fx;
        public int Spawn(string effect, int ownerId, bool visible, System.Numerics.Vector3 at, float turn, float scale)
        {
            var node = new Node3D { Name = "TailLink" };
            node.SetMeta(EffectAttach.PlainNodeMeta, true);
            fx.AddChild(node);
            node.GlobalTransform = new Transform3D(new Basis(Vector3.Up, turn).Scaled(new Vector3(scale, scale, scale)), new Vector3(at.X, at.Z, -at.Y));
            int h = fx.SpawnOn(effect, node, 0);
            if (h != 0 && !visible) fx.SetVisible(h, false);
            links[next] = (node, h);
            return next++;
        }
        public int CountEffects()
        {
            int n = 0;
            foreach (var l in links.Values) if (GodotObject.IsInstanceValid(l.Node)) n += CountInstances(l.Node);
            return n;
        }
        static int CountInstances(Node node)
        {
            int n = node is EffectInstance ? 1 : 0;
            for (int i = 0; i < node.GetChildCount(); i++) n += CountInstances(node.GetChild(i));
            return n;
        }
        public void Place(int link, System.Numerics.Vector3 at, float turn, float scale)
        {
            if (links.TryGetValue(link, out var l) && l.Node.IsInsideTree())
                l.Node.GlobalTransform = new Transform3D(new Basis(Vector3.Up, turn).Scaled(new Vector3(scale, scale, scale)), new Vector3(at.X, at.Z, -at.Y));
        }
        public void SetAlpha(int link, float alpha) { }
        public void SetVisible(int link, bool visible) { if (links.TryGetValue(link, out var l) && l.Handle != 0) fx.SetVisible(l.Handle, visible); }
        public void Stop(int link)
        {
            if (!links.Remove(link, out var l)) return;
            if (l.Handle != 0) fx.FadeOut(l.Handle, 0);
            l.Node.QueueFree();
        }
        public void InsertAt(string effect, System.Numerics.Vector3 at, float scale)
        {
            if (!string.IsNullOrEmpty(effect)) fx.Insert(effect, new Xform(new Vec3(at.X, at.Y, at.Z), Xform.Identity.R, scale), true, 0, 0);
        }
    }

    public override void _Ready()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        tailCount = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_BOSS_TAILS"), out var tc) && tc > 0 ? tc : 10;
        var want = (System.Environment.GetEnvironmentVariable("MS2_BOSS_NIF") ?? "23000089_b_blackbean").ToLowerInvariant();
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        builder = new ModelBuilder(spec, packs);
        skills = new RegionSkills(packs, builder);
        AddChild(skills);
        foreach (var entry in packs.List(Npc))
        {
            if (!entry.ToLowerInvariant().Contains(want) || !entry.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)) continue;
            boss = builder.Build(ModelData.Load(NifFile.Load(spec, packs.Read(Npc, entry))), "Boss");
            name = entry;
            break;
        }
        if (boss == null) { GD.PrintErr($"boss fx perf: no {want} in {Npc}"); GetTree().Quit(1); return; }
        AddChild(boss);
        var list = new EffectTable(packs).Get(Freeze);
        if (list != null) foreach (var p in list) if (p.TypeId == EffectSkipTable.TypeTextureOverride) { freeze = p; break; }
        table = TailEffectTable.Load(packs);
        var cam = new Camera3D { Far = 100000, Fov = 50 };
        AddChild(cam);
        cam.LookAtFromPosition(new Vector3(0, 900, 1600), new Vector3(0, 150, 0));
        cam.Current = true;
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0) });
        vp = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(vp, true);
    }

    void EffectsOn()
    {
        if (freeze != null)
        {
            overrideFx = TextureOverrideEffect.Make(freeze, boss, builder);
            boss.AddChild(overrideFx);
        }
        // the first tail row with an effect
        int id = 0;
        for (int i = 1; i < 100000 && id == 0; i++) if (table.Find(i) is { } d && d.EffectPath != "") id = i;
        tailLinks = new Links(skills);
        tails = new BuffTailSet(tailLinks, table.Find);
        if (id != 0) tails.Add(1, id, tailCount);
        GD.Print($"boss fx perf: override {(overrideFx != null ? overrideFx.Swapped : -1)} surfaces, tail row {id} x{tailCount}");
    }

    public override void _Process(double delta)
    {
        // the boss walks a 400-unit circle, 1 turn per 4 s of frames at 60 fps
        angle += MathF.Tau / 240f;
        boss.Position = new Vector3(MathF.Cos(angle) * 400, 0, MathF.Sin(angle) * 400);
        boss.Rotation = new Vector3(0, -angle, 0);
        if (tails != null)
        {
            long t0 = Stopwatch.GetTimestamp(), b0 = GC.GetAllocatedBytesForCurrentThread();
            var g = boss.GlobalPosition;
            tails.Update(new TailOwner(1, new System.Numerics.Vector3(g.X, -g.Z, g.Y), boss.GlobalRotation.Y, boss.Scale.X));
            if (frame > Warm) { tailTicks += Stopwatch.GetTimestamp() - t0; tailBytes += GC.GetAllocatedBytesForCurrentThread() - b0; }
        }
        if (frame == Warm)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            bytes0 = GC.GetAllocatedBytesForCurrentThread();
            objects0 = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        }
        if (frame > Warm)
        {
            frameMs.Add(sw.Elapsed.TotalMilliseconds);
            cpuMs.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp));
            gpuMs.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp));
        }
        sw.Restart();
        if (++frame <= Warm + Window) return;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - bytes0;
        long objects = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        GD.Print($"boss fx perf: {name} effects {(phase == 0 ? "off" : "on")}, {Window} frames: frame median {P(frameMs, 0.5):0.000} p95 {P(frameMs, 0.95):0.000} ms, " +
                 $"render cpu median {P(cpuMs, 0.5):0.000} gpu median {P(gpuMs, 0.5):0.000} ms, {bytes / Window} B/frame main thread, " +
                 $"ObjectCount {objects} ({objects - objects0:+0;-0} over the window)" +
                 (phase == 1 ? $", tails Update {tailTicks * 1000.0 / Stopwatch.Frequency / Window:0.0000} ms/frame {tailBytes / Window} B/frame, links {tails.Of(1)?.LinkCount}, linkFx {tailLinks?.CountEffects()}" : ""));
        frameMs.Clear(); cpuMs.Clear(); gpuMs.Clear();
        frame = 0;
        if (++phase == 1) { EffectsOn(); return; }
        SetProcess(false);
        GetTree().Quit(0);
    }

    static double P(List<double> l, double q)
    {
        var a = l.ToArray();
        Array.Sort(a);
        return a[Math.Min(a.Length - 1, (int)(q * a.Length))];
    }
}
