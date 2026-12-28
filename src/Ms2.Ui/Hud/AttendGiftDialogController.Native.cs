using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The attendance in the window drawn by the engine, and what holds in either window: one press asks once, a day that begins while
/// the window is open shows, and the window's other form shows the same event.</summary>
public sealed partial class AttendGiftDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the days.</summary>
    public AttendGiftView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.EventPicked = SelectEventByIndex;
            value.DetailAsked = OnDetail;
            value.PayAsked = OnPay;
            value.UseAsked = SendSelectedEventRequest;
            value.PreviewAsked = PreviewDay;
            value.DayTip = i => state.Selected is { } e && (uint)i < (uint)e.Gifts.Count ? Tooltip(e.Gifts[i].ItemId, e.Gifts[i].Rank) : null;
        }
    }
    AttendGiftView native;

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }

    // what ItemSlot.BuildById shows of a gift: the item and how many; the tooltip is the one of Tooltip
    const int GiftIcon = 0x11, GiftTip = 8;

    void FillNative()
    {
        Native.Model = Model;
        FillNativeEvents();
        FillNativeDays();
        FillNativePay();
        FillNativeUse();
    }

    void FillNativeEvents()
    {
        IReadOnlyList<AttendGiftEvent> events = ShownEvents;
        int n = Math.Min(ButtonCount, events.Count), chosen = -1;
        var names = new string[n];
        for (int i = 0; i < n; i++)
        {
            names[i] = EventLabel(events[i]);
            if (ReferenceEquals(events[i], state.Selected)) chosen = i;
        }
        Native.SetEvents(names, chosen, state.Requested != null);
    }

    void FillNativeDays()
    {
        if (state.Selected is not { } e) return;
        var (day, checkedIn) = DayOf(e);
        var days = new AttendDay[Math.Min(SlotCount, e.Gifts.Count)];
        for (int i = 0; i < days.Length; i++)
        {
            var gift = e.Gifts[i];
            var item = Item.Create(Model.Tables.Items, gift.ItemId, gift.Rank);
            item?.SetCountClamped(gift.Count);
            bool past = i + 1 < day, now = i + 1 == day;
            days[i] = new(item == null ? null : new ItemInfoSlot("AttendGift." + (i + 1), item, 0, GiftIcon, GiftTip), gift.Count, past, now, past || now && checkedIn);
        }
        Native.SetDays(days, PeriodText(e), !string.IsNullOrEmpty(e.Description));
    }

    void FillNativePay() => Native.SetPay(state.Selected is { } e && PayKey(e) is { } key ? Model.Tables.Common(key) ?? "" : null, !asked.Out(PayAsk));

    void FillNativeUse()
    {
        if (state.Selected is not { UsePoints: false } e) { Native.SetUse(null, false); return; }
        uint points = (uint)state.UsablePoints(e);
        Native.SetUse(Common("s_attendGift_usePoint_button", points), points > 0 && !asked.Out(UseAsk));
    }

    void PreviewDay(int day)
    {
        if (!ActionKeyDown(PreviewAction) || state.Selected is not { } e || (uint)day >= (uint)e.Gifts.Count) return;
        if (Item.Create(Model.Tables.Items, e.Gifts[day].ItemId, e.Gifts[day].Rank) is { } item && IsPreviewHudOn()) PreviewItem(item);
    }

    // ---- the window in its other form

    bool keeps;
    /// <summary>The window is about to be made anew while it is open: it shows the same event again, and the server is not told of a second opening.</summary>
    public void Keep() => keeps = true;

    void OnUnloaded()
    {
        if (keeps) return;
        DropQuestion();
        asked.Clear();
        state.Unload();
    }

    // ---- a new day

    long day;
    /// <summary>Each frame of an open window: at the server's midnight today's gift is another one, also when no packet says so.</summary>
    public void Tick()
    {
        if (!Loaded || IsClosed) return;
        if (asked.Any)
        {
            asked.Expire();
            if (!asked.Any) RefreshAll();
        }
        if (state.Today != day) RefreshAll();
    }

    // ---- one press, one request

    const int PayAsk = 1, UseAsk = 2;
    /// <summary>The early participation and the use of points that are not answered yet.</summary>
    readonly OnceEach asked = new();
    /// <summary>The clock of <see cref="asked"/> (tests).</summary>
    public Func<long> Clock { set => asked.Now = value; }
    /// <summary>The question that is open, and the event it is about; only its first answer counts.</summary>
    MessageBoxData question;
    AttendGiftEvent askedFor;
    /// <summary>Whether a question is still to be answered: a map change drops the boxes that wait behind another one unanswered.</summary>
    public Func<MessageBoxData, bool> QuestionStands = MessageBoxQueue.Contains;

    bool Asking
    {
        get
        {
            if (question != null && !QuestionStands(question)) question = null;
            return question != null;
        }
    }

    /// <summary>The question goes with the window, and with the event it is about.</summary>
    void DropQuestion()
    {
        if (question is not { } box) return;
        (question, askedFor) = (null, null);
        MessageBoxQueue.Withdraw(box);
    }

    /// <summary>The server answered: the buttons can be pressed again.</summary>
    void OnAnswered() => asked.Clear();
}
