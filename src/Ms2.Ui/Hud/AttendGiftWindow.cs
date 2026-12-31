namespace Ms2.Ui.Hud;

public enum AttendSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Event, Day, Detail, Pay, Use,
}

/// <summary>The attendance window for a mouse, in the places of the original's. What it shows and reports is <see cref="AttendGiftView"/>'s.</summary>
public sealed class AttendGiftWindow : PlacedWindow
{
    public const double W = 738, H = 683;
    public const double EventX = 60, EventY = 91, EventStep = 207, EventWidth = 200, EventHeight = 56;
    public const int InRow = 7;
    public const double DayX = 51, DayY = 160, DayStep = 90, DaySize = 92, GiftAt = 2, GiftSize = 88;
    public const double DetailX = 585, DetailY = 529, DetailWidth = 94, DetailHeight = 29;
    public const double ButtonX = 281, ButtonY = 620, ButtonWidth = 176, ButtonHeight = 42, ButtonGap = 12;

    static readonly PressSounds sounds = PressSounds.Of(
        (AttendSpot.None, "nothing"), (AttendSpot.Body, "the panel"), (AttendSpot.Bar, "the title bar"));

    public AttendGiftView View { get; }

    public AttendGiftWindow(AttendGiftView view) : base(0)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = () => Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 80;
    public override PressSounds Sounds => sounds;

    public static (double X, double Y) DayAt(int i) => (DayX + i % InRow * DayStep, DayY + i / InRow * DayStep);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < View.Events.Count; i++) into.Add((int)AttendSpot.Event, i, EventX + i * EventStep, EventY, EventWidth, EventHeight, i, false);
        for (int i = 0; i < View.Days.Count; i++)
        {
            var (x, y) = DayAt(i);
            into.Add((int)AttendSpot.Day, i, x + GiftAt, y + GiftAt, GiftSize, GiftSize, View.Days[i].Gift?.Item?.Data.Id ?? 0, false);
        }
        into.Add((int)AttendSpot.Detail, 0, DetailX, DetailY, DetailWidth, DetailHeight, 0, !View.HasDetail);
        // the original puts one of them over the other: an event may have both
        double half = View.PayLabel != null && View.UseLabel != null ? (ButtonWidth + ButtonGap) / 2 : 0;
        if (View.PayLabel != null) into.Add((int)AttendSpot.Pay, 0, ButtonX - half, ButtonY, ButtonWidth, ButtonHeight, 0, !View.CanPay);
        if (View.UseLabel != null) into.Add((int)AttendSpot.Use, 0, ButtonX + half, ButtonY, ButtonWidth, ButtonHeight, 0, !View.CanUse);
        into.Add((int)AttendSpot.Close, 0, 678.95, 27.45, 26, 27, 0, false);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((AttendSpot)hit.Part)
        {
            case AttendSpot.Event: View.PickEvent(hit.Index); break;
            case AttendSpot.Detail: View.Detail(); break;
            case AttendSpot.Pay: View.Pay(); break;
            case AttendSpot.Use: View.Use(); break;
        }
    }

    public override bool HasRightClick(PlaceHit hit) => (AttendSpot)hit.Part == AttendSpot.Day;
    protected override void RightClick(PlaceHit hit, double x, double y) { if (HasRightClick(hit)) View.Preview(hit.Index); }

    // ---- the pad

    public override (int Part, int Index) PadFirst => View.PayLabel != null && View.CanPay ? ((int)AttendSpot.Pay, 0)
        : View.UseLabel != null && View.CanUse ? ((int)AttendSpot.Use, 0) : ((int)AttendSpot.Day, Math.Max(0, View.Today));
    public override string PadWord(PlaceHit hit) => (AttendSpot)hit.Part == AttendSpot.Day ? null : "ok";
    public override bool HasTabs => View is { Single: false, Events.Count: > 1 };
    public override bool StepTab(int by)
    {
        if (!HasTabs) return false;
        View.PickEvent((View.Chosen + by + View.Events.Count) % View.Events.Count);
        return true;
    }
}

/// <summary>The attendance window drawn by the engine, on the stage of the dialogs. Its presses reach <see cref="AttendGiftDialogController"/>
/// as those of the movie do.</summary>
public sealed class AttendGiftWindowHost : PlacedWindowHost
{
    public readonly AttendGiftWindow Window;

    public AttendGiftWindowHost(AttendGiftDialogController c) : this(c, new AttendGiftWindow(new AttendGiftView())) { }

    AttendGiftWindowHost(AttendGiftDialogController c, AttendGiftWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
    }

    protected override bool Fits => true;

    protected override void ShowTooltip(in Place at)
    {
        if ((AttendSpot)at.Part == AttendSpot.Day && Window.View.DayTip(at.Index) is { Count: > 0 } tip) Tooltip(Host.ToAs(tip), at.X - AttendGiftWindow.GiftAt, at.Y - AttendGiftWindow.GiftAt, AttendGiftWindow.DaySize, AttendGiftWindow.DaySize);
    }
}
