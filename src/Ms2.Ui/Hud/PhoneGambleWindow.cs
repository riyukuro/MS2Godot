using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The box of a talk's gamble on a phone: the same film without a frame, as large as the room over the talk's lower part allows.
/// What came out opens under a finger; everything beside it is the talk's.</summary>
public sealed class PhoneGambleWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 1400;
    /// <summary>The film is never larger than this at the reference height.</summary>
    const double Most = 2.2;
    /// <summary>Of the film: what came out, over its whole width; and how far a row's middle is below its corner.</summary>
    const double Left = 256, Right = 798, Middle = 50, Row = 85;

    readonly PhoneArea film;
    int there;
    public PhoneArea Box => film;
    public GambleView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneGambleWindow(PhoneKit kit) : base(kit, dims: false)
    {
        film = AddArea("film", Inside.X, Inside.W);
        film.Box = new PhoneRect(M.SafeLeft, M.SafeTop, M.SafeRight - M.SafeLeft, M.SafeBottom - M.SafeTop);
        Bar.Hidden = true;
        View.Moved = Moved;
        Take(View);
        CloseEdges = default;
    }

    public override void Start() => MarkAll();

    protected override bool Framed => false;
    protected override PhoneRect Covers => there == 0 ? default : RowsBox;

    /// <summary>Where the null point of the movie's clip is on the screen, and how much larger the clip is.</summary>
    public (double X, double Y, double Scale) Place
    {
        get
        {
            var box = film.Box;
            double edge = View.Cut > 0 ? Math.Min(View.Cut * M.Screen.Height, box.Bottom) : box.Bottom, room = edge - box.Y;
            double scale = Math.Min(M.S(Most * 100) / 100.0, Math.Min(room / GambleWindow.High, box.W / (GambleWindow.Wide - GambleWindow.BoxX)));
            // over the talk it stands on its edge, as for a mouse; alone in the middle
            double low = View.Cut > 0 ? edge : box.Y + (room + GambleWindow.High * scale) / 2;
            return (box.X + box.W / 2.0 - (Left + Right) / 2 * scale, low - GambleWindow.MovieHigh * scale, scale);
        }
    }

    /// <summary>The field for a finger over each row: no lower than a finger needs, so those of a small screen go out over the first and the last.</summary>
    PhoneRect RowBox(int index)
    {
        var (x, y, scale) = Place;
        int count = View.Results.Count, high = Math.Max((int)Math.Ceiling(Row * scale), M.Tap);
        double middle = y + ((GambleWindow.RowAt(0, count).Y + GambleWindow.RowAt(count - 1, count).Y) / 2 + Middle) * scale;
        int top = Math.Max(film.Box.Y, (int)Math.Round(middle - count * high / 2.0));
        return new PhoneRect((int)Math.Round(x + Left * scale), top + index * high, (int)Math.Round((Right - Left) * scale), high);
    }

    PhoneRect RowsBox
    {
        get
        {
            var first = RowBox(0);
            return first with { H = first.H * View.Results.Count };
        }
    }

    int There()
    {
        int n = 0;
        while (n < View.Results.Count && View.Film.ItemAt(n) >= 0) n++;
        return n;
    }

    void Moved()
    {
        int now = There();
        if (there == 0 && now > 0) ComesByItself();     // the first row comes out where the finger may just go on with the talk
        there = now;
        MarkAll();
        TouchedChanged?.Invoke();
        Wake();
    }

    protected override void Build(PhoneArea area)
    {
        if (area != film) return;
        for (int i = 0; i < there; i++)
            if (View.Results[i].Told is { } slot)
                film.Parts.Add(Card("item " + Id(i), RowBox(i), () => ShowItem(slot, film), PhoneLook.None));
    }

    public override bool Counting => base.Counting || View.Film.Counts;

    public override void Advance(double dt)
    {
        base.Advance(dt);
        if (!View.Film.Counts) return;
        View.Film.Advance(dt);
        if (there != There()) Moved();
    }
}
