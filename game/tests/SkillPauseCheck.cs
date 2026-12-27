using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using Ms2Godot.Movement;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/skill_pause.tscn) of the own skill state's hit pause on the player's body
/// (Unk_SkillPauseEvent, stateskill.cpp:205-306; the owner's "skill" pause key, gameobject.cpp:902-910; feature 0xca's hold,
/// FUN_1417edc20 :2846-2853):
/// - Knight ShieldRush (10100091) mid rush: the pause key sets the cast's speed scale to 0, the sequence stays playing at
///   the same time, and the motion hold keeps the body where it was; the release puts the speed scale back and the rush
///   moves on;
/// - the first skill of the data whose motion has a pause attack at a point key and a "pauseEvent" key in a sequence the
///   body plays, run the way the HUD runs it (the point's hit arms, the key starts, UpdatePause each frame at 60 fps): the
///   body holds for the duration less the frame's lag, the speed scale comes back after, and with a shake duration the
///   start queues the shake that moves the camera.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class SkillPauseCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    Player pc;
    MethodInfo step;
    PackSet packs;
    int frames;
    const float Dt = 1f / 60;
    const int ShieldRush = 10100091;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        var sb = new StaticBody3D { Position = new Vector3(0, -50, 0) };
        sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 100, 4000) } });
        AddChild(sb);
        var (visual, anim, md, bodyDir) = Ms2Godot.Look.PlayerLook.Build(builder, packs);
        pc = Player.Create(visual, anim, faceGrids);
        pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        pc.ScriptDriven = true;
        pc.BoundsMin = new Vector3(-2000, -2000, -1000);
        pc.BoundsMax = new Vector3(2000, 2000, 1000);
        pc.GlobalPosition = new Vector3(0, 5, 0);
        step = typeof(Player).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic);
    }

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    void Frame() { step.Invoke(pc, new object[] { (double)Dt }); pc.Anim.Advance(Dt); }

    bool Play(Ms2.Formats.World.SkillTable table, int skill, int level, int motion, string sequence)
    {
        var m = table.Motion(skill, level, motion);
        var st = table.StateMove(skill);
        if (m == null) return false;
        var move = new CastMove(m.MoveType, m.KeyMove, m.MoveDistance, m.MoveAngle, st.MoveType, st.MovingInMovekey, st.MagicControl,
            new System.Numerics.Vector3(1, 0, 0), m.IgnoreCollisionGroups);
        return pc.PlaySkillSequence(sequence, 1, move, 0);
    }

    void Run()
    {
        for (int i = 0; i < 30; i++) Frame();   // land
        var table = Ms2.Formats.World.SkillTable.For(packs);
        HoldMidRush(table);
        pc.CancelSkillSequence();
        for (int i = 0; i < 10; i++) Frame();
        DataPause(table);
    }

    void HoldMidRush(Ms2.Formats.World.SkillTable table)
    {
        Expect(Play(table, ShieldRush, 1, 0, "Knight_ShieldRush_A"), "Knight_ShieldRush_A did not play");
        float move0 = pc.Anims.TextKey(pc.SkillSequence, "move0");
        for (int i = 0; i < 40 && pc.SkillSequencePosition >= 0 && pc.SkillSequencePosition < move0 + 0.05; i++) Frame();
        Expect(pc.SkillSequencePosition >= move0, $"the rush did not reach move0 ({move0})");
        float before = (float)pc.Anim.SpeedScale;
        var at = pc.GlobalPosition;
        double pos = pc.SkillSequencePosition;
        pc.SetSkillPaused(true);
        pc.SkillPauseHoldsMotion = true;
        Expect(pc.Anim.SpeedScale == 0, $"paused: speed scale {pc.Anim.SpeedScale}");
        for (int i = 0; i < 10; i++) Frame();
        Expect(pc.SkillSequence != null, "the paused sequence stopped playing");
        Expect(System.Math.Abs(pc.SkillSequencePosition - pos) < 1e-6, $"the paused sequence moved {pos} -> {pc.SkillSequencePosition}");
        Expect(Flat(pc.GlobalPosition, at) < 0.01f, $"the held body moved {Flat(pc.GlobalPosition, at):0.00}");
        pc.SetSkillPaused(false);
        pc.SkillPauseHoldsMotion = false;
        Expect(pc.Anim.SpeedScale == before, $"released: speed scale {pc.Anim.SpeedScale}, was {before}");
        for (int i = 0; i < 6; i++) Frame();
        Expect(pc.SkillSequencePosition > pos, "the released sequence did not go on");
        Expect(Flat(pc.GlobalPosition, at) > 10, $"the released rush moved only {Flat(pc.GlobalPosition, at):0}");
        GD.Print($"skill pause: rush held at {pos:0.000} s for 10 frames, then moved {Flat(pc.GlobalPosition, at):0}");
        // a cancel while paused leaves the skill state, whose vfunc_5 stops the pause (stateskill.cpp:512): the speed scale is
        // back in the same frame, and a pause asked with no cast left holds nothing
        pc.SetSkillPaused(true);
        pc.CancelSkillSequence();
        Expect(pc.Anim.SpeedScale == before, $"cancelled while paused: speed scale {pc.Anim.SpeedScale}, was {before}");
        pc.SetSkillPaused(true);
        Expect(pc.Anim.SpeedScale == before, $"paused with no cast: speed scale {pc.Anim.SpeedScale}, was {before}");
        pc.SetSkillPaused(false);
        // a sequence that ends on its own in the frame a pause begins leaves the state the same way: the pause is released with
        // it (vfunc_5 runs on every exit, not only a cancel)
        Expect(Play(table, ShieldRush, 1, 0, "Knight_ShieldRush_A"), "Knight_ShieldRush_A did not play (end case)");
        for (int i = 0; i < 5; i++) Frame();
        pc.SeekSkillSequence(pc.Anim.CurrentAnimationLength - Dt / 2, false);
        Frame();
        pc.SetSkillPaused(true);
        Expect(pc.Anim.SpeedScale == 0, $"end case: paused speed scale {pc.Anim.SpeedScale}");
        Frame();
        Expect(pc.SkillSequence == null, "end case: the stopped sequence still counts as playing");
        Expect(pc.Anim.SpeedScale == before, $"the sequence ended while paused: speed scale {pc.Anim.SpeedScale}, was {before}");
        pc.SetSkillPaused(false);
        pc.Anim.SpeedScale = before;
    }

    static float KeyTime(ActionAnims anims, string seq, string text)
    {
        if (seq == null || !anims.Kf.TryGetValue(seq, out var kf)) return -1;
        foreach (var (t, s) in kf.TextKeys)
            if (string.Equals(s, text, System.StringComparison.Ordinal)) return (float)t;
        return -1;
    }

    void DataPause(Ms2.Formats.World.SkillTable table)
    {
        var tables = new Ms2.Ui.GameTables(packs, "en");
        SkillLevelData lv = null;
        SkillAttackData attack = null;
        string sequence = null;
        int motion = -1, skill = 0;
        float keyAt = -1, pointAt = -1;
        foreach (var d in tables.Skills.Skills.Values.OrderBy(d => d.Id))
        {
            var l = d.GetLevelData(1);
            if (l == null) continue;
            for (int m = 0; m < l.Motions.Count && lv == null; m++)
            {
                var mo = l.Motions[m];
                // the data first: an attack with a pause of 3 frames or more and a shake, then the body's sequence
                if (string.IsNullOrEmpty(mo.SequenceName) || !mo.Attacks.Any(a => a.Pause.Duration >= 0.05f && a.Pause.ShakeDuration > 0)
                    || pc.Anims.Sequence(mo.SequenceName) is not { } key) continue;
                float k = KeyTime(pc.Anims, key, "pauseEvent");
                if (k <= 0) continue;
                foreach (var a in mo.Attacks)
                {
                    float pt = KeyTime(pc.Anims, key, a.Point);
                    if (!a.Pause.Has || a.Pause.Duration < 0.05f || a.Pause.ShakeDuration <= 0 || pt <= 0) continue;
                    lv = l; attack = a; sequence = mo.SequenceName; motion = m; keyAt = k; pointAt = pt; skill = (int)d.Id;
                    break;
                }
            }
            if (lv != null) break;
        }
        Expect(lv != null, "no skill with a pause attack, its point key and a pauseEvent key on the body");
        if (lv == null) return;
        Expect(Play(table, skill, 1, motion, sequence), $"{skill} {sequence} did not play");
        var camera = new Camera3D();
        AddChild(camera);
        CameraShakes.Effects.Clear();
        var p = new SkillPauseEvent();
        double now = 100, prev = pc.SkillSequencePosition, pausedFrom = -1, pausedTo = -1, heldPos = -1;
        bool shaken = false, moved = false, heldStill = true;
        for (int i = 0; i < 240 && pc.SkillSequence != null; i++)
        {
            Frame();
            now += Dt;
            double pos = pc.SkillSequencePosition;
            if (pos < 0) break;
            // the HUD's frame: UpdatePause, then the keys the sequence passed (the point's hit arms, the key starts)
            p.Update(now, 60);
            double shakeAt;
            if (prev < keyAt && pos >= keyAt && p.Start(now, 60, out shakeAt)) { CameraShakes.Effects.Add(SkillPauseEvent.Shake(p.Attack.Pause, shakeAt), true); shaken = true; }
            if (prev < pointAt && pos >= pointAt && p.Arm(lv, attack.Point, 60, out shakeAt)) { CameraShakes.Effects.Add(SkillPauseEvent.Shake(p.Attack.Pause, shakeAt), true); shaken = true; }
            pc.SetSkillPaused(p.Paused);
            if (p.Paused)
            {
                if (pausedFrom < 0) { pausedFrom = now; heldPos = pos; }
                else if (System.Math.Abs(pos - heldPos) > 1e-6) heldStill = false;
                Expect(pc.Anim.SpeedScale == 0, $"paused at {now - 100:0.000}: speed scale {pc.Anim.SpeedScale}");
            }
            else if (pausedFrom >= 0 && pausedTo < 0) pausedTo = now;
            var cam = camera.GlobalPosition;
            if (CameraShakes.Apply(camera, now) && camera.GlobalPosition != cam) moved = true;
            prev = pos;
        }
        Expect(pausedFrom >= 0, $"{skill} {sequence}: the pause never started (key {keyAt}, point {pointAt})");
        Expect(pausedTo > 0, $"{skill} {sequence}: the pause never ended");
        Expect(heldStill, "the sequence moved while paused");
        Expect(pc.Anim.SpeedScale == 1, $"after the pause: speed scale {pc.Anim.SpeedScale}");
        // UpdatePause ends it once now - start > duration - lag (lag 1/60 - 0.016): in frames, the first after that
        double held = pausedTo - pausedFrom;
        Expect(held >= attack.Pause.Duration - Dt && held <= attack.Pause.Duration + 2 * Dt, $"held {held:0.000} s for a {attack.Pause.Duration} s pause");
        Expect(shaken, "the start queued no shake");
        Expect(moved, "the shake never moved the camera");
        GD.Print($"skill pause: {skill} {sequence} key {keyAt:0.000} point {attack.Point} {pointAt:0.000}: held {held:0.000} s "
            + $"(pause {attack.Pause.Duration}, shake {attack.Pause.ShakeDuration} amp {attack.Pause.Amp})");
        CameraShakes.Effects.Clear();
    }

    public override void _Process(double delta)
    {
        if (++frames != 5) return;
        SetProcess(false);
        try { Run(); }
        catch (System.Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        foreach (var f in fails) GD.Print($"skill pause: FAIL {f}");
        GD.Print($"skill pause: {(fails.Count == 0 ? "OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
