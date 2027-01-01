using Ms2.Avm2;
using Ms2.Net;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The booking of a wedding hall drawn by the engine: the same pages, rules and requests as the movie.</summary>
public sealed partial class WeddingHallReservationDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the booking.</summary>
    public WeddingBookingView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.TabAsked = SelectTab;
            value.LeftAsked = ButtonLeft;
            value.RightAsked = () => { ButtonRight(); UpdateTabEnable(); };
            value.HallAsked = SelectHall;
            value.DayAsked = by => { scheduleDate += by * 86400L; RefreshSchedule(); };
            value.HourAsked = hour => { SelectTime(hour); RefreshSchedule(); };
            value.PublicAsked = on => { Night = schedulePublic = on; RefreshSchedule(); };
        }
    }
    WeddingBookingView native;

    static WeddingBookingPage PageOf(string page) => page switch
    {
        PageSchedule => WeddingBookingPage.Day,
        PageConfirm => WeddingBookingPage.Confirm,
        PageChange => WeddingBookingPage.Change,
        PageCancel => WeddingBookingPage.Cancel,
        _ => WeddingBookingPage.Halls,
    };

    /// <summary>The select page: the kept hall is picked or, with none kept, the first that can be booked.</summary>
    void ShowHalls()
    {
        bool night = PageNight;
        int floor = Mode == ModeChange ? TicketGrade() : 0;
        var rows = new List<WeddingHallRow>();
        int picked = 0;
        foreach (var (id, hall) in Halls.HallsOf(Package))
        {
            bool enabled = hall.Grade >= floor;
            rows.Add(new WeddingHallRow(id, HallName(night ? hall.NightFieldId : hall.FieldId), enabled));
            if (Hall != 0 ? id == Hall : enabled && picked == 0) picked = id;
        }
        Native.ShowHalls(rows);
        if (picked != 0) SelectHall(picked);
    }

    void ShowHall(int id, WeddingHallTable.Hall h)
    {
        binder?.Clear();
        binder ??= new ItemSlotBinder(Model, "UIWeddingHallReservationPageSelect");
        Native.Model = Model;
        var gifts = new List<ItemInfoSlot>();
        foreach (var r in h.Rewards)
            if (Model.ItemSlots.TryGetValue(binder.BindNewItem(r.ItemId, r.Rarity, r.Count), out var slot) && slot is ItemInfoSlot info) gifts.Add(info);
        Native.ShowHall(new WeddingHallCard(id, HallName(PageNight ? h.NightFieldId : h.FieldId), h.VideoPath ?? "", Str(h.Desc ?? ""), h.Grade, MeratText(SlotPrice(h)), gifts));
    }

    /// <summary>The schedule page: the hours of the shown day, and the picked hour if it is one of them.</summary>
    void ShowDay(int from, int to)
    {
        var closed = new bool[24];
        for (int i = 0; i < closed.Length; i++) closed[i] = Table.IsMaintenance(World(), scheduleDate + i * 3600L);
        int hour = Time != 0 && TruncateToDay(Time) == scheduleDate ? MsTime.LocalTm(Time).Hour : -1;
        Native.ShowDay(new WeddingDay(DayText(), from, to, closed, from == 0, to == 24), hour, schedulePublic);
    }

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : FindByClass(EntityClass);
    public override bool CoversStage => Native is { CoversStage: true };
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH, LowerCutGlobalY());

    /// <summary>vfunc_43 (uiweddinghallreservationdialog.cpp:171): beside the talk window when it is open, else top centre.</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } view) view.Layout(this, Place, stageW, stageH, LowerCutGlobalY());
        else Place(stageW, stageH);
    }
    void Place(double stageW, double stageH) => TalkCinematicController.PlaceBesideTalk(Host, LowerCutGlobalY(), IllustGlobalX(), size: Native?.Counted);
}
