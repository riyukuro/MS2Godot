using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The PvP observer dialog (UIPvPObserverDialog, 0x4e96, uipvpobserverdialog.cpp): Trigger type 0xf kinds 2 and 5
/// (CTriggerService::FUN_141862110, triggerservice.cpp:556-597) fill it with the two fighters and open it, or start its close
/// when a fighter id is 0. While open its vfunc_72 runs each frame over the session's field timer, and the fighters' hp
/// changes (PC::vfunc_74) reach its bars. Its watch buttons run the local player's spectate (<see cref="PartyObserving"/>).
/// The countdown's low-time effect (m_strCountdownEffect, the common resource's timeLimit) is CEffectService::FUN_1411a49c0 with
/// no owner and kind 0 (vfunc_72 @0x141a91400, uipvpobserverdialog.cpp:147-151), removed by FUN_1411a6060 at 0:00 and in vfunc_67
/// (:105, :143): the timer dialogs' kept field effect with no actor, its own instance.
/// While spectating, UIDamageText (0x4e32) enters observer mode (SetObserver / SetObservedId, uipvpobserverdialog.cpp:111-113, :329-331).
/// </summary>
public partial class HudScene
{
    PvPObserverDialogController pvpObserver;     // its C++ side, kept between opens as the client's dialog object
    /// <summary>The observer dialog 0x4e96 while it is up.</summary>
    public PvPObserverDialogController PvpObserver => pvpObserverMovie != null && pvpObserver is { IsClosed: false } o ? o : null;
    MovieDialog pvpObserverMovie;                // the movie, from open until OnEndClose
    Action unwatchPvpObserver;
    readonly TimeLimitEffect pvpObserverEffect = new();

    void WatchPvpObserver()
    {
        unwatchPvpObserver?.Invoke();
        unwatchPvpObserver = null;
        if (Net.LiveSession.Instance is not { } live) return;
        Action<Ms2.Net.Packets.TriggerDialogCommand> on = c => OnPvpObserver(live, c);
        Action<long, long, long> hp = (id, cur, max) => { if (pvpObserverMovie != null) pvpObserver?.SetFighterHp(id, cur, max); };
        live.PvpObserverReceived += on;
        live.FieldPvpHpChanged += hp;
        unwatchPvpObserver = () => { live.PvpObserverReceived -= on; live.FieldPvpHpChanged -= hp; };
    }

    /// <summary>FUN_141862110 kinds 2/5 after the timer is set: the match into the dialog, then OpenDialog(0x4e96); a fighter id
    /// of 0 runs StartClosingUI instead.</summary>
    void OnPvpObserver(Net.LiveSession live, Ms2.Net.Packets.TriggerDialogCommand c)
    {
        pvpObserver ??= NewPvpObserver(live);
        pvpObserver.Timer = live.FieldTimer;
        bool open = pvpObserver.OnTrigger(c);
        if (open && pvpObserverMovie == null)
        {
            pvpObserver.Unloaded += PvpObserverUnloaded;
            pvpObserverMovie = new MovieDialog(assets, pvpObserver, hudModel, ScreenMode.PixelSize(GetWindow()));
            uiRoot.AddChild(pvpObserverMovie);
        }
    }

    PvPObserverDialogController NewPvpObserver(Net.LiveSession live)
    {
        return new PvPObserverDialogController
        {
            OwnCharacterId = () => Net.LiveSession.Instance?.OwnFieldCharacterId,
            FindFighter = id => Net.LiveSession.Instance?.PvpObserverFighter(id),
            Timer = live.FieldTimer,
            ServerTick = () => Net.LiveSession.Instance?.ServerTick ?? 0,
            PlayEffect = pvpObserverEffect.Play,
            StopEffect = pvpObserverEffect.Stop,
            StartObserving = PvpObserveFighter,
            ObserveCenter = team => { WireObserving(); observing.ObserveCenter(team); },
            StopObserving = () => { WireObserving(); observing.Stop(); },
            DamageTextObserver = on => damageText?.SetObserver(on),
            DamageTextObservedId = id => damageText?.SetObservedId(id),
        };
    }

    /// <summary>The fighter's button: MyPC::StartObserving on the fighter's PC (FUN_141bd1530); the own PC is no target.</summary>
    void PvpObserveFighter(long characterId)
    {
        if (player == null || Net.LiveSession.Instance?.PcOfCharacter(characterId) is not { } target) return;
        WireObserving();
        observing.Start(target);
    }

    void PvpObserverUnloaded()
    {
        pvpObserver.Unloaded -= PvpObserverUnloaded;
        pvpObserverMovie?.Host.Unload();
        pvpObserverMovie?.QueueFree();
        pvpObserverMovie = null;
    }

    /// <summary>UIPvPObserverDialog::vfunc_72 while it is open.</summary>
    void PvpObserverTick()
    {
        if (pvpObserverMovie != null && pvpObserver is { IsClosed: false }) pvpObserver.Update();
    }

    /// <summary>Closes any open PvP observer dialog and clears UIDamageText observer mode on field exit or HUD teardown
    /// (UIPvPObserverDialog::vfunc_67, uipvpobserverdialog.cpp:108-115).</summary>
    void ResetPvpObserverForFieldExit()
    {
        if (pvpObserverMovie != null && pvpObserver is { IsClosed: false }) pvpObserver.Close();
        damageText?.SetObserver(false);
        damageText?.SetObservedId(0);
    }

    void PvpObserverUnwatch()
    {
        unwatchPvpObserver?.Invoke();
        unwatchPvpObserver = null;
        ResetPvpObserverForFieldExit();
    }
}
