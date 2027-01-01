using Ms2.Ui.Items;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

public enum WeddingBookingPage { Halls, Day, Confirm, Change, Cancel }

public readonly record struct WeddingHallRow(int Id, string Name, bool Enabled);

/// <summary>The hall that is picked: its film, words, class (1 to 3), price with its picture, and the gifts of a booking.</summary>
public sealed record WeddingHallCard(int Id, string Name, string Film, string Text, int Grade, string Price, IReadOnlyList<ItemInfoSlot> Gifts);

/// <summary>A day of the schedule: the hours <see cref="From"/> up to <see cref="To"/> can be booked, but not those the server is closed.</summary>
public sealed record WeddingDay(string Date, int From, int To, bool[] Closed, bool Earlier, bool Later)
{
    public bool Open(int hour) => hour >= From && hour < To && !Closed[hour];
}

/// <summary>A booking in words: the one about to be made, or the one that stands.</summary>
public sealed record WeddingSummary(string Groom, string GroomPicture, string Bride, string BridePicture, string Hall, string Date, bool Public, string Price);

/// <summary>The booking of a wedding hall for a window that is drawn by the engine: its steps, and the page of the step that is open.</summary>
public sealed class WeddingBookingView : WindowView
{
    public const string Title = "$s_weddinghall_reservation_title", GiftLabel = "$s_weddinghall_reservation_item", PriceLabel = "$s_weddinghall_reservation_price",
        DayLabel = "$s_weddinghall_reservation_confirm_date", PublicLabel = "$s_weddinghall_reservation_publicable",
        PublicChoice = "$s_weddinghall_reservation_public", PrivateChoice = "$s_weddinghall_reservation_private",
        Morning = "$s_weddinghall_reservation_schedule_am", Afternoon = "$s_weddinghall_reservation_schedule_pm", DayTip = "$s_weddinghall_reservation_schedule_tooltip",
        HallLine = "$s_weddinghall_reservation_confirm_hall", DateLine = "$s_weddinghall_reservation_confirm_date", PriceLine = "$s_weddinghall_reservation_confirm_price",
        PublicLine = "$s_weddinghall_reservation_confirm_publicable", PublicValue = "$s_weddinghall_reservation_confirm_public",
        PrivateValue = "$s_weddinghall_reservation_confirm_private", SummaryTip = "$s_weddinghall_reservation_confirm_tooltip";
    /// <summary>The name of a hall's class, by its number from 1.</summary>
    public static readonly string[] Grades = ["$s_weddinghall_grade_1", "$s_weddinghall_grade_2", "$s_weddinghall_grade_3"];
    public const int Hours = 24;
    static readonly string[] clock = [.. Enumerable.Range(0, Hours).Select(static h => (h % 12 == 0 ? 12 : h % 12).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":00")];
    /// <summary>An hour as its button names it, from 12:00 to 11:00 in each half of the day.</summary>
    public static string Clock(int hour) => clock[hour];

    /// <summary>Something the window shows changed.</summary>
    public Action Moved = static () => { };
    public Action<int> TabAsked = static _ => { }, HallAsked = static _ => { }, HourAsked = static _ => { };
    /// <summary>A day back (-1) or on (1).</summary>
    public Action<int> DayAsked = static _ => { };
    public Action<bool> PublicAsked = static _ => { };
    public Action LeftAsked = static () => { }, RightAsked = static () => { };

    public IReadOnlyList<string> Tabs { get; private set; } = [];
    bool[] on = [];
    /// <summary>A step can be opened. It is weighed when the window opens and with each press on the right button, not in between.</summary>
    public bool CanOpen(int tab) => tab >= 0 && tab < on.Length && on[tab];
    public int Tab { get; private set; }
    public WeddingBookingPage Page { get; private set; }
    public string Left { get; private set; } = "";
    public string Right { get; private set; } = "";
    public bool LeftOn { get; private set; }

    public IReadOnlyList<WeddingHallRow> Halls { get; private set; } = [];
    /// <summary>The picked hall; null when the kept one is no longer among them.</summary>
    public WeddingHallCard Hall { get; private set; }
    public WeddingDay Day { get; private set; } = new("", 0, 0, new bool[Hours], false, false);
    /// <summary>The picked hour of the shown day, or -1.</summary>
    public int Hour { get; private set; } = -1;
    public bool Public { get; private set; }
    public WeddingSummary Summary { get; private set; }

    public bool OnSummary => Page >= WeddingBookingPage.Confirm;

    readonly RestedPress press = new();
    /// <summary>The button of the open page that asks the server at once: the change of a booking, or the end of it.</summary>
    WeddingBookingSpot sending;
    /// <summary>That button is off: the booking in words has just come, and the press that opened it may have been one of a quick two.</summary>
    public bool Waits(WeddingBookingSpot button) => sending == button && Counting;
    public bool Counting => sending != WeddingBookingSpot.None && press.Waits;
    public void Run(double dt) { if (press.Run(dt) && sending != WeddingBookingSpot.None) Moved(); }

    public void ShowTabs(IReadOnlyList<string> labels)
    {
        Tabs = labels;
        on = new bool[labels.Count];
        Moved();
    }

    public void EnableTabs(bool[] which)
    {
        if (on.AsSpan().SequenceEqual(which)) return;
        on = which;
        Moved();
    }

    public void ShowButtons(int tab, string left, string right, bool leftOn)
    {
        (Tab, Left, Right, LeftOn) = (tab, left, right, leftOn);
        Moved();
    }

    public void ShowHalls(IReadOnlyList<WeddingHallRow> rows)
    {
        (Page, Halls, Hall, sending) = (WeddingBookingPage.Halls, rows, null, WeddingBookingSpot.None);
        Moved();
    }

    public void ShowHall(WeddingHallCard hall)
    {
        Hall = hall;
        Moved();
    }

    public void ShowDay(WeddingDay day, int hour, bool isPublic)
    {
        (Page, Day, Hour, Public, sending) = (WeddingBookingPage.Day, day, hour, isPublic, WeddingBookingSpot.None);
        Moved();
    }

    /// <summary>A booking in words. <paramref name="sends"/> is the button that asks the server without another question.</summary>
    public void ShowSummary(WeddingBookingPage page, WeddingSummary summary, WeddingBookingSpot sends = WeddingBookingSpot.None)
    {
        if ((page, summary, sends) != (Page, Summary, sending)) press.Shown();
        (Page, Summary, sending) = (page, summary, sends);
        Moved();
    }

    // ---- what the player does

    public void PickTab(int tab) { if (tab != Tab && CanOpen(tab)) TabAsked(tab); }
    public void PickHall(int id)
    {
        if (Page != WeddingBookingPage.Halls || Hall?.Id == id) return;
        foreach (var h in Halls) if (h.Id == id && h.Enabled) { HallAsked(id); return; }
    }
    public void PickHour(int hour) { if (Page == WeddingBookingPage.Day && hour != Hour && hour is >= 0 and < Hours && Day.Open(hour)) HourAsked(hour); }
    public void PickPublic(bool on) { if (Page == WeddingBookingPage.Day && on != Public) PublicAsked(on); }
    public void PickDay(int by) { if (Page == WeddingBookingPage.Day && (by < 0 ? Day.Earlier : Day.Later)) DayAsked(by); }
    public void PickLeft() { if (LeftOn && Meant(WeddingBookingSpot.Left)) LeftAsked(); }
    public void PickRight() { if (Meant(WeddingBookingSpot.Right)) RightAsked(); }
    bool Meant(WeddingBookingSpot button) => sending != button || press.Meant();
}
