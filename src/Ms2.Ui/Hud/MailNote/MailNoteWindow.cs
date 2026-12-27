namespace Ms2.Ui.Hud;

public enum MailNoteSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Show, Ground, Item, Detail, Leave, Join }

/// <summary>A phone's place for the note, in pixels: how much larger it is than on a PC, the middle and the upper edge of the room it hangs
/// in, and the least height of what a finger taps.</summary>
public readonly record struct MailNoteRoom(double Scale, double Middle, double Top, double Tap);

/// <summary>
/// The note of a mail from the game over the lower right of the screen: its places are those of uisystemmailnotifydialog.gfx, counted from
/// the point the movie's own alignment puts there. On a phone, where the buttons of the fight are in that corner, it hangs from the upper
/// edge, the button left of the note, in a box without the balloon's tail, which is as much higher as its buttons are.
/// </summary>
public sealed class MailNoteWindow : PlacedWindow
{
    public const double ButtonWide = 66, ButtonTall = 71, Plain = 31, NoteWide = 302, NoteHigh = 191, EventWide = 344, EventHigh = 211, SlotSize = 60;
    const double Wide = 346.25, LowerEdge = 0.85, Up = 243.25, Beside = 8, Tail = 8;

    static readonly PressSounds sounds = PressSounds.Of(
        (MailNoteSpot.None, "nothing"), (MailNoteSpot.Body, "beside the note"), (MailNoteSpot.Bar, "the note has no bar"), (MailNoteSpot.Ground, "the note itself"),
        (MailNoteSpot.Item, "an item that is only shown"));

    public readonly MailNoteView View;
    /// <summary>Null on a PC.</summary>
    public readonly MailNoteRoom? Room;

    public MailNoteWindow(MailNoteView view, MailNoteRoom? room = null)
    {
        (View, Room) = (view, room);
        view.Changed = () => { Relay(PlacedMarks.States | PlacedMarks.Content); Moved(); };
        view.Posed = () => Mark(PlacedMarks.Own);
        view.MouseOver = () => Hover.Part is >= (int)MailNoteSpot.Ground;
    }

    /// <summary>The note came or went: other parts of the screen take the mouse.</summary>
    public Action Moved = static () => { };

    public double Scale => Room?.Scale ?? 1;
    public override double Width => Room != null ? ButtonWide + Beside + EventWide : Wide;
    public override double Height => Room != null ? Math.Max(ButtonTall, EventHigh - Tail + Taller) : Up;
    public override double BarHeight => 0;
    /// <summary>How much higher than the movie's the note's buttons are, and the note with them.</summary>
    public double Taller => Room is { } r ? Math.Max(0, r.Tap / r.Scale - Plain) : 0;

    /// <summary>Where the window's own point is on a stage of this size.</summary>
    public (double X, double Y) On(double stageW, double stageH) =>
        Room is { } r ? (Math.Round(r.Middle - Width * r.Scale / 2), r.Top) : (stageW - Wide, Math.Round(stageH * LowerEdge) - Up);

    public (double X, double Y) Button => Room != null ? (0, 0) : (272, 169);
    /// <summary>The note's left upper corner where it rests, and its size.</summary>
    public (double X, double Y, double Width, double Height) Note
    {
        get
        {
            var (w, h) = View.OnTime ? (EventWide, EventHigh) : (NoteWide, NoteHigh);
            var (x, y) = Room != null ? (ButtonWide + Beside, 0.0) : View.OnTime ? (0.0, -40.0) : (42.0, -20.0);
            return (x, y, w, Room != null ? h - Tail + Taller : h);
        }
    }

    protected override void Lay(PlaceList into)
    {
        into.Add((int)MailNoteSpot.Show, 0, Button.X, Button.Y, ButtonWide, ButtonTall);
        if (!View.Shows) return;
        var (x, y, w, h) = Note;
        into.Add((int)MailNoteSpot.Ground, 0, x, y, w, h, finger: Touch.FingerHit.None, pad: false);
        double high = Plain + Taller;
        if (View.OnTime) { into.Add((int)MailNoteSpot.Join, 0, x + 97, y + 158, 150, high); return; }
        if (View.Item != null) into.Add((int)MailNoteSpot.Item, 0, x + 14, y + 14, SlotSize, SlotSize, thing: View.Item.Item?.Uid ?? 1);
        into.Add((int)MailNoteSpot.Detail, 0, x + 14, y + 138, 150, high);
        into.Add((int)MailNoteSpot.Leave, 0, x + 218, y + 138, 70, high);
    }

    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((MailNoteSpot)hit.Part)
        {
            case MailNoteSpot.Show: View.Show?.Invoke(); break;
            case MailNoteSpot.Detail: View.Detail?.Invoke(); break;
            case MailNoteSpot.Leave: View.Leave?.Invoke(); break;
            case MailNoteSpot.Join: View.Join?.Invoke(); break;
        }
    }

    protected override bool Runs => View.Moves;
    protected override void Run(double dt) => View.Advance(dt);
}
