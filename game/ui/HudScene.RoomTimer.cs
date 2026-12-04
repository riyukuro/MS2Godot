using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The room timer (RoomTimerManager, roomtimermanager.cpp) and its windows, the timer dialog (UITimerDialog, 0x4e3a,
/// uitimerdialog.cpp, type 1) and the gauge (UITimerGaugeDialog, 0x4f61, uitimergaugedialog.cpp, type 2, with its lap icons):
/// the RoomTimer packet drives it, the game scene's open list shows an active timer again (CUIService, uiservice.cpp:746),
/// and a field move resets it with the field timer (WorldService::FUN_141bbc1d0, worldservice_1.cpp:3373-3376).
/// The low-time effect (the common resource's timeLimit, UI/Eff_TimeLimit.xml, one soundEvent part) is the client's
/// CEffectService::FUN_1411a49c0 with no owner and the system's kind 0 (UITimerDialog::vfunc_72 @0x141b26780): kept as a
/// field effect with no actor (<see cref="Net.LiveSession.SpawnKeptEffectAt"/>) and stopped by StopEffect (FUN_1411a6060).
/// </summary>
public partial class HudScene
{
    RoomTimerManager roomTimer;            // the client's singleton, kept across relayouts and field moves
    TimerDialogController timerDialog;     // its type 1 window, kept between opens
    MovieDialog timerDialogMovie;
    TimerGaugeDialogController timerGauge; // its type 2 window, kept between opens
    MovieDialog timerGaugeMovie;
    Action unwatchRoomTimer;
    readonly TimeLimitEffect roomTimerEffect = new();

    /// <summary>A timer dialog's low-time effect: FUN_1411a49c0 with no owner, kind 0, kept as a field effect with no actor, and
    /// FUN_1411a6060 of it only in the field it was kept in. Each field's effect layer numbers its kept effects from 1, so a
    /// handle of a field already left would stop another effect of the new field (the glide and swim dash effects' rule).</summary>
    sealed class TimeLimitEffect
    {
        object scope;

        public int Play(string name)
        {
            var live = Net.LiveSession.Instance;
            scope = live?.KeptEffectScope;
            return live?.SpawnKeptEffectAt(name, System.Numerics.Vector3.Zero) ?? 0;
        }

        public void Stop(int id)
        {
            var live = Net.LiveSession.Instance;
            if (live != null && ReferenceEquals(scope, live.KeptEffectScope)) live.StopKeptEffect(id);
        }
    }

    void RoomTimerPane()
    {
        if (roomTimer == null)
        {
            timerDialog = new TimerDialogController
            {
                ServerTick = () => Net.LiveSession.Instance?.ServerTick ?? 0,
                NowMs = () => (uint)Time.GetTicksMsec(),
                PlayEffect = roomTimerEffect.Play,
                StopEffectOf = roomTimerEffect.Stop,
                OpenRequested = OpenTimerDialog,
            };
            timerDialog.Unloaded += TimerDialogUnloaded;
            timerGauge = new TimerGaugeDialogController
            {
                ServerTick = () => Net.LiveSession.Instance?.ServerTick ?? 0,
                NowMs = () => (uint)Time.GetTicksMsec(),
                OpenRequested = OpenTimerGauge,
            };
            timerGauge.Unloaded += TimerGaugeUnloaded;
            roomTimer = new RoomTimerManager
            {
                GetTimer = RoomTimerManager.Windows(timerDialog, timerGauge),
                Common = id => hudModel?.Tables.Common(id) ?? "",
                Notice = (text, type) => ChatLog.ShowSystemNotice?.Invoke(text, type, true),
                Unapplied = m => NotApplied.Print($"live: RoomTimer command {m.Command} type {m.Type} read, not applied (no window of that type)"),
            };
        }
        unwatchRoomTimer?.Invoke();
        unwatchRoomTimer = null;
        if (Net.LiveSession.Instance is { } live)
        {
            Action<Ms2.Net.Packets.RoomTimerMessage> on = roomTimer.Dispatch;
            live.RoomTimerReceived += on;
            unwatchRoomTimer = () => live.RoomTimerReceived -= on;
        }
        roomTimer.Show();
    }

    /// <summary>FUN_141924680 on 0x4e3a: its movie loaded when it is not.</summary>
    void OpenTimerDialog()
    {
        if (timerDialogMovie != null) return;
        timerDialogMovie = new MovieDialog(assets, timerDialog, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(timerDialogMovie);
    }

    void TimerDialogUnloaded()
    {
        timerDialogMovie?.Host.Unload();
        timerDialogMovie?.QueueFree();
        timerDialogMovie = null;
    }

    /// <summary>FUN_141924680 on 0x4f61: its movie loaded when it is not.</summary>
    void OpenTimerGauge()
    {
        if (timerGaugeMovie != null) return;
        timerGaugeMovie = new MovieDialog(assets, timerGauge, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"timer gauge: open load={timerGaugeMovie.Loaded}");
        uiRoot.AddChild(timerGaugeMovie);
    }

    void TimerGaugeUnloaded()
    {
        timerGaugeMovie?.Host.Unload();
        timerGaugeMovie?.QueueFree();
        timerGaugeMovie = null;
    }

    /// <summary>UITimerDialog::vfunc_72 and UITimerGaugeDialog::vfunc_72 while they are open.</summary>
    void RoomTimerTick()
    {
        if (timerDialogMovie != null && timerDialog is { IsClosed: false }) timerDialog.Update();
        if (timerGaugeMovie != null && timerGauge is { IsClosed: false }) timerGauge.Update();
    }

    /// <summary>WorldService::FUN_141bbc1d0's map change: RoomTimerManager::Reset and the field timer (m_800-m_808) cleared.</summary>
    void RoomTimerMapChange()
    {
        roomTimer?.Reset();
        Net.LiveSession.Instance?.FieldTimer.Set(0, 0, 0);
    }

    void RoomTimerUnwatch()
    {
        unwatchRoomTimer?.Invoke();
        unwatchRoomTimer = null;
    }
}
