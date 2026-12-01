using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>Another player the local player can watch: its field object id and name (PC::vfunc_77).</summary>
public sealed record ObservedPc(int ObjectId, string Name);

/// <summary>
/// The local player's spectate: MyPC m_pObserved with StartObserving (@0x14152a4a0, mypc.cpp:3678-3702) and StopObserving
/// (@0x14152a960, :3705-3729). The party window's camera icon starts it (UIPartyDialog onCameraClick, uipartydialog.cpp:651-662);
/// a second click on another member switches, the same StartObserving again. No packet is sent either way.
/// <para>STILL-OPEN: the PvP pieces are not ported: UIPvPObserverDialog 0x4e96's trigger reset (FUN_141863460(0)) in both,
/// and UIPvPGuildTeamDialog::ClearObservedPlayer at the stop. WorldService m_ae0 (FUN_141bdb5a0: 1 at the start, 0 at the stop)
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

    /// <summary>The damage effect (0x4e3c): false is FUN_141910660 (hidden, its listener off), true FUN_141910700 (shown again
    /// with the own hp).</summary>
    public Action<bool> DamageEffectShown;

    /// <summary>m_pObserved: the watched pc, or null.</summary>
    public ObservedPc Observed { get; private set; }

    /// <summary>StartObserving: a null target or no dialog does nothing; the camera to the target, the damage effect hidden,
    /// the dialog opened, then (for a pc) its name to the dialog and the party, and the target kept.</summary>
    public void Start(ObservedPc target)
    {
        if (target == null) return;
        SetCameraTarget?.Invoke(target, false);
        DamageEffectShown?.Invoke(false);
        OpenDialog?.Invoke();
        Dialog.SetPlayerName(target.Name);
        Party?.SetObservedMemberName(target.Name);
        Observed = target;
    }

    /// <summary>StopObserving: the target dropped, the camera back on the own pc (snapped), the damage effect shown, the
    /// dialog's name cleared and the dialog closed, the party's observed name cleared.</summary>
    public void Stop()
    {
        Observed = null;
        SetCameraTarget?.Invoke(null, true);
        DamageEffectShown?.Invoke(true);
        Dialog.SetPlayerName("");
        CloseDialog?.Invoke();
        Party?.ClearObservedMemberName();
    }
}
