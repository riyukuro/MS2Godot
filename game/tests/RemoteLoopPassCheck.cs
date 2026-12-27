using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Ui;
using Ms2Godot.Movement;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_loop_pass.tscn) of the end of a looping sequence on another
/// player, with an instrument sequence whose kf cycles (a Linear clip):
/// - In StatePlayInstrument, StatePlayInstrument::EndOfSequence (stateplayinstrumentdata.cpp:457-461) runs once per pass, as
///   the "end" key is thrown once per pass of a looping kf (NiControllerSequence.cpp:542-589): one clip length after the
///   play it has run once, after two lengths twice.
/// - A body on its looping idle that StateStun sub 0x41 pauses while the buff stuns it (GameObject::FUN_14123d7a0("stun",
///   1 / 0), gameobject.cpp:902-909) throws no "end" key while paused: once the buff ends, StateStun goes to StateIdle and the
///   idle plays on with no EndOfSequence and no wrap. A sequence that had ended or was stopped does not start over.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemoteLoopPassCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    RemotePc inst, stun;
    int frame;
    const float Dt = 1f / 60f;
    string seqName, key, stunKey;
    int lengthFrames, instStart, instEnds0, stunEnds0, stunAt, holdFrames;
    bool stunHeld;
    InstrumentTable.Instrument row;

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        var floor = new StaticBody3D { CollisionLayer = 1, Position = new Vector3(0, -50, 0) };
        floor.SetMeta(FieldBuilder.GroupMeta, 0);
        var cs = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 100, 4000) } };
        FieldBuilder.TagGround(cs, "stone");
        floor.AddChild(cs);
        AddChild(floor);
        var md = builder.LoadModel("female/f_body.nif");
        RemotePc Make(string name, Vector3 at)
        {
            var visual = builder.Build(md, "Female");
            var anim = visual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
            var pc = RemotePc.Create(name, visual, anim, ActionAnims.Load(packs, builder, md, anim, "female"), MoveConfig.SceneGravity, at, 0, faceGrids);
            AddChild(pc.Body);
            return pc;
        }
        inst = Make("Inst", new Vector3(0, 25, 0));
        stun = Make("Stun", new Vector3(500, 25, 0));
        // the first instrument row with a sequence the body has whose kf cycles: its ready pose then loops
        var table = InstrumentTable.Load(packs);
        foreach (var r in table.Instruments.OrderBy(r => r.Id))
        {
            foreach (var n in new[] { r.AnimationReady, r.AnimationPlayIdle, r.AnimationPlayLevel1, r.AnimationPlayLevel2, r.AnimationPlayLevel3, r.AnimationPlayLevel4 })
            {
                string k = inst.Anims.Sequence(n);
                var clip = k == null ? null : inst.Anim.GetAnimation(k);
                if (clip == null || clip.LoopMode != Animation.LoopModeEnum.Linear || clip.Length < 0.5f || clip.Length > 5f) continue;
                seqName = n; key = k; row = r with { AnimationReady = n }; lengthFrames = Mathf.CeilToInt(clip.Length / Dt);
                break;
            }
            if (key != null) break;
        }
        stun.States.StunPaused = stun.SetStunPaused;   // as the field's remote layer wires it
        stun.States.Stunned = () => stunHeld;
        inst.HookPlayInstrument();
        inst.PlayInstrumentLookup = id => id == row.Id ? row : (InstrumentTable.Instrument?)null;
        GD.Print($"remote loop pass: {table.InstrumentCount} instruments, looping sequence '{seqName}' of instrument {row.Id}, {lengthFrames} frames");
    }

    public override void _PhysicsProcess(double delta)
    {
        frame++;
        if (frame < 3) return;
        if (frame == 3)
        {
            if (key == null) { Done("no instrument sequence of the body loops"); return; }
            inst.Spawn(); stun.Spawn();
            // the bodies step on physics frames, the clock the frame counts below are in: on idle frames a loaded machine runs
            // several physics frames per idle frame and the clip falls behind the count
            inst.Anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Physics;
            stun.Anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Physics;
            return;
        }
        // the players step after this node: the keys of their last step, then this frame
        inst.TakeKeys(); stun.TakeKeys();
        inst.Tick(Dt);
        stun.Tick(Dt);
        if (frame == 60)
        {
            var s = new StateSync { State = (byte)PlayInstrumentState.StateId, Flags = StateSync.Flag.Flag1, Flag1Value = row.Id, SyncNumber = 0x7fffffff };
            var p = inst.Position;
            s.Position = new Vector3S((short)p.X, (short)p.Y, (short)p.Z);
            inst.States.Push(SyncRecord.From(s));
            return;
        }
        if (frame == 61)
        {
            if (inst.States.Cur != RemotePcStates.StatePlayInstrument || inst.Anim.CurrentAnimation != key)
            { Done($"instrument: state {inst.States.Cur}, playing '{inst.Anim.CurrentAnimation}', not StatePlayInstrument on '{key}'"); return; }
            stunKey = stun.Anim.CurrentAnimation;
            var idle = string.IsNullOrEmpty(stunKey) ? null : stun.Anim.GetAnimation(stunKey);
            if (stun.States.Cur != RemotePcStates.StateIdle || idle == null || idle.LoopMode != Animation.LoopModeEnum.Linear || idle.Length < 0.5f)
            { Done($"stun: state {stun.States.Cur}, playing '{stunKey}' ({idle?.LoopMode}, {idle?.Length:0.##} s), not a looping idle of 0.5 s or more"); return; }
            instStart = frame; instEnds0 = inst.InstrumentSequenceEnds;
            // a BLEND into the sequence holds its first frame for the blend's length first (NiControllerSequence.cpp:389-406):
            // its passes end that much later
            float hold = (float)typeof(RemotePc).GetField("blendHold", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(inst);
            holdFrames = hold > 0 ? (int)System.Math.Ceiling(hold / Dt) : 0;
            GD.Print($"remote loop pass: instrument: the blend holds the first frame {holdFrames} frames");
            return;
        }
        // the stun: StateStun sub 0x41 pauses the body while the buff stuns it, from a frame with 0.3 s of the idle's pass left,
        // for 30 frames; then the buff ends, StateStun goes to StateIdle and the idle plays on
        if (stunAt == 0 && frame > 70 && stun.Anim.CurrentAnimationPosition + 0.3 < stun.Anim.CurrentAnimationLength)
        {
            stunAt = frame; stunHeld = true; stunEnds0 = stun.SequenceEnds;
            if (!stun.States.BuffStun(1, StunState.SubPause, "", 100, 100)) { Done($"stun: StateStun not entered, state {stun.States.Cur}"); return; }
        }
        if (stunAt > 0 && frame == stunAt + 30)
        {
            if (stun.States.Cur != RemotePcStates.StateStun || !stun.StunPausedNow || stun.Anim.Active)
                fails.Add($"stun: state {stun.States.Cur}, paused {stun.StunPausedNow}, animation active {stun.Anim.Active} in the stun; wants StateStun, paused");
            stunHeld = false;
        }
        if (stunAt > 0 && frame == stunAt + 33)
        {
            int ends = stun.SequenceEnds - stunEnds0;
            if (ends != 0 || stun.SequenceEnded) fails.Add($"stun: after the release {ends} EndOfSequence, wrapped {stun.SequenceEnded}; wants none");
            if (stun.States.Cur != RemotePcStates.StateIdle || stun.Anim.CurrentAnimation != stunKey || !stun.Anim.IsPlaying())
                fails.Add($"stun: after the release state {stun.States.Cur}, playing '{stun.Anim.CurrentAnimation}' (playing {stun.Anim.IsPlaying()}); wants StateIdle on '{stunKey}'");
            GD.Print($"remote loop pass: stun release: {ends} EndOfSequence, wrapped {stun.SequenceEnded}, state {stun.States.Cur}");
        }
        int at1 = instStart + holdFrames + lengthFrames + 3, at2 = instStart + holdFrames + 2 * lengthFrames + 3;
        if (instStart > 0 && (frame == at1 || frame == at2))
        {
            int want = frame == at1 ? 1 : 2, got = inst.InstrumentSequenceEnds - instEnds0;
            if (got != want) fails.Add($"instrument: {got} EndOfSequence after {want} passes of '{key}', not {want}");
            if (inst.States.Cur != RemotePcStates.StatePlayInstrument) fails.Add($"instrument: state {inst.States.Cur} after {want} passes");
            GD.Print($"remote loop pass: instrument: {got} EndOfSequence after {want} passes");
            if (frame == at2) { EndedSequence(); Done(null); }
        }
    }

    // a stun's pause and its end leave an ended or a stopped sequence as it is; one that was playing plays on
    void EndedSequence()
    {
        var once = stun.Anims.Kf.Where(k => k.Value.Name != null && stun.Anim.HasAnimation(k.Key) && stun.Anim.GetAnimation(k.Key).LoopMode == Animation.LoopModeEnum.None)
            .OrderBy(k => k.Key, System.StringComparer.Ordinal).Select(k => k.Value.Name).FirstOrDefault();
        if (once == null || !stun.PlayNamed(once, 1)) { fails.Add($"ended: no sequence without a loop ('{once}')"); return; }
        var anim = stun.Anim; anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        double length = anim.CurrentAnimationLength;
        void Step(double dt) { if (anim.Active && anim.IsPlaying()) anim.Advance(dt); stun.TakeKeys(); }
        void Stun() { stun.SetStunPaused(true); Step(0.05); stun.SetStunPaused(false); }
        var holds = typeof(RemotePc).GetField("blendHold", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        // the hold alone: a whole Tick has the idle state play its idle again
        var tickHold = typeof(RemotePc).GetMethod("TickBlendHold", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        void Hold() => tickHold.Invoke(stun, new object[] { Dt });
        for (int i = 0; i < 60 && (float)holds.GetValue(stun) > 0; i++) Hold();   // the blend into it first
        Step(0); Step(length / 4);
        Stun(); double at = anim.CurrentAnimationPosition; Step(length / 4);
        if (!anim.IsPlaying() || anim.CurrentAnimationPosition <= at) fails.Add($"ended: '{once}' does not play on after the stun ({at:0.###})");
        int ends = stun.SequenceEnds;
        for (int i = 0; i < 20 && anim.IsPlaying(); i++) Step(length / 4);
        if (anim.IsPlaying() || stun.SequenceEnds != ends + 1) { fails.Add($"ended: '{once}' playing {anim.IsPlaying()}, {stun.SequenceEnds - ends} ends, not 1"); return; }
        Stun(); Step(length * 2);
        if (anim.IsPlaying() || stun.SequenceEnds != ends + 1) fails.Add($"ended: '{once}' starts over after the stun (playing {anim.IsPlaying()}, {stun.SequenceEnds - ends} ends)");
        stun.SeekCast(0); Step(0); Step(length / 4); stun.StopAnimation();
        Stun();
        if (anim.IsPlaying()) fails.Add($"ended: the stopped '{once}' plays on after the stun");
        // played again after StopAnimation it begins at 0, not where it was held: by name and by action
        string idleName = stun.Anims.Kf[stunKey].Name;
        foreach (bool byAction in new[] { false, true })
        {
            bool Play() => byAction ? stun.PlayAction((int)ActionAnims.Act.Idle, 1, false) : stun.PlayNamed(once, 1);
            Play();
            while ((float)holds.GetValue(stun) > 0) Hold();
            Step(0.2); stun.StopAnimation(); double stood = anim.CurrentAnimationPosition; Play();
            if (stood < 0.05 || anim.CurrentAnimationPosition != 0) fails.Add($"stopped at {stood:0.###} and played again{(byAction ? " by action" : "")}: at {anim.CurrentAnimationPosition:0.###}, not 0");
        }
        // the "end" of the sequence before is not the new one's: while it still waits at the play, and while it fades out
        foreach (bool fades in new[] { false, true })
        {
            stun.PlayNamed(idleName, 1); Step(0.01); stun.PlayNamed(once, 1);
            while ((float)holds.GetValue(stun) > 0) Hold();
            Step(0); Step(length - 0.03);
            ends = stun.SequenceEnds;
            if (!fades) anim.Advance(0.05);
            stun.PlayNamed(idleName, 1); Step(0.05); Step(0.05);
            if (stun.SequenceEnds != ends) fails.Add($"ended: '{once}' ends '{idleName}', played {(fades ? "just before" : "just after")} its end");
        }
        // a blend's held first frame waits in the pause and goes on after it
        stun.PlayNamed(once, 1);
        while ((float)holds.GetValue(stun) > 0) Hold();
        if (!stun.PlayAction((int)ActionAnims.Act.Idle, 1, true) || (float)holds.GetValue(stun) <= 0) { fails.Add("hold: the idle comes without a held first frame"); return; }
        float held = (float)holds.GetValue(stun);
        stun.SetStunPaused(true); for (int i = 0; i < 30; i++) { Hold(); Step(Dt); } stun.SetStunPaused(false);
        if ((float)holds.GetValue(stun) != held || anim.CurrentAnimationPosition != 0)
            fails.Add($"hold: {(float)holds.GetValue(stun):0.###} s left at {anim.CurrentAnimationPosition:0.###} after the stun, not {held:0.###} at 0");
        GD.Print($"remote loop pass: '{once}' ({length:0.##} s) ended and stopped stays so over a stun");
    }

    void Done(string fail)
    {
        if (fail != null) fails.Add(fail);
        foreach (var f in fails) GD.PrintErr("remote loop pass: " + f);
        GD.Print(fails.Count == 0 ? "remote loop pass: OK" : "remote loop pass: FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
