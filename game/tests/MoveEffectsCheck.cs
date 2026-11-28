using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Audio;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using Ms2Godot.World;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/move_effects.tscn) of the own pc's move effects on its built body and the data's
/// groundeffect rows, wired as the field wires them (Field.cs: the player's StepKey and Landed to FootstepSounds, its
/// effect files to GroundEffects):
/// - the steps come from the body's text keys (PCBase::TextKeyEvent, pcbase.cpp:997-1008): Run_A's run0/run1 and Walk_A's
///   walk on a grass floor and on a stone floor (an entity with no MapAttribute, "default"), SwimRun_A's run0..run5 and
///   SwimIdle_A's walk on water; each step plays one file per &lt;effects&gt; block of that ground's row
///   (CGroundEffectDataManager::GetEffectFiles, groundeffectdata.cpp:249-270), and the nif parts start effect instances;
/// - the kept swim effects: StateIdle on water starts PC::GetSwimEffectName(0x30) (stateidle.cpp:177-183), StateSwim
///   0x31 (stateswim.cpp:93), each leave stops its own (stateidle.cpp:202, stateswim.cpp:137);
/// - a step allocates nothing once its ground is read.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class MoveEffectsCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    readonly List<(string Ground, string Action, string File)> played = new();
    readonly List<(string Ground, string Action)> stepped = new();
    readonly List<string> tubes = new();
    Player pc;
    FootstepSounds steps;
    GroundEffectTable table;
    GroundEffects fx;
    MethodInfo step;
    int frames, nextTube;
    const float Dt = 1f / 60;
    static readonly Vector3 Grass = new(0, 0, 0), Stone = new(0, 0, 3000), Water = new(3000, 0, 0);

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        Floor(Grass, "grass", false);
        Floor(Stone, "", false);
        Floor(Water, "water", true);
        var (visual, anim, md, bodyDir) = Ms2Godot.Look.PlayerLook.Build(builder, packs);
        pc = Player.Create(visual, anim, faceGrids);
        pc.Gender = bodyDir == "male" ? 0 : 1;
        pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        pc.ScriptDriven = true;
        pc.BoundsMin = new Vector3(-10000, -10000, -10000);
        pc.BoundsMax = new Vector3(10000, 10000, 10000);
        pc.GlobalPosition = Grass + new Vector3(0, 150, 0);

        // Field.cs's wiring, with the data's table and the effect scene runtime
        table = new GroundEffectTable(p => packs.Exists("Xml", p) ? System.Text.Encoding.UTF8.GetString(packs.Read("Xml", p)) : null);
        steps = new FootstepSounds(null, table, pc);
        AddChild(steps);
        fx = new GroundEffects(packs, builder);
        AddChild(fx);
        steps.EffectFile = f => { played.Add((steps.LastGround, steps.LastAction, f)); fx.Play(f, pc.GlobalPosition, 0); };
        steps.Ground = () => pc.GroundMaterial;
        steps.Allows = (action, g) => Ms2.Net.Replay.GroundEffectGate.Allows(true, 0, pc.InBattle, action, g, false, true, true);
        pc.StepKey += k => stepped.Add((pc.GroundMaterial, k));
        pc.StepKey += steps.Step;
        pc.Landed += steps.Land;
        pc.SwimTubes.Start = a => { tubes.Add($"start {a:x}"); return ++nextTube; };
        pc.SwimTubes.Stop = id => tubes.Add($"stop {id}");
        step = typeof(Player).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic);
    }

    // a floor the player stands on: 2400 x 2400, its top at y 150 (MS2 cubes stand on their entity's Z)
    void Floor(Vector3 at, string material, bool water)
    {
        var sb = new StaticBody3D { Position = at + new Vector3(0, 75, 0) };
        var cs = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(2400, 150, 2400) } };
        FieldBuilder.TagGround(cs, material);
        if (water) cs.SetMeta(FieldBuilder.KindMeta, MoveConfig.WaterGroup);
        sb.AddChild(cs);
        AddChild(sb);
    }

    // a physics step, then the idle frame's animation advance (the body's keys are read on the next step)
    void Steps(float seconds)
    {
        for (float t = 0; t < seconds - 1e-4f; t += Dt)
        {
            step.Invoke(pc, new object[] { (double)Dt });
            pc.Anim?.Advance(Dt);
        }
    }

    void Where(string what) => GD.Print($"move effects: {what}: at {pc.GlobalPosition}, {pc.State}, anim {pc.CurrentAnim}, ground '{pc.GroundMaterial}', water {pc.OnWater}");

    // onto another floor: dropped from above with a moment of input (an idle pc does not start a fall), so the landing's ray
    // reads the new floor; then a rest
    void Drop(Vector3 floor)
    {
        pc.GlobalPosition = floor + new Vector3(0, 400, 0);
        pc.Input2 = new Vector2(0, 1);
        Steps(0.1f);
        pc.Input2 = Vector2.Zero;
        Steps(1.5f);
    }

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    void Clear() { played.Clear(); stepped.Clear(); tubes.Clear(); }

    // the phase's steps: each on the expected ground, its actions in the allowed set, and each file from its row's blocks
    void Phase(string what, string ground, string[] actions, bool everyAction)
    {
        Where(what);
        var seen = stepped.Select(s => s.Action).Distinct().OrderBy(a => a, StringComparer.Ordinal).ToList();
        GD.Print($"move effects: {what}: {stepped.Count} steps ({string.Join(" ", seen)}) on '{string.Join(",", stepped.Select(s => s.Ground).Distinct())}', " +
                 $"{played.Count} files ({string.Join(", ", played.Select(p => p.File).Distinct())})");
        Expect(stepped.Count >= 3, $"{what}: {stepped.Count} steps");
        Expect(stepped.All(s => s.Ground == ground), $"{what}: a step off '{ground}'");
        Expect(seen.All(actions.Contains), $"{what}: actions {string.Join(" ", seen)}");
        if (everyAction) Expect(actions.All(seen.Contains), $"{what}: not every key of {string.Join(" ", actions)} stepped");
        var rows = table.Actions(ground).ToDictionary(a => a.Action, a => a.Blocks);
        foreach (var (g, action, file) in played)
            Expect(rows.TryGetValue(action, out var blocks) && blocks.Any(b => b.Contains(file)), $"{what}: {file} is not in {g}/{action}");
        Expect(played.Count > 0, $"{what}: no effect file played");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (++frames != 3) return;
        SetPhysicsProcess(false);
        try { Run(); }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        GD.Print($"move effects: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        Expect(pc.Anims?.Kf != null, "no kf keys");
        Steps(0.5f);                       // land and rest: the material refreshed
        Clear();

        pc.Input2 = new Vector2(0, 1);
        Steps(2f);
        Phase("run on grass", "grass", new[] { "run0", "run1" }, true);
        int fxBefore = fx.Played;

        Clear();
        pc.WalkMode = true;
        Steps(2f);
        Phase("walk on grass", "grass", new[] { "walk" }, true);
        pc.WalkMode = false;
        pc.Input2 = Vector2.Zero;

        Drop(Stone);
        Clear();
        pc.Input2 = new Vector2(0, 1);
        Steps(2f);
        Phase("run on stone", "default", new[] { "run0", "run1" }, true);
        pc.Input2 = Vector2.Zero;
        Expect(fx.Played > 0 || fxBefore > 0, "no nif part of a ground step made an effect instance");

        Drop(Water);
        Expect(pc.OnWater && pc.ClientStateId == SwimEffects.StateIdle, $"on the water: OnWater {pc.OnWater}, state {pc.ClientStateId:x}");
        Expect(pc.SwimTubes.IdleEffect != 0 && tubes.Count > 0 && tubes[0] == "start 30", $"water idle effect: {string.Join(", ", tubes)}");
        Clear();
        Steps(3f);
        Phase("idle on water", "water", new[] { "walk" }, true);
        int swimBefore = fx.Played;

        Clear();
        int idle = pc.SwimTubes.IdleEffect;
        pc.Input2 = new Vector2(0, 1);
        Steps(3f);
        Expect(pc.ClientStateId == SwimEffects.StateSwim, $"swim: state {pc.ClientStateId:x}");
        Expect(tubes.Count >= 2 && tubes[0] == $"stop {idle}" && tubes[1] == "start 31", $"swim effects: {string.Join(", ", tubes)}");
        Expect(pc.SwimTubes.RunEffect != 0 && pc.SwimTubes.IdleEffect == 0, "the run effect is not kept while swimming");
        Phase("swim", "water", new[] { "run0", "run1", "run2", "run3", "run4", "run5" }, true);
        Expect(fx.Played > swimBefore, "no swim wave effect instance");

        tubes.Clear();
        int run = pc.SwimTubes.RunEffect;
        pc.Input2 = Vector2.Zero;
        Steps(0.5f);
        Expect(tubes.Count >= 2 && tubes[0] == $"stop {run}" && tubes[1] == "start 30", $"swim to water idle: {string.Join(", ", tubes)}");

        // a step allocates nothing once its ground is read (no sound bank: the table and the effect file hand-off)
        steps.EffectFile = null;
        foreach (var a in new[] { "walk", "run0", "run1", "run5", "rundash1", "land" }) steps.Step(a);
        long least = long.MaxValue;
        for (int r = 0; r < 5; r++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) { steps.Step("run1"); steps.Step("walk"); steps.Step("rundash1"); steps.Step("land"); }
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        GD.Print($"move effects: 800 steps on water allocate {least} B; {fx.Played} effect instances in all");
        Expect(least == 0, $"800 steps allocate {least} B");
    }
}
