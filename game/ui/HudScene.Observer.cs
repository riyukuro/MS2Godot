using System;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The local player's StateObserver (state 0x3f, client/ms2/stateobserver.cpp) and Mushtopia spectating
/// (CSceneStateGame::OnSpectateMushtopia mode 1, scenestategame.cpp:8719-8739). Drives <see cref="StateObserverController"/>
/// on top of <see cref="Player.EnterObserver"/> with zero per-frame allocations and guarantees full restoration of player
/// state, body/shadow visibility, action keys, damage effect, main player info, quest guide, and game menu on every exit
/// path (server state change, death/revival, field move, or relogin).
/// </summary>
public partial class HudScene
{
    readonly StateObserverController stateObserver = new();
    bool observerActionKeysDisabled;
    Action unwatchStateObserver;
    Player observerBoundPlayer;

    /// <summary>The StateObserver (0x3f) controller, for checks.</summary>
    public StateObserverController StateObserver => stateObserver;

    void WatchStateObserver()
    {
        UnwatchStateObserver();
        WireStateObserverCallbacks();
        if (Net.LiveSession.Instance is not { } live) return;
        Action<SpectateMushtopiaMessage> onSpectate = OnSpectateMushtopia;
        live.SpectateMushtopiaReceived += onSpectate;
        unwatchStateObserver = () =>
        {
            live.SpectateMushtopiaReceived -= onSpectate;
            ExitStateObserverCleanly();
        };
    }

    void UnwatchStateObserver()
    {
        unwatchStateObserver?.Invoke();
        unwatchStateObserver = null;
        UnbindObserverPlayer();
    }

    void WireStateObserverCallbacks()
    {
        stateObserver.NowMs = () => (uint)Time.GetTicksMsec();
        stateObserver.FillProxies = list => Net.LiveSession.Instance?.FillObservableProxies(list);
        stateObserver.FindLivePcPosition = id => Net.LiveSession.Instance?.PcClientPositionOfCharacter(id);
        stateObserver.FindLivePcObjectId = id => Net.LiveSession.Instance?.FieldObjectOfCharacter(id) ?? 0;
        stateObserver.GetOwnerPosition = () =>
        {
            if (player == null || !IsInstanceValid(player)) return System.Numerics.Vector3.Zero;
            var g = player.GlobalPosition;
            return new System.Numerics.Vector3(g.X, -g.Z, g.Y);
        };
        stateObserver.SetOwnerPosition = pos =>
        {
            if (player != null && IsInstanceValid(player)) player.SetObserverClientPosition(pos);
        };
        stateObserver.HideBody = hide =>
        {
            if (player != null && IsInstanceValid(player)) player.ShowBody(!hide);
        };
        stateObserver.SetShadow = on =>
        {
            if (player != null && IsInstanceValid(player)) FieldShadows.SetShadowEnabled(player, on);
        };
        stateObserver.HideNameplate = () =>
        {
            // UIHudEntity::Entity::FUN_140f48dc0(0) (stateobserver.cpp:285): own name tag follows ClientStateId == 0x3f / HidesNameTag
        };
        stateObserver.CloseAllDialogs = CloseAllDialogs;
        stateObserver.SetActionKeyEnabled = enabled => observerActionKeysDisabled = !enabled;
        stateObserver.SetDamageEffectShown = ObserveDamageEffect;
        stateObserver.SetMainPlayerInfoShown = show => playerInfo?.SetHideReason(StateObserverController.MainPlayerInfoHideMask, show);
        stateObserver.SetQuestGuideVisible = show =>
        {
            if (questGuide != null && IsInstanceValid(questGuide)) questGuide.Visible = show;
        };
        stateObserver.SetGameMenuVisible = show =>
        {
            if (gameMenuMovie != null && IsInstanceValid(gameMenuMovie)) gameMenuMovie.Visible = show;
        };
        stateObserver.FlushSync = () =>
        {
            if (player != null && IsInstanceValid(player)) player.FlushStateSync();
        };
        stateObserver.Send = p =>
        {
            if (p is SpectateMushtopiaRequest req && player != null && IsInstanceValid(player))
                player.SetObserverTarget(req.TargetId);
            Net.LiveSession.Instance?.SendMinigame(p);
        };
        stateObserver.TriggerCamera = (camId, _) => (field ?? FindField(this))?.Triggers?.QueueCameraStep(camId, true);
    }

    void BindObserverPlayer()
    {
        if (player == observerBoundPlayer) return;
        UnbindObserverPlayer();
        if (player == null || !IsInstanceValid(player)) return;
        observerBoundPlayer = player;
        observerBoundPlayer.ObserverExited += OnPlayerObserverExited;
    }

    void UnbindObserverPlayer()
    {
        if (observerBoundPlayer != null && IsInstanceValid(observerBoundPlayer))
            observerBoundPlayer.ObserverExited -= OnPlayerObserverExited;
        observerBoundPlayer = null;
    }

    void OnPlayerObserverExited(int nextState) => stateObserver.Leave(nextState);

    /// <summary>CSceneStateGame::OnSpectateMushtopia (@0x14173d180, scenestategame.cpp:8719-8739): mode 1 enters state 0x3f with TargetId.</summary>
    void OnSpectateMushtopia(SpectateMushtopiaMessage m)
    {
        if (m.Mode != SpectateMushtopiaMessage.Watch) return;
        if (player == null || !IsInstanceValid(player)) return;
        BindObserverPlayer();
        player.EnterObserver(m.TargetId);
        stateObserver.Enter(m.TargetId);
        if (Net.LiveSession.LiveCheck) GD.Print($"live: state observer entered target {m.TargetId}");
    }

    /// <summary>StateObserver::vfunc_3 each frame while active: 0 B allocation when idle or active.</summary>
    void TickStateObserver()
    {
        if (!stateObserver.Active) return;
        if (player == null || !IsInstanceValid(player)) { ExitStateObserverCleanly(); return; }
        BindObserverPlayer();
        stateObserver.Tick(player.BodyVisible);
    }

    /// <summary>StateObserver::vfunc_8 (@0x140ac3ff0, stateobserver.cpp:319-323): releasing Space cycles to the next observable player.</summary>
    bool HandleStateObserverKey(InputEventKey k)
    {
        if (!stateObserver.Active || k.Echo) return false;
        if (k.Keycode != Key.Space) return false;
        if (!k.Pressed) stateObserver.ObserveNext();
        return true;
    }

    /// <summary>Guaranteed cleanup on field change, HUD exit, or relogin: leaves observer state and restores HUD/player cleanly.</summary>
    void ExitStateObserverCleanly()
    {
        if (player != null && IsInstanceValid(player) && player.State == Player.MoveState.Observer)
            player.LeaveObserver();
        stateObserver.ForceLeave();
        observerActionKeysDisabled = false;
        UnbindObserverPlayer();
    }
}
