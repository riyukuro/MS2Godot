using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum ChatTabSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Name, Alpha, Font, ShowDamage, HideDamage, Entire, Switch, Apply, Accept }

/// <summary>What stands in a row of the settings: a heading, a slider, a choice, or the switch <see cref="Of"/>.</summary>
public enum ChatTabRow { Look, Alpha, Font, Damage, Show, Hide, Entire, Switch }

/// <summary>The settings of a chat tab for a mouse, in the places of the original's. The tab's name stays above the list, which scrolls with
/// everything else.</summary>
public sealed class ChatTabWindow : PlacedWindow
{
    public const double Wide = 466, High = 641, Left = 13, MenuY = 76, ListY = 117, ListHigh = 465, ListWide = 412, BarX = 427, BarY = 68, BarHigh = 513, NameX = 19, FieldWide = 149.94, FieldHigh = 30,
        CheckHigh = 31, CheckUp = 4, CheckWide = 320, RadioHigh = 22, SliderX = 48.55, SliderHigh = 23, AlphaTrack = 289.5, FontTrack = 284.7, TrackIn = 1.8, ThumbWide = 22, ButtonWide = 106, ButtonHigh = 42, ButtonY = 590,
        ApplyX = 246, AcceptX = 350, SeparatorDown = 15;
    /// <summary>From the slider's end to the middle of its thumb there.</summary>
    const double Lead = 8, StepHigh = 32;

    static readonly PressSounds sounds = PressSounds.Of(
        (ChatTabSpot.None, "nothing"), (ChatTabSpot.Body, "the panel"), (ChatTabSpot.Bar, "the title bar"), (ChatTabSpot.Track, "the bar itself"), (ChatTabSpot.Name, "a text field"));

    public ChatTabView View { get; }
    public RowList List => Lists[0];
    double label = 45;
    /// <summary>How wide the name's label is written; the field stands behind it.</summary>
    public void SetLabelWidth(double width)
    {
        if (Math.Abs(width - label) < 0.01) return;
        label = width;
        PlaceName();
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }
    public double NameFieldX => Left + NameX + label + 48;
    public void PlaceName() => Field?.Place(NameFieldX + TextIn, MenuY + 4, FieldWide - 2 * TextIn, 22);
    const double TextIn = 5;

    readonly List<(ChatTabRow Kind, ChatSwitch Of)> rows = new();
    public (ChatTabRow Kind, ChatSwitch Of) RowAt(int row) => rows[row];

    public ChatTabWindow(ChatTabView view) : base(1)
    {
        View = view;
        // the picture that stands over the title counts
        view.CentredSize = (Wide, 652);       // as high as the movie says it is
        view.Moved = Fill;
        List.Place(Left, ListY, ListWide, ListHigh);
        List.Bar.Place(BarX, BarY, EmoteWindow.BarWide, EmoteWindow.Arrow, BarHigh - 2 * EmoteWindow.Arrow);
        // the original's thumb is half the track at any length
        List.Bar.MinThumb = List.Bar.MaxThumb = List.Bar.Track / 2;
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 45;
    public override PressSounds Sounds => sounds;

    void Fill()
    {
        int before = rows.Count;
        rows.Clear();
        for (var k = ChatTabRow.Look; k < ChatTabRow.Switch; k++) rows.Add((k, default));
        for (int i = 0; i < ChatTabView.Count; i++) if (View.Has((ChatSwitch)i)) rows.Add((ChatTabRow.Switch, (ChatSwitch)i));
        if (rows.Count == before) List.MarkAll(); else List.SetRows(rows.Count, StepHigh, HighOf);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    double HighOf(int row) => rows[row] switch
    {
        (ChatTabRow.Look, _) => 45,
        (ChatTabRow.Alpha or ChatTabRow.Font, _) => 50,
        (ChatTabRow.Damage, _) => 27,
        (ChatTabRow.Show, _) => 30,
        (ChatTabRow.Hide, _) => 33,
        (ChatTabRow.Entire, _) => 34,
        (_, var s) when ChatTabView.LineOf(s) is { Depth: 0 } => SeparatorDown + StepHigh,
        // the last of a group stands a little away from the line of the next
        _ => row + 1 < rows.Count && ChatTabView.LineOf(rows[row + 1].Of).Depth == 0 ? StepHigh + 4 : StepHigh,
    };

    /// <summary>Where the slider's thumb begins from the slider's own place.</summary>
    public static double ThumbAt(double share, double track) => TrackIn + Lead - ThumbWide / 2 + share * (track - 2 * Lead);
    /// <summary>The way of the slider's lit part.</summary>
    public static double LitTo(double share, double track) => ThumbAt(share, track) + ThumbWide / 2 - TrackIn - 1.2;
    public static double SwitchX(int depth) => depth switch { 0 => 14, 1 => 62, _ => 110 };

    protected override bool KeepsItsTooltip(int part) => (ChatTabSpot)part == ChatTabSpot.Entire;

    protected override void Lay(PlaceList into)
    {
        void Put(ChatTabSpot part, double x, double y, double w, double h, int index = 0, bool off = false) => into.Add((int)part, index, x, y, w, h, 0, off, FingerHit.Target, true);
        into.Begin();
        Put(ChatTabSpot.Name, NameFieldX, MenuY, FieldWide, FieldHigh);
        into.Begin(0);
        for (int i = List.First; i < List.End; i++)
        {
            into.In(i);
            double y = List.YOf(i);
            switch (rows[i])
            {
                case (ChatTabRow.Alpha, _): Put(ChatTabSpot.Alpha, Left + SliderX, y + 29, AlphaTrack + TrackIn, SliderHigh); break;
                case (ChatTabRow.Font, _): Put(ChatTabSpot.Font, Left + SliderX, y + 29, FontTrack + TrackIn, SliderHigh); break;
                case (ChatTabRow.Show, _): Put(ChatTabSpot.ShowDamage, Left + 72.25, y, CheckWide, RadioHigh); break;
                case (ChatTabRow.Hide, _): Put(ChatTabSpot.HideDamage, Left + 72.25, y, CheckWide, RadioHigh); break;
                case (ChatTabRow.Entire, _): Put(ChatTabSpot.Entire, Left + 17, y - CheckUp, CheckWide, CheckHigh); break;
                case (ChatTabRow.Switch, var s):
                    int depth = ChatTabView.LineOf(s).Depth;
                    double x = SwitchX(depth);
                    Put(ChatTabSpot.Switch, Left + x, y - CheckUp + (depth == 0 ? SeparatorDown : 0), Math.Min(CheckWide, ListWide - x), CheckHigh, (int)s);
                    break;
            }
        }
        into.Begin();
        Put(ChatTabSpot.Apply, ApplyX, ButtonY, ButtonWide, ButtonHigh, off: !View.CanApply);
        Put(ChatTabSpot.Accept, AcceptX, ButtonY, ButtonWide, ButtonHigh);
        Put(ChatTabSpot.Close, 426, 16, 26, 27);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((ChatTabSpot)hit.Part)
        {
            case ChatTabSpot.ShowDamage: View.PickDamage(true); break;
            case ChatTabSpot.HideDamage: View.PickDamage(false); break;
            case ChatTabSpot.Entire: View.PickEntire(); break;
            case ChatTabSpot.Switch: View.Press((ChatSwitch)hit.Index); break;
            case ChatTabSpot.Apply: View.Apply(); break;
            case ChatTabSpot.Accept: View.Ok(); break;
        }
    }

    // ---- the sliders

    /// <summary>The slider that is held, by its value's words and where its thumb is; none when no slider is.</summary>
    public (ChatTabSpot Slider, string Value, double Middle, double Top)? Held
    {
        get
        {
            if (!IsSlider(Pressed) || PlaceOf(Pressed) is not { } p) return null;
            var slider = (ChatTabSpot)Pressed.Part;
            var (words, share, track) = slider == ChatTabSpot.Alpha ? (View.AlphaWord, View.AlphaShare, AlphaTrack) : (View.FontWord, View.FontShare, FontTrack);
            return (slider, words, p.X + ThumbAt(share, track) + ThumbWide / 2, p.Y);
        }
    }

    protected override void Taken(PlaceHit part, double x, double y) => Slide(part);
    protected override void Dragged(PlaceHit part, double byX, double byY) => Slide(part);
    void Slide(PlaceHit part)
    {
        double Share(double track) => Math.Clamp((Mouse.X - Left - SliderX - TrackIn - Lead) / (track - 2 * Lead), 0, 1);
        if ((ChatTabSpot)part.Part == ChatTabSpot.Alpha) View.PickAlpha(Share(AlphaTrack));
        else if ((ChatTabSpot)part.Part == ChatTabSpot.Font) View.PickFont(Share(FontTrack));
    }

    // ---- the name

    protected override int FieldPart => (int)ChatTabSpot.Name;
    protected override void Typed() => View.NameTyped();

    // ---- the pad

    public static bool IsSlider(PlaceHit hit) => (ChatTabSpot)hit.Part is ChatTabSpot.Alpha or ChatTabSpot.Font;
    public void Adjust(PlaceHit hit, int by)
    {
        if ((ChatTabSpot)hit.Part == ChatTabSpot.Alpha) View.SetAlpha(View.Alpha + 5 * by);
        else if ((ChatTabSpot)hit.Part == ChatTabSpot.Font) View.SetFont(View.FontSize + by);
    }
    public override string PadWord(PlaceHit hit) => (ChatTabSpot)hit.Part == ChatTabSpot.Name || IsSlider(hit) ? null : "ok";
    public override (int Part, int Index) PadFirst => ((int)ChatTabSpot.Accept, 0);
}
