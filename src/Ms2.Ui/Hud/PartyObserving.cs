using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>Another player the local player can watch: its field object id and name (PC::vfunc_77).</summary>
public sealed record ObservedPc(int ObjectId, string Name);

/// <summary>
/// The local player's spectate: MyPC m_pObserved with StartObserving (@0x14152a4a0, mypc.cpp:3678-3702) and StopObserving
/// (@0x14152a960, :3705-3729). The party window's camera icon starts it (UIPartyDialog onCameraClick, uipartydialog.cpp:651-662);
/// a second click on another member switches, the same StartObserving again. No packet is sent either way.
/// <para>What stops it (every StopObserving caller of the party spectate): Esc in the observe dialog (uiobservedialog.cpp:73),
/// the own revival (CSceneStateGame::OnRevival, scenestategame.cpp:7402) and the watched pc's ~PC (<see cref="PcDestroyed"/>).
/// The own death, the watched member's death, a leave or kick, the party's disband and a dungeon's clear or fail call none
/// of them, so the spectate goes on (a disband only clears the party's observed name, ClearParty partymanager.cpp:432).</para>
/// <para>With the PvP observer dialog (0x4e96) open, both reset the trigger camera (<see cref="ResetTriggerCamera"/>), and its
/// center button watches a team's camera (<see cref="ObserveCenter"/>, MyPC FUN_14152a640).</para>
/// <para>The stop also clears the guild battle dialog's (0x4ec4) observed name (<see cref="GuildBattleCleared"/>, mypc.cpp:3726).</para>
/// <para>STILL-OPEN: WorldService m_ae0 (FUN_141bdb5a0: 1 at the start, 0 at the stop, 2 for a team camera)
/// picks the distance the actor updaters measure from (GameObject::vfunc_54, MS2ActorUpdater::FUN_1414a85d0); the port has
/// no such distance step, so nothing reads it.</para>
/// </summary>
public sealed class PartyObserving
{
    /// <summary>The registered UIObserveDialog's fields (MyPCDialog&lt;UIObserveDialog&gt;(0x4e8a)).</summary>
    public readonly ObserveDialogState Dialog = new();

    /// <summary>CPartyManager, whose observed name (SetLeaderByName) swaps the members' camera icons.</summary>
    public PartyBook Party;

    /// <summary>CUIService::OpenDialog(0x4e8a) / CloseDialog(0x4e8a).</summary>
    public Action OpenDialog, CloseDialog;

    /// <summary>CameraMgr::SetTarget(target, snap): the watched pc with 0 (the camera eases over), or null for the own pc with 1
    /// (the camera snaps back).</summary>
    public Action<ObservedPc, bool> SetCameraTarget;

    /// <summary>CameraMgr::SetTarget(0, 0): the camera without a target, which holds where it is (CTargetCameraMode::vfunc_8
    /// stops at a null target).</summary>
    public Action ClearCameraTarget;

    /// <summary>CameraMgr::FUN_140a38d60 is not null: the camera has a target. Start and Stop give it one; the hidden check
    /// (<see cref="Tick"/>) takes it away and gives it back.</summary>
    public bool CameraHasTarget { get; private set; } = true;

    /// <summary>The damage effect (0x4e3c): false is FUN_141910660 (hidden, its listener off), true FUN_141910700 (shown again
    /// with the own hp).</summary>
    public Action<bool> DamageEffectShown;

    /// <summary>UIPvPObserverDialog (0x4e96) is open (MyPCDialog then FUN_141924630).</summary>
    public Func<bool> PvpObserverOpen;

    /// <summary>The trigger service's FUN_141863460(0): the trigger camera back to the player at once.</summary>
    public Action ResetTriggerCamera;

    /// <summary>UIObserveDialog (0x4e8a) is open (FUN_141924630).</summary>
    public Func<bool> DialogOpen;

    /// <summary>The trigger service's ClearCameraSteps then QueueCameraStep(team, 1): the team's trigger camera.</summary>
    public Action<int> QueueTeamCamera;

    /// <summary>UIPvPGuildTeamDialog (0x4ec4)::ClearObservedPlayer at the stop (mypc.cpp:3726): its observed name and buttons
    /// cleared.</summary>
    public Action GuildBattleCleared;

    /// <summary>m_pObserved: the watched pc, or null.</summary>
    public ObservedPc Observed { get; private set; }

    /// <summary>StartObserving: a null target or no dialog does nothing; the trigger camera reset while the PvP observer is open,
    /// the camera to the target, the damage effect hidden,
    /// the dialog opened, then (for a pc) its name to the dialog and the party, and the target kept.</summary>
    public void Start(ObservedPc target)
    {
        if (target == null) return;
        if (PvpObserverOpen?.Invoke() == true) ResetTriggerCamera?.Invoke();
        SetCameraTarget?.Invoke(target, false);
        CameraHasTarget = true;
        DamageEffectShown?.Invoke(false);
        OpenDialog?.Invoke();
        Dialog.SetPlayerName(target.Name);
        Party?.SetObservedMemberName(target.Name);
        Observed = target;
    }

    /// <summary>StopObserving: the target dropped, the camera back on the own pc (snapped), the damage effect shown, the
    /// dialog's name cleared and the dialog closed, the trigger camera reset while the PvP observer is open, the party's
    /// observed name cleared, the guild battle dialog's observed name cleared.</summary>
    public void Stop()
    {
        Observed = null;
        SetCameraTarget?.Invoke(null, true);
        CameraHasTarget = true;
        DamageEffectShown?.Invoke(true);
        Dialog.SetPlayerName("");
        CloseDialog?.Invoke();
        if (PvpObserverOpen?.Invoke() == true) ResetTriggerCamera?.Invoke();
        Party?.ClearObservedMemberName();
        GuildBattleCleared?.Invoke();
    }

    /// <summary>MyPC FUN_14152a640 (mypc.cpp:3861-3876), the PvP observer's center button: StopObserving, the damage effect
    /// hidden, the observe dialog opened when closed and set to the center camera, then the team's trigger camera.</summary>
    public void ObserveCenter(int team)
    {
        Stop();
        DamageEffectShown?.Invoke(false);
        if (DialogOpen?.Invoke() != true) OpenDialog?.Invoke();
        Dialog.SetCenterCamera(true);
        QueueTeamCamera?.Invoke(team);
    }

    /// <summary>~PC of another pc (pc.cpp:769-776), run with a local player: when the observe dialog's kept name is not empty
    /// and equals that pc's name (CString ==, case kept), StopObserving.</summary>
    public void PcDestroyed(string name)
    {
        if (Dialog.Name.Length > 0 && Dialog.Name == name) Stop();
    }

    /// <summary>MyPC's per-frame check while it watches (mypc.cpp:2982-2988): a watched pc that is hidden (PCBase::FUN_141674bc0,
    /// its buffs' hide, AdditionalCliList::IsHidden) takes the camera's target away, SetTarget(0, 0); once it is shown again the
    /// camera gets it back, SetTarget(watched, 0), without a snap. Nothing while nothing is watched.</summary>
    public void Tick(bool observedHidden)
    {
        if (Observed == null) return;
        if (observedHidden && CameraHasTarget)
        {
            ClearCameraTarget?.Invoke();
            CameraHasTarget = false;
        }
        else if (!observedHidden && !CameraHasTarget)
        {
            SetCameraTarget?.Invoke(Observed, false);
            CameraHasTarget = true;
        }
    }
}
