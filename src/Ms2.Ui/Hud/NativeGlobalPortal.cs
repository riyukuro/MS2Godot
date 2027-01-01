using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The entrance of a mass event without its movie (ours): <see cref="GlobalPortalController"/> says the words and the entries, a canvas
/// draws them. It comes by the movie's own frames, measured on the running one; once it stands nothing runs here. On a phone it is a card
/// at the upper edge with entries for a finger.
/// </summary>
public sealed class NativeGlobalPortal : NativeHudPart
{
    /// <summary>What a press can meet.</summary>
    public enum Spot { None, First, Second, Third, Close }
    public const int Entries = 3;

    /// <summary>The frame it stands at.</summary>
    public const int Stands = 21;
    /// <summary>From here on something of it is to be seen, and takes the mouse.</summary>
    const int Shows = 14;

    /// <summary>The room the movie takes where it opens: its place goes by it.</summary>
    static readonly RectD Room = new(0, 36, 464, 180);
    public const double EntryW = 236, EntryH = 42, CloseW = 26, CloseH = 27;
    static readonly RectD[] Boxes = [new(46, 160, EntryW, EntryH), new(46, 118, EntryW, EntryH), new(46, 76, EntryW, EntryH), new(254, 19, CloseW, CloseH)];

    /// <summary>Where a part stands on a PC.</summary>
    public static RectD DesktopBox(Spot spot) => spot == Spot.None ? default : Boxes[(int)spot - 1];

    // the card of a phone: the words with the way out beside them, the entries under one another
    public const double PhoneW = 300, PhoneRim = 10, PhoneWords = 52, PhoneGap = 5;

    readonly Func<uint> now;
    readonly string[] labels = new string[Entries];
    NoticeClock clock;
    bool phone;
    Spot over, down, began;

    public string Text { get; private set; } = "";
    public string Label(int entry) => labels[entry] ?? "";
    /// <summary>The frame of the movie it shows.</summary>
    public int Frame { get; private set; }

    protected override int TooltipId => -40;

    /// <summary>An entry was pressed, counted from 0.</summary>
    internal Action<int> Enter = static _ => { };
    internal Action CloseIt = static () => { };

    public NativeGlobalPortal(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (this.now, clock) = (now, new(now()));
        Listen("mouseDown", () => Down(UnderMouse() is Spot s ? s : Spot.None));
    }

    public static NativePartHost NewHost(GlobalPortalController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(Room);
        return host;
    }

    /// <summary>What it says; an entry that is null is not there.</summary>
    internal void Say(string text, IReadOnlyList<string> entries)
    {
        Text = text ?? "";
        for (int i = 0; i < Entries; i++) labels[i] = entries[i];
        entered = false;
        MarkAll();
        HitsChanged();
    }

    bool anew;
    public override void MarkAll() { anew = true; Mark(); }
    /// <summary>The words are to be written again (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    // ---- time

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (Frame == Stands) return;
        for (int n = clock.Frames(now(), PicturesComing); n > 0 && Frame != Stands; n--) Turn();
    }

    void Turn()
    {
        if (++Frame == Shows) HitsChanged();
        Mark();
    }

    // ---- places

    /// <summary>The form for fingers.</summary>
    public bool Phone
    {
        get => phone;
        set
        {
            if (phone == value) return;
            phone = value;
            MarkAll();
            HitsChanged();
        }
    }

    int Named
    {
        get
        {
            int n = 0;
            foreach (string label in labels) if (label != null) n++;
            return n;
        }
    }

    /// <summary>The card of a phone, in its own units.</summary>
    public RectD PhoneBox => new(0, 0, PhoneW, PhoneRim + PhoneWords + Named * (EntryH + PhoneGap) - PhoneGap + PhoneRim);

    /// <summary>The place of a part where it stands.</summary>
    public RectD Box(Spot spot)
    {
        if (!phone || spot == Spot.None) return DesktopBox(spot);
        if (spot == Spot.Close) return new(PhoneW - EntryH - PhoneRim / 2, PhoneRim / 2, EntryH, EntryH);
        // as the movie has them, the last one on top; none is left out in between
        int above = 0;
        for (int i = Entries - 1; i > (int)spot - 1; i--) if (labels[i] != null) above++;
        return new(PhoneRim, PhoneRim + PhoneWords + above * (EntryH + PhoneGap), PhoneW - 2 * PhoneRim, EntryH);
    }

    // ---- presses

    static readonly Spot[] Spots = [Spot.First, Spot.Second, Spot.Third, Spot.Close];
    static readonly object[] Hits = Array.ConvertAll(Enum.GetValues<Spot>(), static s => (object)s);

    public bool Has(Spot spot) => spot == Spot.Close || spot != Spot.None && labels[(int)spot - 1] != null;
    bool Takes(Spot spot) => Frame >= Shows && !Host.Controller.IsClosed && Has(spot);

    /// <summary>How a part looks: "up", "over" or "down". A press plays to its end, however short it was, and ends as under the mouse.</summary>
    public string LookOf(Spot spot) => spot != over ? "up" : spot == down ? "down" : "over";

    protected override void AddHits(AsGraphics g)
    {
        foreach (var spot in Spots)
            if (Takes(spot)) { var b = Box(spot); g.drawRect(b.X, b.Y, b.W, b.H); }
    }

    public override object At(double x, double y)
    {
        foreach (var spot in Spots)
            if (Takes(spot) && Box(spot) is var b && x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H) return Hits[(int)spot];
        return null;
    }

    protected override void HoverChanged(object hit)
    {
        var spot = hit is Spot s ? s : Spot.None;
        if (spot == over) return;
        (over, down) = (spot, Spot.None);
        Mark();
    }

    /// <summary>Counts the presses: each plays anew.</summary>
    public int Presses { get; private set; }

    void Down(Spot spot)
    {
        down = began = spot;
        if (spot == Spot.None) return;
        Presses++;
        UiSound.Play(UiSound.ButtonClick);
        Mark();
    }

    bool entered;
    uint enteredAt;
    /// <summary>The time in which a second press on an entry asks for nothing: the field changes meanwhile, or a notice says why not.</summary>
    public const uint EntryPause = 1000;

    /// <summary>Let go on another part than it was pressed on: nothing was clicked.</summary>
    protected override void Clicked(object hit) { if (hit is Spot spot && spot == began) Press(hit); }

    public override void Press(object hit)
    {
        if (hit is not Spot spot || !Takes(spot)) return;
        if (spot == Spot.Close) { CloseIt(); return; }
        if (entered && unchecked(now() - enteredAt) < EntryPause) return;
        (entered, enteredAt) = (true, now());
        Enter((int)spot - 1);
    }

    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => hit is Spot spot ? Box(spot) : default;
}
