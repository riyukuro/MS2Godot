#if MS2_TESTHOOKS
using System.Linq;

namespace Ms2Godot.Ui;

/// <summary>
/// The field timers' and event windows' state in one line, for the live harness ("timerstate"): the room timer (RoomTimerManager
/// and its dialog or gauge), the trigger timer (0x4e95), the massive event window (0x4e4c) and the screen mask (0x4e55).
/// </summary>
public partial class HudScene
{
    public string TimerStateText()
    {
        string Window(Ms2.Ui.UiController c, MovieDialog m) => c == null ? "none" : m == null ? "unloaded" : c.IsClosed ? "closed" : "open";
        var gaugeValue = timerGauge?.ShownValue is { } v ? $"{v.Cur}/{v.Max}" : "-";
        var laps = timerGauge == null ? 0 : timerGauge.Laps.Count();
        return $"room active={roomTimer?.IsActive ?? false} dialog={Window(timerDialog, timerDialogMovie)} time={timerDialog?.ShownTime ?? "-"} "
               + $"gauge={Window(timerGauge, timerGaugeMovie)} value={gaugeValue} laps={laps}; "
               + $"trigger={Window(triggerTimer, triggerTimerMovie)} time={triggerTimer?.ShownTime ?? "-"} align={triggerTimer?.Align ?? 0} "
               + $"offset={triggerTimer?.OffsetY ?? 0} effect={triggerTimer?.EffectRunning ?? false}; "
               + $"massive loaded={massiveEvent?.Loaded ?? false} shown={massiveEvent?.EntityShown ?? false} remain={massiveEvent?.Remaining ?? 0} "
               + $"stage={massiveEvent?.StageShown ?? false}; mask={(screenMask == null ? "none" : $"loaded={screenMask.Loaded} shown={screenMask.Host.Controller.EntityShown} bgMask={((Ms2.Ui.Hud.ScreenMaskController)screenMask.Host.Controller).BgMask}")}";
    }
}
#endif
