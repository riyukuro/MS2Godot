using System;
using Godot;
using Ms2.Ui;

namespace Ms2Godot;

/// <summary>
/// The local player's StateNurturing (PC state 0x40, client/ms2/statenurturing.cpp:162-420):
/// plays Gift/Feed/Play animation (looped on EndOfSequence), starts the casting bar 0x4e72, puts the nearest nest pet
/// into StateInterActionSpawnObject (0x19) with the sub, sends FunctionCube mode 4 on enter and mode 5 on casting
/// completion, cancels on movement (vfunc_8 -> Walk), hit (vfunc_7 -> vfunc_5), death, field change or relogin, and
/// always cancels the casting bar and returns the pet to idle (0xa2) on exit.
/// </summary>
public partial class Player
{
    public readonly NurturingState Nurturing = new();

    /// <summary>Raised on entering StateNurturing (vfunc_4): starts casting bar, sets pet interaction state, sends mode 4.</summary>
    public event Action<int> NurturingEntered;
    /// <summary>Raised when casting completes (vfunc_3 m_n48 != 0): cancels bar and sends mode 5 before returning to Idle.</summary>
    public event Action NurturingCompleted;
    /// <summary>Raised on any exit from StateNurturing (vfunc_5): cancels bar and restores target pet to Idle (0xa2).</summary>
    public event Action NurturingExited;

    /// <summary>CNurturingCubeObject::vfunc_8 (@0x14122bc30): enters StateNurturing (0x40) with sub 0xa5/0xa6/0xa7.</summary>
    public bool EnterNurturing(int sub)
    {
        if (DeadFlag || RideeRefuses(NurturingState.StateId)) return false;
        if (State == MoveState.Nurturing) return false;
        CancelSkillSequence();
        StopInteractAnim();
        HeldStateEntered?.Invoke(HeldItemState.Nurturing);       // StateNurturing::vfunc_4 (statenurturing.cpp:176-179)
        Enter(MoveState.Nurturing);
        PlayEmotion(NurturingState.ActionAnimation(sub), false);
        NurturingEntered?.Invoke(sub);
        if (Net.LiveSession.LiveCheck) GD.Print($"nurturing: enter sub 0x{sub:x} anim {NurturingState.ActionAnimation(sub)}");
        return true;
    }

    /// <summary>Leaves StateNurturing to Idle (vfunc_59(1, 0, 0, 0)).</summary>
    public void LeaveNurturing()
    {
        if (State == MoveState.Nurturing) Enter(MoveState.Idle);
    }

    /// <summary>StateNurturing::vfunc_5 (@0x140ac0f80): cancels casting bar and returns the target pet to Idle (0xa2).</summary>
    void NurturingExit()
    {
        NurturingExited?.Invoke();
    }

    /// <summary>
    /// StateNurturing::vfunc_3 (@0x140ac10c0), vfunc_8 (@0x140ac11c0), and EndOfSequence (@0x140ac12c0):
    /// zero velocity; on casting finished, raises NurturingCompleted and enters Idle; on move input, enters Walk;
    /// replays the action animation when the sequence ends.
    /// </summary>
    void NurturingUpdate(bool hasInput, float dt)
    {
        kVel = Vector3.Zero;
        if (Nurturing.CastFinished)
        {
            NurturingCompleted?.Invoke();
            Enter(MoveState.Idle);
            return;
        }
        if (hasInput)
        {
            Enter(MoveState.Walk);
            return;
        }
        string anim = NurturingState.ActionAnimation(Nurturing.Sub);
        if (EmotionSequenceEnded(dt)) PlayEmotion(anim, true);
    }
}
