using Godot;
using Ms2.Formats.World;
using Ms2.Ui;

namespace Ms2Godot.Net;

/// <summary>
/// Another PC's face emotion: every PCBase has one (m_spD10, m_sp638, m_arrA30; <see cref="Ms2.Ui.FaceEmotion"/>). The PC's
/// update ticks it first (PCBase::vfunc_53, pcbase.cpp:3726-3733); the emo_ keys of the body's target sequence play on it
/// (PCBase::TextKeyEvent, :1032-1039); the states play and rest it through <see cref="IEmotionBody"/>; its rest face follows
/// the battle stance (PC::vfunc_66 from SetEmotion, pc.cpp:1235-1251, pcbase.cpp:1268-1273); and an emotion played with nA
/// set spawns its effect files on the PC (FUN_14166ef10, :3712-3720: m_unk_a50 is 1 from the PCBase ctor, :788, for every
/// PC but a portrait one, portraitpc.cpp:203) with the PC's object kind, 3 (PCBase::vfunc_58, :1092). The PC's teardown
/// clears them (:830). Another PC's frames wait for their textures (CTextureAnimation state 1), as an npc's do.
/// </summary>
public sealed partial class RemotePc
{
    /// <summary>The face emotion, null before the layer gives the PC one (a ridee has none).</summary>
    public FaceEmotion FaceEmotion { get; private set; }

    /// <summary>The effect host the face's effects go through (the layer's), null: none play.</summary>
    public (System.Func<string, int> Spawn, System.Action<int> Remove)? FaceEffects { get; set; }

    long FaceMs => (long)(gameTime * 1000);

    /// <summary>PCBase::FUN_14166f380 (pcbase.cpp:4247-4264) when a face model is on: the face of <paramref name="group"/>
    /// (PC::vfunc_69's face item), the rest face of the stance; a new face model keeps the effects the last one played for its
    /// next play to clear (m_arrA30 is the PC's).</summary>
    public void SetFace(FaceEmotion face, EmotionGroup group)
    {
        var before = FaceEmotion;
        FaceEmotion = face;
        if (face == null) return;
        face.EffectHost = FaceEffects;
        face.TakeEffects(before);
        face.SetBattle(BattleStance, FaceMs);
        face.SetGroup(group, FaceMs);
    }

    /// <summary>The trigger's Ui sub 9 on this PC (CTriggerService::FUN_1418641e0, triggerservice.cpp:1060-1067): a name turns the
    /// text keys off and plays it, an empty one rests the face (<see cref="FaceEmotion.Trigger"/>).</summary>
    public void TriggerFace(string name) => FaceEmotion?.Trigger(name, FaceMs);

    /// <summary>PCBase::FUN_14166f940 (pcbase.cpp:1574-1584), first in PCBase::vfunc_53.</summary>
    void TickFace() => FaceEmotion?.Tick(FaceMs);

    /// <summary>The emo_ branch of PCBase::TextKeyEvent for a key of the target sequence (<see cref="FaceEmotion.TextKey"/>).</summary>
    void FaceTextKey(string key) => FaceEmotion?.TextKey(key, FaceMs);

    /// <summary>~PCBase (pcbase.cpp:830): ClearEffects.</summary>
    void FreeFace() => FaceEmotion?.ClearEffects();
}
