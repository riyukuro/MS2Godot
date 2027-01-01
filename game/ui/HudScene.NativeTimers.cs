using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The three timers (the room's clock and bar, a trigger's clock) as the engine draws them, and what a phone has at the middle
/// of the upper edge: the lobby's title, the timers, the storm's bar, the announcement and the notice lines, one below the other.</summary>
public partial class HudScene
{
    PartView<TimerDialogController, NativeTimer> clockView;
    PartView<TriggerTimerDialogController, NativeTimer> triggerClockView;
    PartView<TimerGaugeDialogController, NativeTimerGauge> gaugeView;

    /// <summary>From the upper edge down.</summary>
    enum PhoneTop { Lobby, Clock, Trigger, Gauge, Storm, Flag, Prize, Notices }
    readonly float[] phoneTops = new float[(int)PhoneTop.Notices];
    readonly Rect2[] phoneTimers = new Rect2[(int)PhoneTop.Notices];

    /// <summary>Where a timer stands on a phone's screen, empty without it.</summary>
    Rect2 PhoneTimerBox(PhoneTop part) => part switch
    {
        PhoneTop.Clock when timerDialogMovie != null => phoneTimers[(int)part],
        PhoneTop.Trigger when triggerTimerMovie != null => phoneTimers[(int)part],
        PhoneTop.Gauge when timerGaugeMovie != null => phoneTimers[(int)part],
        PhoneTop.Storm when stormBarMovie != null => phoneTimers[(int)part],
        PhoneTop.Flag when TeamFlagGauge is { Shown: true } => phoneTimers[(int)part],
        PhoneTop.Prize when prizeMoneyMovie != null => phoneTimers[(int)part],
        _ => default,
    };

    /// <summary>The lowest pixel of what a phone has at the upper edge before this part, 0 for nothing.</summary>
    float PhoneTopsAbove(PhoneTop part)
    {
        float low = DungeonLobbyOpen ? phoneLobbyBottom : 0f;
        if (part > PhoneTop.Clock && timerDialogMovie != null) low = Mathf.Max(low, phoneTops[(int)PhoneTop.Clock]);
        if (part > PhoneTop.Trigger && triggerTimerMovie != null) low = Mathf.Max(low, phoneTops[(int)PhoneTop.Trigger]);
        if (part > PhoneTop.Gauge && timerGaugeMovie != null) low = Mathf.Max(low, phoneTops[(int)PhoneTop.Gauge]);
        if (part > PhoneTop.Storm && stormBarMovie != null) low = Mathf.Max(low, phoneTops[(int)PhoneTop.Storm]);
        if (part > PhoneTop.Flag && TeamFlagGauge is { Shown: true }) low = Mathf.Max(low, phoneTops[(int)PhoneTop.Flag]);
        if (part > PhoneTop.Prize && prizeMoneyMovie != null) low = Mathf.Max(low, phoneTops[(int)PhoneTop.Prize]);
        return low;
    }

    /// <summary>Per frame, before a timer is drawn: a phone has it below what stands above it, a PC where the client puts it.</summary>
    void TickPhoneTimer(PhoneTop part, MovieDialog m, UiController c, in RectD room)
    {
        phoneTops[(int)part] = 0f;
        phoneTimers[(int)part] = default;
        if (m is not { Released: false } || c?.PartHost?.Entity is not { } at) return;
        bool phone = PhoneWindows.Form == WindowForm.Phone;
        NativeDraggedPart dragged = c switch
        {
            TimerDialogController t => t.Clock,
            TriggerTimerDialogController t => t.Clock,
            PrizeMoneyDialogController p => p.Panel,
            _ => null,
        };
        if (dragged != null) dragged.Fixed = phone;
        if (!phone)
        {
            m.FitTo(null);
            return;
        }
        var own = new RectD(at.x + room.X * at.scaleX, at.y + room.Y * at.scaleY, room.W * at.scaleX, room.H * at.scaleY);
        var (place, bottom) = PhoneTopPart.Whole(NoticeRoomNow(m, 1, PhoneTopsAbove(part), out _), own);
        m.FitTo(place);
        phoneTops[(int)part] = bottom;
        var lies = place.Of(new FitBox((float)own.X, (float)own.Y, (float)own.W, (float)own.H));
        phoneTimers[(int)part] = new Rect2(lies.X, lies.Y, lies.W, lies.H);
    }

    PartView<TimerDialogController, NativeTimer> ClockView => clockView ??= new()
    {
        Hud = this, Model = () => hudModel, Art = new(Native.TimerCanvas.Room.Movie, static p => Native.TimerCanvas.Ask(p, Native.TimerCanvas.Room)),
        Host = static c => NativeTimer.NewHost(c, NativeTimer.RoomFace), Part = static c => c.Clock,
        Ticked = () => TickPhoneTimer(PhoneTop.Clock, timerDialogMovie, timerDialog, NativeTimer.RoomFace),
        Draws = (part, art, image, missing) => new Native.TimerCanvas(part, Native.TimerCanvas.Room, assets, art, image, missing),
        Open = () => (timerDialog, timerDialogMovie), Keep = m => timerDialogMovie = m,
    };

    PartView<TriggerTimerDialogController, NativeTimer> TriggerClockView => triggerClockView ??= new()
    {
        Hud = this, Model = () => hudModel, Art = new(Native.TimerCanvas.Trigger.Movie, static p => Native.TimerCanvas.Ask(p, Native.TimerCanvas.Trigger)),
        Host = static c => NativeTimer.NewHost(c, NativeTimer.TriggerFace), Part = static c => c.Clock,
        Ticked = () => TickPhoneTimer(PhoneTop.Trigger, triggerTimerMovie, triggerTimer, NativeTimer.TriggerFace),
        Draws = (part, art, image, missing) => new Native.TimerCanvas(part, Native.TimerCanvas.Trigger, assets, art, image, missing),
        Open = () => (triggerTimer, triggerTimerMovie), Keep = m => triggerTimerMovie = m,
    };

    PartView<TimerGaugeDialogController, NativeTimerGauge> GaugeView => gaugeView ??= new()
    {
        Hud = this, Model = () => hudModel, Art = new(Native.TimerGaugeCanvas.Movie, Native.TimerGaugeCanvas.Ask),
        Host = NativeTimerGauge.NewHost, Part = static c => c.Bar,
        Ticked = () => TickPhoneTimer(PhoneTop.Gauge, timerGaugeMovie, timerGauge, NativeTimerGauge.Room),
        Draws = (part, art, image, missing) => new Native.TimerGaugeCanvas(part, assets, art, image, missing),
        Open = () => (timerGauge, timerGaugeMovie), Keep = m => timerGaugeMovie = m,
    };
}
