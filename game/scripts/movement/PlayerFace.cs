using System;
using Godot;
using Ms2.Formats.World;
using Ms2.Ui;

namespace Ms2Godot;

/// <summary>
/// The own pc's face emotion (<see cref="FaceEmotion"/>): the face item's emotion group, ticked by the player's step, its
/// rest face following the battle stance, and the trigger's Ui sub 9 on it.
/// </summary>
public partial class Player
{
    /// <summary>The face emotion, null before the field sets it.</summary>
    public FaceEmotion FaceEmotion { get; private set; }

    long FaceMs => (long)(gameTime * 1000);

    /// <summary>The face's effect host: the kept ids belong to the field's effect layer they spawned in, so a remove after a
    /// field change stops nothing there (<see cref="Ms2.Ui.FieldScopedEffects"/>).</summary>
    Ms2.Ui.FieldScopedEffects faceEffects;

    /// <summary>The face model on (PCBase::FUN_14166f380): the group set, the rest face of the current stance.</summary>
    public void SetFace((FaceEmotion face, EmotionGroup group) f)
    {
        var before = FaceEmotion;
        FaceEmotion = f.face;
        if (FaceEmotion == null) return;
        faceEffects ??= new Ms2.Ui.FieldScopedEffects(SpawnFaceEffect, RemoveFaceEffect, () => Net.LiveSession.Instance?.KeptEffectScope);
        FaceEmotion.EffectHost = faceEffects.Host;
        FaceEmotion.TakeEffects(before);    // m_arrA30 is the pc's: a new face model keeps the effects for the next play to clear
        FaceEmotion.SetBattle(InBattle, FaceMs);
        FaceEmotion.SetGroup(f.group, FaceMs);
    }

    /// <summary>An emotion's effect on the own pc (FUN_1411a49c0 with the pc as the actor, object kind 1): kept on its body until
    /// the next face play removes it (<see cref="FaceEmotion.ClearEffects"/>); its handle, 0 when nothing spawned.</summary>
    int SpawnFaceEffect(string file)
    {
        if (Visual == null) return 0;
        int h = Net.LiveSession.Instance?.SpawnKeptEffect(file, Visual, Ms2.Audio.SoundMusicEffectState.CasterMyPc) ?? 0;
        if (Net.LiveSession.LiveCheck) GD.Print($"live: face {FaceEmotion?.Current} effect {file} -> {(h != 0 ? h.ToString() : "none")}");
        return h;
    }

    /// <summary>CEffectService::FUN_1411a6060 on a face effect. A 0 handle (nothing spawned) finds no effect there; here it is
    /// skipped, as every FadeOut caller skips it, since un-kept effect lights carry handle 0 and FadeOut(0) would end them.</summary>
    static void RemoveFaceEffect(int handle)
    {
        if (handle == 0 || Net.LiveSession.Instance is not { } live) return;
        if (Net.LiveSession.LiveCheck) GD.Print($"live: face effect {handle} removed ({(live.IsKeptEffect(handle) ? "it was on" : "it had ended")})");
        live.StopKeptEffect(handle);
    }

    /// <summary>The trigger's Ui sub 9 on the own pc: the named face, or the rest face for an empty name.</summary>
    public void TriggerFace(string name) => FaceEmotion?.Trigger(name, FaceMs);

    /// <summary>The forced rests (<see cref="RestFace"/>) so far, for the live checks.</summary>
    public int FaceRests { get; private set; }

    /// <summary>PCBase::FUN_14166f8f0(0, 1) on the own pc (StateIdle::vfunc_4's last line, stateidle.cpp:190): the text keys on
    /// and the rest face again, forced, which clears the effects the last emotion played (the air taxi call's phone).</summary>
    public void RestFace()
    {
        if (FaceEmotion == null) return;
        FaceRests++;
        FaceEmotion.ToRest(true, FaceMs);
        if (Net.LiveSession.LiveCheck) GD.Print($"live: own face rests ({FaceEmotion.Current})");
    }

    /// <summary>PCBase::FUN_14166ef10(name, 1, 0, force) on the own pc (StateStun's "Stun", statestun.cpp:112): whether it
    /// played.</summary>
    public bool PlayFace(string name, bool force) => FaceEmotion?.Play(name, force, FaceMs) == true;

    // the body's key pass: the sequence it last read and the position it read to (Restart makes the next pass throw the keys in
    // [0, position], as an activated sequence throws its keys from 0, m_bNeedFirstTextKey)
    string faceKeyAnim;
    readonly Ms2.Net.Replay.TextKeyReader faceKeys = new();

    /// <summary>PC's class id (efd::DynamicCast&lt;PC&gt;, class 0x6200003); TextKeyEvent skips only class 0x6200028.</summary>
    const int ClassPc = 0x6200003;

    /// <summary>
    /// PCBase::TextKeyEvent's run/walk branch (@0x14166bf40, pcbase.cpp:997-1008) for the own pc: a body key starting "run" or
    /// "walk", not in StateNone, is the step action CGroundEffectDataManager::PlayEffects plays (walk, run0..run5, rundash0..2:
    /// Run_A's run0/run1, Walk_A's walk keys, SwimRun_A's run0..run5, SwimIdle_A's walk). The handler takes PlayEffects' tests.
    /// </summary>
    public event Action<string> StepKey;

    /// <summary>
    /// The keys the body's target sequence passed since the last step, handed to PCBase::TextKeyEvent (pcbase.cpp:997-1039):
    /// a "run*"/"walk*" key plays the ground's step effects (<see cref="StepKey"/>), an emo_ key changes the face
    /// (<see cref="FaceEmotion.TextKey"/>; a sequence such as Emotion_Angry_A or Bore_A), an effect_ or ani_eff_ key plays its
    /// effect on the PC (<see cref="EffectKeys"/>: Jump_Damg_A's fall damage voice, the hit voices). The keys are the kf's and the body's
    /// companion xml's (<see cref="ActionAnims.Kf"/>).
    /// STILL-OPEN: on a mount the steps are the mount's sequence keys (the ridee's TextKeyEvent); the own mount's are not read.
    /// </summary>
    void BodyTextKeys()
    {
        if (Anims == null || Anim == null || string.IsNullOrEmpty(CurrentAnim) || !Anim.IsPlaying()) return;
        if (faceKeyAnim != CurrentAnim) { faceKeyAnim = CurrentAnim; faceKeys.Restart(); EffectKeys.Activated(CurrentAnim); }   // PCBase::AnimActivated
        double pos = Anim.CurrentAnimationPosition;
        // a position that went back wrapped when the clip loops; a clip whose LoopMode is not Linear (a clamp, or our mapping of
        // kf cycle 1 as a ping-pong: Gamebryo sequences are only loop or clamp) moved by a seek that restarts the mark, or back on its
        // return leg, and throws nothing
        bool wrap = faceKeys.Backwards(pos) && Anim.GetAnimation(CurrentAnim)?.LoopMode == Godot.Animation.LoopModeEnum.Linear;
        var keys = Anims.Kf.TryGetValue(CurrentAnim, out var kf) ? kf.TextKeys : null;
        var sink = new BodyKeySink { Player = this };
        faceKeys.Advance(keys, pos, wrap, ref sink);
    }

    /// <summary>The body's effect_ and ani_eff_ keys (PCBase::TextKeyEvent, pcbase.cpp:1009-1031), on the own PC with its
    /// object kind 1; set by the live session.</summary>
    public readonly Ms2.Net.Replay.PcEffectKeys EffectKeys = new();

    /// <summary>One body key to PCBase::TextKeyEvent's branches: the step keys, the effect keys and the emo_ keys.</summary>
    struct BodyKeySink : Ms2.Net.Replay.ITextKeySink
    {
        public Player Player;
        public bool Key(double time, string key)
        {
            var p = Player;
            if (Ms2.Net.Replay.GroundEffectGate.StepKey(key, p.ClientStateId, ClassPc)) p.StepKey?.Invoke(key);
            p.EffectKeys.Key(key, p.CurrentAnim);
            p.FaceEmotion?.TextKey(key, p.FaceMs);
            return true;
        }
    }

    /// <summary>A sequence started again from its start throws its keys again.</summary>
    void FaceKeysRestart() => faceKeys.Restart();
}
