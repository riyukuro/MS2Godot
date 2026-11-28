using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Audio;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Movement;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Perf probe (res://tests/move_effects_perf.tscn, run with --fixed-fps 60) of the move effects with several characters:
/// MS2_MOVE_FX_PCS characters (default 8), half running round a square on a grass floor, half swimming round one on water,
/// each with its own step handler wired as the field wires the own pc's (body keys to FootstepSounds, the files to one
/// shared GroundEffects, so the built effect scenes are shared), and the kept swim effects counted. MS2_MOVE_FX_OFF=1 runs
/// the same walk with no step handler and no swim effect hooks, the cost without the effects. After a 120 frame warm-up it
/// records 600 frames: main-thread bytes per frame, collections, median and worst frame time, steps and effect instances.
/// Prints one "move effects perf:" line and quits 0.
/// </summary>
public partial class MoveEffectsPerfCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<Player> pcs = new();
    readonly List<FootstepSounds> steps = new();
    readonly List<double> frameMs = new();
    GroundEffects fx;
    MethodInfo step;
    readonly object[] stepArgs = { (double)Dt };   // one boxed argument for every reflected step
    bool off;
    int frame, swimStarts, swimStops, nextTube, peakFx;
    long bytes0, gen0, stepBytes;
    int steps0, played0, built0;
    readonly Stopwatch sw = new();
    const int Warm = 120, Window = 600;
    const float Dt = 1f / 60;
    static readonly Vector3 Grass = new(0, 0, 0), Water = new(4000, 0, 0);
    static readonly Vector2[] Square = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

    public override void _Ready()
    {
        off = System.Environment.GetEnvironmentVariable("MS2_MOVE_FX_OFF") == "1";
        int n = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_MOVE_FX_PCS"), out var v) && v > 0 ? v : 8;
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        Floor(Grass, "grass", false);
        Floor(Water, "water", true);
        var table = new GroundEffectTable(p => packs.Exists("Xml", p) ? System.Text.Encoding.UTF8.GetString(packs.Read("Xml", p)) : null);
        fx = new GroundEffects(packs, builder);
        AddChild(fx);
        for (int i = 0; i < n; i++)
        {
            var (visual, anim, md, bodyDir) = Ms2Godot.Look.PlayerLook.Build(builder, packs);
            var pc = Player.Create(visual, anim, faceGrids);
            pc.Gender = bodyDir == "male" ? 0 : 1;
            pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
            AddChild(pc);
            pc.SetProcess(false);
            pc.SetPhysicsProcess(false);
            pc.ScriptDriven = true;
            pc.BoundsMin = new Vector3(-10000, -10000, -10000);
            pc.BoundsMax = new Vector3(10000, 10000, 10000);
            var floor = i % 2 == 0 ? Grass : Water;
            pc.GlobalPosition = floor + new Vector3(-600 + 300 * (i / 2 % 4), 400, -600 + 300 * (i / 8));
            pcs.Add(pc);
            if (off) continue;
            var s = new FootstepSounds(null, table, pc);
            AddChild(s);
            var p = pc;
            s.EffectFile = f => fx.Play(f, p.GlobalPosition, p.Visual?.GlobalRotation.Y ?? 0);
            s.Ground = () => p.GroundMaterial;
            s.Allows = (action, g) => Ms2.Net.Replay.GroundEffectGate.Allows(true, 0, p.InBattle, action, g, false, true, true);
            pc.StepKey += s.Step;
            pc.Landed += s.Land;
            pc.SwimTubes.Start = _ => { swimStarts++; return ++nextTube; };
            pc.SwimTubes.Stop = _ => swimStops++;
            steps.Add(s);
        }
        step = typeof(Player).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic);
    }

    void Floor(Vector3 at, string material, bool water)
    {
        var sb = new StaticBody3D { Position = at + new Vector3(0, 75, 0) };
        var cs = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(3000, 150, 3000) } };
        FieldBuilder.TagGround(cs, material);
        if (water) cs.SetMeta(FieldBuilder.KindMeta, MoveConfig.WaterGroup);
        sb.AddChild(cs);
        AddChild(sb);
    }

    int Steps() { int s = 0; foreach (var f in steps) s += f.Steps; return s; }

    public override void _PhysicsProcess(double delta)
    {
        if (frame == Warm)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            bytes0 = GC.GetAllocatedBytesForCurrentThread();
            gen0 = GC.CollectionCount(0);
            steps0 = Steps(); played0 = fx.Played; built0 = fx.Built;
        }
        if (frame > Warm) frameMs.Add(sw.Elapsed.TotalMilliseconds);
        sw.Restart();
        // each side of the square for 60 frames, every pc on its own phase
        long b = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < pcs.Count; i++)
        {
            var pc = pcs[i];
            pc.Input2 = Square[(frame / 60 + i) % 4];
            step.Invoke(pc, stepArgs);
            pc.Anim?.Advance(Dt);
        }
        if (frame >= Warm) stepBytes += GC.GetAllocatedBytesForCurrentThread() - b;
        peakFx = Math.Max(peakFx, fx.GetChildCount());
        if (++frame < Warm + Window) return;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - bytes0;
        frameMs.Sort();
        int swimming = pcs.Count(p => p.OnWater);
        GD.Print($"move effects perf: {(off ? "off" : "on")}, {pcs.Count} pcs ({swimming} on water), {Window} frames: " +
                 $"{bytes / Window} B/frame main thread ({stepBytes / Window} in the steps and effect plays, {(bytes - stepBytes) / Window} in the rest of the frame), gen0 {GC.CollectionCount(0) - gen0}, frame median {frameMs[frameMs.Count / 2]:0.000} ms " +
                 $"worst {frameMs[^1]:0.000} ms, {Steps() - steps0} steps, {fx.Played - played0} effect plays, {fx.Built - built0} built, {fx.Released} taken back (peak {peakFx} alive), " +
                 $"swim effects {swimStarts} started {swimStops} stopped");
        SetPhysicsProcess(false);
        GetTree().Quit(0);
    }
}
