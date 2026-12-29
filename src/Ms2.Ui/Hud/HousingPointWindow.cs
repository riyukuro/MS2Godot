namespace Ms2.Ui.Hud;

/// <summary>What the housing point window shows (<see cref="HousingPointDialogController"/>): the house's grade, its points and the day's
/// reward, what each kind of furniture gives, and the size of the house.</summary>
public sealed class HousingPointView : WindowView
{
    /// <summary>All of it but the rows.</summary>
    public sealed record Facts
    {
        public int Grade { get; init; }
        public string Title { get; init; } = "";
        public long Exp { get; init; }
        /// <summary>The experience the next grade takes, 0 without one.</summary>
        public long Need { get; init; }
        /// <summary>There is no higher grade.</summary>
        public bool Master { get; init; }
        public long Point { get; init; }
        public long MostPoints { get; init; }
        /// <summary>The day's reward can be taken.</summary>
        public bool Reward { get; init; }
        /// <summary>The reward's picture, and what is in it.</summary>
        public string Icon { get; init; } = "";
        public string About { get; init; } = "";
        public string Places { get; init; } = "";
        public string Area { get; init; } = "";
        public string Height { get; init; } = "";
        public bool Shrinks { get; init; }

        /// <summary>How full the gauge is.</summary>
        public double Part => Master ? 1 : Need > 0 ? Math.Clamp((double)Exp / Need, 0, 1) : 0;
    }

    public Action Moved = static () => { };
    public Facts Now { get; private set; } = new();
    public IReadOnlyList<(string Name, string Count, string Point, bool Active)> Rows { get; private set; } = [];
    /// <summary>Only the grade and the points show.</summary>
    public bool Folded { get; private set; }

    public void Show(Facts now, IReadOnlyList<(string Name, string Count, string Point, bool Active)> rows)
    {
        if (now == Now && rows.SequenceEqual(Rows)) return;
        (Now, Rows) = (now, rows);
        Moved();
    }

    public void Fold(bool on)
    {
        if (on == Folded) return;
        Folded = on;
        Moved();
    }

    public void Take() => Tell("onRewardItem");
    public void OpenSkills() => Tell("onOpenLeisureGroup");
    public void Resize(bool area, bool larger) => Tell((larger ? "onExtension" : "onShrink") + (area ? "Area" : "Height"));
}

public enum HousingPointSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Grade, Help, Gift, Take, Smaller, Larger, Fold }

/// <summary>The housing point window for a mouse, in the places of the original's: as high as its rows need.</summary>
public sealed class HousingPointWindow : PlacedWindow
{
    public const double W = 352, InfoX = 4, InfoY = 12, InfoHigh = 187, TakeWidth = 60, TakeHeight = 31, ListX = 7, ListY = 183, RowWidth = 338, RowHigh = 30, SizesX = 13, SizesUnder = 15, SizesHigh = 148;
    public const double FoldX = 4, FoldWidth = 344, FoldHigh = 19, ArrowSize = 36 * 0.667;
    const double SmallerX = 174, LargerX = 300.5, AreaY = 84, HeightY = 117;

    static readonly PressSounds sounds = PressSounds.Of(
        (HousingPointSpot.None, "nothing"), (HousingPointSpot.Body, "the panel"), (HousingPointSpot.Bar, "the panel"), (HousingPointSpot.Close, "it has no such button"), (HousingPointSpot.Up, "it has no bar"),
        (HousingPointSpot.Down, "it has no bar"), (HousingPointSpot.Thumb, "it has no bar"), (HousingPointSpot.Track, "it has no bar"), (HousingPointSpot.Help, "a sign that explains"), (HousingPointSpot.Gift, "a picture"));

    public HousingPointView View { get; }
    /// <summary>The window has another height.</summary>
    public Action Resized = static () => { };

    public HousingPointWindow(HousingPointView view)
    {
        View = view;
        view.Moved = Moved;
        view.CentredSize = (W, Height);
    }

    void Moved()
    {
        Relay();
        if (View.CentredSize.Height == Height) return;
        View.CentredSize = (W, Height);
        Resized();
    }

    /// <summary>How wide the words before the sign that explains are; the drawing says it.</summary>
    public double TitleWide { get; private set; } = 98;
    public void SetTitle(double wide)
    {
        if (wide == TitleWide) return;
        TitleWide = wide;
        Relay(PlacedMarks.States);
    }

    /// <summary>Where the part with the size of the house begins.</summary>
    public double SizesY => ListY + RowHigh * View.Rows.Count + SizesUnder;
    /// <summary>The panel's height without the strip that folds it.</summary>
    public double PanelHigh => View.Folded ? InfoHigh : SizesY + SizesHigh;
    public override double Width => W;
    public override double Height => PanelHigh + FoldHigh;
    /// <summary>None of its own for the client, which looks for a "m_dragBar" among the dialog's children (uidialog.cpp:216): the movie's
    /// is in its panel (m_interiorInfo). The window moves, and opens in its first place again.</summary>
    public override double BarHeight => 0;
    /// <summary>The bar in the panel is all of the part that stays when the window is folded.</summary>
    protected override bool HeldAt(double x, double y) => x >= InfoX && y >= InfoY && y <= HeldTo;
    protected override bool HeldByOff => true;
    const double HeldTo = 184;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        var now = View.Now;
        Put(HousingPointSpot.Grade, 0, InfoX + 7, InfoY, 62, 54);
        Put(HousingPointSpot.Help, 0, InfoX + 13.8 + TitleWide, InfoY + 72, 22, 22, pad: false);
        if (now.Icon.Length > 0) Put(HousingPointSpot.Gift, 0, InfoX + 277, InfoY + 69, 60, 61, pad: false);
        Put(HousingPointSpot.Take, 0, InfoX + 277, InfoY + 132, TakeWidth, TakeHeight, off: !now.Reward);
        if (!View.Folded)
            for (int i = 0; i < 2; i++)
            {
                double y = SizesY + (i == 0 ? AreaY : HeightY);
                Put(HousingPointSpot.Smaller, i, SizesX + SmallerX, y, ArrowSize, ArrowSize, off: !now.Shrinks);
                Put(HousingPointSpot.Larger, i, SizesX + LargerX, y, ArrowSize, ArrowSize);
            }
        Put(HousingPointSpot.Fold, 0, FoldX, PanelHigh, FoldWidth, FoldHigh);

        void Put(HousingPointSpot part, int index, double x, double y, double w, double h, bool off = false, bool pad = true) => into.Add((int)part, index, x, y, w, h, 0, off, pad: pad);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((HousingPointSpot)hit.Part)
        {
            case HousingPointSpot.Grade: View.OpenSkills(); break;
            case HousingPointSpot.Take: View.Take(); break;
            case HousingPointSpot.Smaller: View.Resize(hit.Index == 0, false); break;
            case HousingPointSpot.Larger: View.Resize(hit.Index == 0, true); break;
            case HousingPointSpot.Fold: View.Fold(!View.Folded); break;
        }
    }

    public override (int Part, int Index) PadFirst => ((int)HousingPointSpot.Fold, 0);

    /// <summary>What a part says about itself, and where the text stands to it.</summary>
    public (string Text, int Align)? TipOf(PlaceHit hit) => (HousingPointSpot)hit.Part switch
    {
        HousingPointSpot.Grade => ("$s_ugc_interiorlevel", 7),
        HousingPointSpot.Help => ("$s_ugc_housepoint_help", 5),
        HousingPointSpot.Gift => (View.Now.About.Length > 0 ? View.Now.About : "$s_tooltip_empty", 5),
        HousingPointSpot.Smaller => (hit.Index == 0 ? "$s_interior_tooltip_shrink_area" : "$s_interior_tooltip_shrink_height", 5),
        HousingPointSpot.Larger => (hit.Index == 0 ? "$s_interior_tooltip_extension_area" : "$s_interior_tooltip_extension_height", 5),
        HousingPointSpot.Fold => ("$s_ugc_housepoint_fold", 5),
        _ => null,
    };
}

/// <summary>The housing point window drawn by the engine, on the stage of the dialogs. What it reports reaches
/// <see cref="HousingPointDialogController"/> as the movie's callbacks do.</summary>
public sealed class HousingPointWindowHost : PlacedWindowHost
{
    public readonly HousingPointWindow Window;

    public HousingPointWindowHost(HousingPointDialogController c) : this(c, new HousingPointWindow(new HousingPointView())) { }

    HousingPointWindowHost(HousingPointDialogController c, HousingPointWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
        window.Resized = () =>
        {
            Resize();
            c.StandAgain();
        };
    }

    protected override bool Fits => true;
    /// <summary>It is a part of the display: the pad's focus comes to it only when it is asked for.</summary>
    protected override bool PadEntersByItself => false;

    protected override void ShowTooltip(in Place at)
    {
        if (Window.TipOf(at.Hit) is var (text, align)) TextTooltip(text.StartsWith('$') ? Localize(text) : text, at.X, at.Y, at.Width, at.Height, align);
    }
}
