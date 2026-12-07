using System;
using Godot;

namespace Ms2Godot;

/// <summary>
/// The local player's observer state (StateObserver, state 0x3f, client/ms2/stateobserver.cpp:256-565): entered from
/// CSceneStateGame::OnSpectateMushtopia mode 1 (scenestategame.cpp:8733), allowed even while dead (PC::vfunc_124,
/// pc.cpp:1202). Hides the body (vfunc_23(1)) and shadow (vfunc_31(false)), suspends movement/gravity/skill input, and
/// restores the body and shadow cleanly on any exit to a non-0x3f state.
/// </summary>
public partial class Player
{
    /// <summary>StateObserver m_spObserve->m_nTarget: the observed player's character id while in <see cref="MoveState.Observer"/>.</summary>
    public long ObserverTargetId { get; private set; }

    /// <summary>Raised from StateObserver::vfunc_5 when leaving <see cref="MoveState.Observer"/> to another state (passing the next state id).</summary>
    public event Action<int> ObserverExited;

    /// <summary>Whether the character body visual is currently visible (for StateObserver::vfunc_3's FUN_14123c660 check).</summary>
    public bool BodyVisible => Visual is { Visible: true };

    /// <summary>
    /// Enters StateObserver (0x3f) with <paramref name="targetId"/> (OnSpectateMushtopia mode 1, scenestategame.cpp:8733).
    /// Allowed even while <see cref="DeadFlag"/> is set (PC::vfunc_124, pc.cpp:1202). Re-entering with a new target updates
    /// <see cref="ObserverTargetId"/> without triggering <see cref="ObserverExited"/>.
    /// </summary>
    public void EnterObserver(long targetId)
    {
        ObserverTargetId = targetId;
        if (State == MoveState.Observer)
        {
            SetBodyShown(false);
            FieldShadows.SetShadowEnabled(this, false);
            return;
        }
        CancelSkillSequence();
        StopInteractAnim();
        kVel = Vector3.Zero;
        Velocity = Vector3.Zero;
        jumping = false;
        fallStartY = float.NaN;
        airTime = 0;
        fallTimerRunning = false;
        Enter(MoveState.Observer);
        SetBodyShown(false);
        FieldShadows.SetShadowEnabled(this, false);
    }

    /// <summary>Updates <see cref="ObserverTargetId"/> when the observer switches targets (FUN_140ac4c90, stateobserver.cpp:517).</summary>
    public void SetObserverTarget(long targetId) => ObserverTargetId = targetId;

    /// <summary>StateObserver::vfunc_3's position follow (FUN_140ac48e0, stateobserver.cpp:475, :482): moves owner in client space (z up).</summary>
    public void SetObserverClientPosition(System.Numerics.Vector3 clientPos)
    {
        if (State != MoveState.Observer) return;
        GlobalPosition = new Vector3(clientPos.X, clientPos.Z, -clientPos.Y);
        kVel = Vector3.Zero;
        Velocity = Vector3.Zero;
    }

    /// <summary>Leaves StateObserver back to Idle (or Dead if DeadFlag is still set) when no other state already replaced it.</summary>
    public void LeaveObserver()
    {
        if (State != MoveState.Observer) return;
        Enter(DeadFlag ? MoveState.Dead : MoveState.Idle);
    }

    /// <summary>StateObserver::vfunc_5 (@0x140ac3ed0, stateobserver.cpp:293-301): called from <see cref="Enter"/> on exit to any state != 0x3f.</summary>
    void ObserverExit(MoveState next)
    {
        ObserverTargetId = 0;
        fallStartY = float.NaN;
        airTime = 0;
        fallTimerRunning = false;
        var vis = Ms2.Ui.Hud.StateObserverController.ComputeExitVisibility(
            StateId(next), DeadFlag, hideReasons != 0,
            HasHideReason(Net.RemoteLayer.BuffHideReason), Mount != null, DeadReviveInPlace);
        SetBodyShown(vis.BodyShown);
        FieldShadows.SetShadowEnabled(this, vis.ShadowEnabled);
        FieldShadows.SetShadowVisible(this, vis.ShadowVisible);
        ObserverExited?.Invoke(StateId(next));
    }

    /// <summary>StateObserver::vfunc_3 on the body: keeps velocity zeroed; position is driven by StateObserverController.</summary>
    void ObserverUpdate()
    {
        kVel = Vector3.Zero;
        Velocity = Vector3.Zero;
    }
}
