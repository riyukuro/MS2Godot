using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>A day of the attendance. <see cref="Past"/>: before the one the player is at; <see cref="Now"/>: that one; <see cref="Taken"/>:
/// its gift was given.</summary>
public sealed record AttendDay(ItemInfoSlot Gift, int Count, bool Past, bool Now, bool Taken);

/// <summary>What the attendance window shows: the events, the days of the chosen one and what its buttons do. For the window with a mouse and
/// the page of the phone alike.</summary>
public sealed class AttendGiftView : WindowView
{
    /// <summary>What a press does; the controller's.</summary>
    public Action<int> EventPicked = static _ => { }, PreviewAsked = static _ => { };
    public Action DetailAsked = static () => { }, PayAsked = static () => { }, UseAsked = static () => { };
    public Func<int, IDictionary<string, object>> DayTip = static _ => null;
    public Action Moved = static () => { };

    /// <summary>The names of the events, each with its days in the line above.</summary>
    public IReadOnlyList<string> Events { get; private set; } = [];
    /// <summary>The one that is shown, -1 for none.</summary>
    public int Chosen { get; private set; } = -1;
    /// <summary>One event was asked for: there is no other to choose.</summary>
    public bool Single { get; private set; }

    public void SetEvents(IReadOnlyList<string> events, int chosen, bool single)
    {
        if (single == Single && chosen == Chosen && events.SequenceEqual(Events)) return;
        (Events, Chosen, Single) = (events, chosen, single);
        Moved();
    }

    public IReadOnlyList<AttendDay> Days { get; private set; } = [];
    /// <summary>The day the player is at, -1 behind the last.</summary>
    public int Today { get; private set; } = -1;
    /// <summary>The days the event runs, or what it needs.</summary>
    public string Period { get; private set; } = "";
    /// <summary>The event has a page to read.</summary>
    public bool HasDetail { get; private set; }

    public void SetDays(IReadOnlyList<AttendDay> days, string period, bool detail)
    {
        (Days, Period, HasDetail, Today) = (days, period, detail, -1);
        for (int i = 0; i < days.Count; i++) if (days[i].Now) Today = i;
        Moved();
    }

    /// <summary>The words of the button that takes part early, null when the event has none.</summary>
    public string PayLabel { get; private set; }
    /// <summary>The words of the button that spends the points, null when the event has none; the note stands there then.</summary>
    public string UseLabel { get; private set; }
    public bool CanPay { get; private set; }
    public bool CanUse { get; private set; }

    public void SetPay(string label, bool can) { if (label != PayLabel || can != CanPay) { (PayLabel, CanPay) = (label, can); Moved(); } }
    public void SetUse(string label, bool can) { if (label != UseLabel || can != CanUse) { (UseLabel, CanUse) = (label, can); Moved(); } }

    public void PickEvent(int i) { if (!Single && i != Chosen && (uint)i < (uint)Events.Count) EventPicked(i); }
    public void Detail() { if (HasDetail) DetailAsked(); }
    public void Pay() { if (PayLabel != null && CanPay) PayAsked(); }
    public void Use() { if (UseLabel != null && CanUse) UseAsked(); }
    /// <summary>The right button on a gift shows it on the player, while the key for that is held.</summary>
    public void Preview(int day) { if ((uint)day < (uint)Days.Count) PreviewAsked(day); }
}
