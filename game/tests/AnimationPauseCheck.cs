using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/animation_pause.tscn) of the own body's paused animation (<see cref="Player.SetAnimationPaused"/>).
/// The original's actor manager only waits while it is paused (NiActorManager::Update, NiActorManager.cpp:452-473), so:
/// - a sequence stands and goes on from there at the speed it was played with;
/// - a cast paused on its first frame tells its keys at 0 once;
/// - a blend's held first frame waits too, and is held for the rest of the blend after the pause;
/// - a sequence restarted in the pause stands at 0 until the end of the pause;
/// - one that had ended stays ended.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class AnimationPauseCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    Player pc;
    MethodInfo step;
    FieldInfo hold;
    PackSet packs;
    int frames;
    const float Dt = 1f / 60;
    const string Cast = "Knight_ShieldRush_A";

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
        pc.GlobalPosition = new Vector3(0, 5, 0);
        anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        const BindingFlags own = BindingFlags.Instance | BindingFlags.NonPublic;
        step = typeof(Player).GetMethod("Step", own);
        hold = typeof(Player).GetField("blendHold", own);
    }

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    // the keys and the held frame of a body frame, then the AnimationPlayer's step as the engine makes it
    void Frames(int n)
    {
        for (int i = 0; i < n; i++)
        {
            keys.Invoke(pc, new object[] { Dt });
            tick.Invoke(pc, new object[] { Dt });
            if (pc.Anim.Active && pc.Anim.IsPlaying()) pc.Anim.Advance(Dt);
        }
    }
    static readonly MethodInfo keys = typeof(Player).GetMethod("BodyTextKeys", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly MethodInfo tick = typeof(Player).GetMethod("TickBlendHold", BindingFlags.Instance | BindingFlags.NonPublic);

    float Hold => (float)hold.GetValue(pc);
    double At => pc.Anim.IsPlaying() ? pc.Anim.CurrentAnimationPosition : -1;

    void Pause(int n) { pc.SetAnimationPaused(true); Frames(n); }
    void Resume() => pc.SetAnimationPaused(false);

    void Run()
    {
        for (int i = 0; i < 30; i++) { step.Invoke(pc, new object[] { (double)Dt }); pc.Anim.Advance(Dt); }   // land
        var clips = pc.Anims.Kf.Keys.Where(k => pc.Anim.HasAnimation(k)).OrderBy(k => k, System.StringComparer.Ordinal).ToList();
        string idle = pc.CurrentAnim;
        string blends = clips.FirstOrDefault(k => k != idle && pc.Anim.GetAnimation(k).Length > 0.5f
            && (pc.Anims.Transition(idle, k) ?? pc.Anims.DefaultTransition) is { Type: Ms2.Formats.Model.KfmFile.TransitionType.Blend } t && t.Duration >= 0.09f);
        string once = clips.FirstOrDefault(k => pc.Anim.GetAnimation(k) is { LoopMode: Animation.LoopModeEnum.None } a && a.Length > 0.5f && a.Length < 3);
        Expect(blends != null && once != null, $"no sequence with a blend from '{idle}' ('{blends}') or without a loop ('{once}')");
        if (fails.Count > 0) return;

        // the speed
        pc.PlaySequence(once, 1.5f, true, true); Frames(5);
        double at = At; Pause(20); Resume();
        Frames(1);
        double by = At - at;
        Expect(System.Math.Abs(by - 1.5 * Dt) < 1e-3, $"speed: '{once}' at {at:0.####} goes on by {by:0.####} in the frame after the pause, not {1.5 * Dt:0.####}");

        // an ended one
        Frames(400);
        Expect(!pc.Anim.IsPlaying(), $"ended: '{once}' does not end");
        Pause(5); Resume(); Frames(5);
        Expect(!pc.Anim.IsPlaying(), $"ended: '{once}' starts over after the pause");

        // a held first frame
        pc.PlaySequence(idle, 1, true, true); Frames(10);
        pc.PlaySequence(blends, 1, false);
        float whole = Hold; Frames(2); float left = Hold;
        Expect(whole > 0 && left > 0, $"hold: '{blends}' holds {whole:0.###} s, {left:0.###} after two frames");
        Pause(30);
        Expect(At == 0 && System.Math.Abs(Hold - left) < 1e-5, $"hold: at {At:0.###} with {Hold:0.###} s left after the pause's 30 frames, not 0 with {left:0.###}");
        Resume(); Frames(1);
        Expect(At == 0 && Hold > 0, $"hold: at {At:0.###} with {Hold:0.###} s left a frame after the pause");
        Frames(20);
        Expect(At > 0 && Hold < 0, $"hold: '{blends}' does not start after the hold (at {At:0.###}, {Hold:0.###} s left)");

        // the keys at 0
        int starts = 0;
        pc.SkillKey = (key, _) => { if (key == "start") starts++; };
        Expect(pc.PlaySkillSequence(Cast, 1, default, 0), $"keys: {Cast} did not play");
        pc.Anim.Advance(0); pc.Anim.Advance(0);
        keys.Invoke(pc, new object[] { Dt });
        Expect(starts == 1, $"keys: 'start' told {starts} times at the start");
        Pause(5); Resume(); Frames(5);
        Expect(starts == 1, $"keys: 'start' told {starts} times over a pause at 0");

        // a restart in the pause
        Pause(3);
        pc.PlaySequence(once, 1, true, true); Frames(3);
        pc.PlaySequence(once, 1, true, true); Frames(3);
        Expect(At == 0, $"restart: '{once}' at {At:0.###} in the pause");
        Resume(); Frames(6);
        at = At; Expect(at > 0, $"restart: '{once}' does not start after the pause");
        Pause(3); pc.PlaySequence(once, 1, true, true); Frames(3);
        Expect(At == 0, $"restart: '{once}' played again in the pause stands at {At:0.###}, not 0");
        Resume();
        GD.Print($"animation pause: '{once}' goes on by {by:0.####} s, '{blends}' held {whole:0.###} s, {left:0.###} left over the pause, start told {starts}");
    }

    public override void _Process(double delta)
    {
        if (++frames != 5) return;
        SetProcess(false);
        try { Run(); }
        catch (System.Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        foreach (var f in fails) GD.Print($"animation pause: FAIL {f}");
        GD.Print($"animation pause: {(fails.Count == 0 ? "OK" : "FAIL")}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
