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
        FaceEmotion.SetBattle(FaceFights, FaceMs);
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

    // the keys of the body's sequences (the engine's, each with its sequence), and the one PCBase::AnimActivated was last told
    readonly SequenceKeys bodyKeys = new();

    /// <summary>The engine's lists of keys end with the body, not when it only leaves the tree.</summary>
    public override void _Notification(int what)
    {
        if (what != (int)NotificationPredelete) return;
        bodyKeys.Dispose();
        Mount?.Keys.Dispose();
    }

    string faceKeyAnim;

    /// <summary>PC's class id (efd::DynamicCast&lt;PC&gt;, class 0x6200003); TextKeyEvent skips only class 0x6200028.</summary>
    const int ClassPc = 0x6200003;

    /// <summary>
    /// PCBase::TextKeyEvent's run/walk branch (@0x14166bf40, pcbase.cpp:997-1008) for the own pc: a body key starting "run" or
    /// "walk", not in StateNone, is the step action CGroundEffectDataManager::PlayEffects plays (walk, run0..run5, rundash0..2:
    /// Run_A's run0/run1, Walk_A's walk keys, SwimRun_A's run0..run5, SwimIdle_A's walk). The handler takes PlayEffects' tests.
    /// </summary>
    public event Action<string> StepKey;

    /// <summary>
    /// The keys the body's sequences threw since the last step, handed to PCBase::TextKeyEvent (pcbase.cpp:997-1050) in the order of
    /// their times: a "run*"/"walk*" key plays the ground's step effects (<see cref="StepKey"/>) and an effect_ or ani_eff_ key its
    /// effect on the PC (<see cref="EffectKeys"/>: Jump_Damg_A's fall damage voice, the hit voices), of the sequence that fades out
    /// too; an emo_ key changes the face (<see cref="FaceEmotion.TextKey"/>; a sequence such as Emotion_Angry_A or Bore_A) and the
    /// state's own handler comes last, both for the target sequence only. The keys are the kf's and the body's companion xml's
    /// (<see cref="ActionAnims.Kf"/>). On a mount the ridee's own sequence keys are told too (<see cref="MountTextKeys"/>).
    /// The step begins with them, as the callbacks come before the state's update (PCBase::vfunc_53, pcbase.cpp:3730-3732).
    /// </summary>
    void BodyTextKeys(double dt)
    {
        if (!keysTold) { bodyKeys.NewStep(); Mount?.Keys.NewStep(); }   // what ended when an input asked is this step's too
        keysTold = false;
        MountTextKeys();
        if (Anims == null || Anim == null || string.IsNullOrEmpty(CurrentAnim)) return;
        if (faceKeyAnim != CurrentAnim) { faceKeyAnim = CurrentAnim; EffectKeys.Activated(CurrentAnim); }   // PCBase::AnimActivated
        if (!bodyKeys.Any) return;
        var keys = bodyKeys.Take();
        for (int i = 0; i < keys.Length; i++)
        {
            ref readonly var e = ref keys[i];
            string key = e.Text, sequence = bodyKeys.Of(i, e);
            if (Ms2.Net.Replay.GroundEffectGate.StepKey(key, ClientStateId, ClassPc)) StepKey?.Invoke(key);
            EffectKeys.Key(key, sequence);
            if (e.Target)
            {
                FaceEmotion?.TextKey(key, FaceMs);
                CrawlTextKey(key);   // CStateManager::OnTextKeyEvent (pcbase.cpp:1041): StateCrawl::TextKeyEvent
                if (key.Equals(LadderBeginKey, StringComparison.OrdinalIgnoreCase)) ladderBegun = true;
                else if (key.Equals(ClimbUpLandingKey, StringComparison.OrdinalIgnoreCase)) climbUpLanding = true;
                if (Mount == null) CastKey(key, e.Time, sequence);
            }
            bodyKeys.Told(i, e);
        }
        bodyKeys.Taken();
        if (!bodyKeys.EndedNow) return;
        // when the end was, counted from the play: the player starts a clip in the frame after the play or in the play's own
        double ago = gameTime - playedAt - (playedSpeed > 0 ? bodyKeys.EndTime / playedSpeed : 0);
        sequenceEndedAt = gameTime - Math.Clamp(ago, bodyKeys.EndAgo, bodyKeys.EndAgo + dt);
    }

    /// <summary>
    /// The keys that wait are told now and not first by the next step: in the original a frame's keys are told in that frame, so an
    /// input of the next one, such as a press that casts another skill, never comes before them. Without this the attack point of
    /// the frame before the press was lost with the cast it belongs to.
    /// </summary>
    public void TellWaitingKeys()
    {
        if (bodyKeys.Taking || !bodyKeys.Any && Mount is not { Keys: { Any: true, Taking: false } }) return;
        BodyTextKeys(0);
        keysTold = true;
    }

    bool keysTold;   // TellWaitingKeys ran since the last step

    /// <summary>StateSkill's part of a key (stateskill.cpp:778-1048): only the cast's own sequence has one. The live session's handler
    /// takes it whole (<see cref="SkillKey"/>), else the body's skill moves do.</summary>
    void CastKey(string key, double time, string sequence)
    {
        if (skillSequence == null || sequence != skillSequence) return;
        if (SkillKey != null) SkillKey(key, time);
        else SkillMoveKey(key);
    }

    /// <summary>The body's effect_ and ani_eff_ keys (PCBase::TextKeyEvent, pcbase.cpp:1009-1031), on the own PC with its
    /// object kind 1; set by the live session.</summary>
    public readonly Ms2.Net.Replay.PcEffectKeys EffectKeys = new();

    string mountKeyAnim;
    /// <summary>The own mount's effect_ / ani_eff_ keys, played on the mount with the own PC's kind (Ridee::vfunc_58,
    /// ridee.cpp:539-545); set by the live session.</summary>
    public readonly Ms2.Net.Replay.PcEffectKeys MountEffectKeys = new();

    /// <summary>
    /// The own ridee's PCBase::TextKeyEvent (pcbase.cpp:997-1031): Ridee (ridee.h:39) keeps it in its CallbackObject slot
    /// (vftable 0x142f5bb20 slot 4 = 0x14166bf40) and Unk_AnimTable::FUN_140996bc0 (animationcallbackmanager.cpp:121-173)
    /// registers every key of the mount's sequences with the ridee, so the mount sequence's "run*" / "walk*" keys play the
    /// ground's step effects (the ridee in a state, not class 0x6200028) and its effect keys play on the mount
    /// (<see cref="MountEffectKeys"/>). The ridee has no face, so no emo_ key. A cast while riding runs the mount's StateSkill, so its
    /// sequence is the mount's and its keys are too.
    /// </summary>
    void MountTextKeys()
    {
        var m = Mount;
        if (m?.Anim == null || string.IsNullOrEmpty(m.Current)) { mountKeyAnim = null; return; }
        if (mountKeyAnim != m.Current) { mountKeyAnim = m.Current; MountEffectKeys.Activated(m.Current); }
        if (!m.Keys.Any) return;
        int state = RideeStateIds.State;
        var keys = m.Keys.Take();
        for (int i = 0; i < keys.Length; i++)
        {
            ref readonly var e = ref keys[i];
            string key = e.Text, sequence = m.Keys.Of(i, e);
            if (Ms2.Net.Replay.GroundEffectGate.StepKey(key, state, ClassRidee)) StepKey?.Invoke(key);
            MountEffectKeys.Key(key, sequence);
            if (e.Target) CastKey(key, e.Time, sequence);
            if (Mount != m) return;   // a handler ended the ride
            m.Keys.Told(i, e);
        }
        m.Keys.Taken();
    }

    /// <summary>Ridee's class id (efd RTTI "Ridee", 0x06200045, ridee.h:1); not the class TextKeyEvent skips.</summary>
    const int ClassRidee = 0x6200045;
}
