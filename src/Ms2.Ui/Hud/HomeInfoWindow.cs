namespace Ms2.Ui.Hud;

public enum HomeInfoSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Fold, Edit, Report, Vote, Bank, Doctor, Book, Leave, Balance, Remove,
}

/// <summary>The home's info panel for a mouse, in the places of the original's. What it shows and reports is <see cref="HomeInfoView"/>'s.</summary>
public sealed class HomeInfoWindow : PlacedWindow
{
    public const double W = 298, H = 526, StripHeight = 33;
    /// <summary>Where the panel under the title strip begins, and where the part for building does under the house's words.</summary>
    public const double PanelY = 30, BuildUnder = 246;
    const double WordsHeight = 249, BuildHeight = 250, PreviewHeight = 210;
    public const double FoldX = 271, FoldY = 4, FoldSize = 22, ChannelX = 5, ChannelY = 4;
    public const double NoticeX = 14, NoticeY = 70.25, NoticeWidth = 250, NoticeHeight = 91;
    public const double CallY = 176, CallSize = 64, CallStep = 67, CallX = 16, OtherLeaveX = 213, PreviewLeaveY = 136;
    public const double ListX = 4, ListY = 115, ListWidth = 261, RowHeight = 26, ListHeight = 5 * RowHeight, RemoveX = 239, RemoveY = 2, RemoveWidth = 22, RemoveHeight = 23;
    public const double BarWide = 24, Arrow = 25, NoticeBarX = 266, NoticeBarY = 72, NoticeBarHeight = 91, ListBarX = 268, ListBarY = 116, ListBarHeight = 128;
    public const double BalanceX = 149, BalanceY = 33, BalanceWidth = 142, BalanceHeight = 42;

    /// <summary>A clock over the bank or the doctor went on.</summary>
    public const PlacedMarks Clocks = PlacedMarks.Own;

    static readonly PressSounds sounds = PressSounds.Of(
        (HomeInfoSpot.None, "nothing"), (HomeInfoSpot.Body, "the panel"), (HomeInfoSpot.Bar, "the title bar"), (HomeInfoSpot.Track, "the bar's groove"), (HomeInfoSpot.Close, "it has no such button"));

    public HomeInfoView View { get; }

    public HomeInfoWindow(HomeInfoView view) : base(2)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = Moved;
        view.WaitsAgain = () => { Mark(Clocks); if (view.Waits) Wake(); };
        Notice.Bar.Place(NoticeBarX, PanelY + NoticeBarY, BarWide, Arrow, NoticeBarHeight - 2 * Arrow);
        Notice.Bar.HalfThumb();
        Moved();
    }

    /// <summary>The house's message is one row as high as it is.</summary>
    public RowList Notice => Lists[0];
    public RowList Helpers => Lists[1];
    public override double Width => W;
    public override double Height => View.Folded ? StripHeight : View.Now.Form switch
    {
        HomeInfoDialogController.Form.Preview => PanelY + PreviewHeight,
        HomeInfoDialogController.Form.Construct => ShowsBuild ? PanelY + BuildHeight : StripHeight,
        _ => ShowsBuild ? PanelY + BuildUnder + BuildHeight : PanelY + WordsHeight,
    };
    public override double BarHeight => StripHeight;
    public override PressSounds Sounds => sounds;
    /// <summary>The window has another height.</summary>
    public Action Resized = static () => { };

    public bool ShowsWords => !View.Folded && View.Now.Form is (HomeInfoDialogController.Form.Self or HomeInfoDialogController.Form.Other);
    /// <summary>The money and the helpers show in the own house, and to all who build.</summary>
    public bool ShowsBuild => !View.Folded && View.Now.Build && View.Now.Form is (HomeInfoDialogController.Form.Self or HomeInfoDialogController.Form.Construct);
    public bool ShowsPreview => !View.Folded && View.Now.Form == HomeInfoDialogController.Form.Preview;
    /// <summary>Where the part for building begins.</summary>
    public double BuildY => View.Now.Form == HomeInfoDialogController.Form.Construct ? PanelY : PanelY + BuildUnder;

    string told;
    IReadOnlyList<string> named;
    double high;
    void Moved()
    {
        if (!ShowsWords) Notice.Hide();
        else if (Notice.Hidden || Notice.Count == 0 || told != View.Now.Notice)
        {
            bool other = told != View.Now.Notice;
            told = View.Now.Notice;
            Notice.Place(NoticeX, PanelY + NoticeY, NoticeWidth, NoticeHeight);
            Notice.SetRows(1, NoticeHeight);
            Notice.Bar.Unit = LineStep;
            if (other) Notice.Bar.MoveTo(0);
        }
        if (!ShowsBuild) Helpers.Hide();
        else
        {
            Helpers.Place(ListX, BuildY + ListY, ListWidth, ListHeight);
            Helpers.Bar.Place(ListBarX, BuildY + ListBarY, BarWide, Arrow, ListBarHeight - 2 * Arrow);
            Helpers.Bar.HalfThumb();
            if (Helpers.Hidden || named != View.Helpers) Helpers.SetRows(View.Helpers.Count, RowHeight); else Helpers.MarkAll();
            named = View.Helpers;
        }
        Relay(PlacedMarks.All);
        if (Height == high) return;
        high = Height;
        Resized();
    }

    const int LineStep = 18;

    /// <summary>How high the message is, once it is laid out.</summary>
    public void SetNotice(double height)
    {
        height = Math.Max(height, NoticeHeight);
        if (Notice.Count == 0 || Notice.Top(1) == height) return;
        int at = Notice.Bar.First;
        Notice.SetRows(1, height);
        Notice.Bar.Unit = LineStep;
        Notice.Bar.MoveTo(at);
        Relay(PlacedMarks.States);
    }

    void Put(PlaceList into, HomeInfoSpot part, double x, double y, double w, double h, int index = 0, bool off = false, long thing = 0) => into.Add((int)part, index, x, y, w, h, thing, off);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        Put(into, HomeInfoSpot.Fold, FoldX, FoldY, FoldSize, FoldSize);
        var form = View.Now.Form;
        if (ShowsWords)
        {
            bool own = form == HomeInfoDialogController.Form.Self;
            if (own) Put(into, HomeInfoSpot.Edit, 267, PanelY + 12, 26, 26);
            else
            {
                Put(into, HomeInfoSpot.Report, 268, PanelY + 12, 18, 19);
                Put(into, HomeInfoSpot.Vote, 267, PanelY + 35, 20, 20, off: !View.Now.Vote);
            }
            into.Begin(0);
            into.Begin();
            if (own)
            {
                Put(into, HomeInfoSpot.Bank, CallX, PanelY + CallY, CallSize, CallSize);
                Put(into, HomeInfoSpot.Doctor, CallX + CallStep, PanelY + CallY, CallSize, CallSize);
            }
            if (View.Now.Book) Put(into, HomeInfoSpot.Book, CallX + 2 * CallStep, PanelY + CallY, CallSize, CallSize);
            Put(into, HomeInfoSpot.Leave, own ? CallX + 3 * CallStep : OtherLeaveX, PanelY + CallY, CallSize, CallSize);
        }
        if (ShowsPreview) Put(into, HomeInfoSpot.Leave, OtherLeaveX, PanelY + PreviewLeaveY, CallSize, CallSize);
        if (!ShowsBuild) return;
        if (View.Now.Own) Put(into, HomeInfoSpot.Balance, BalanceX, BuildY + BalanceY, BalanceWidth, BalanceHeight);
        into.Begin(1);
        if (View.Now.Own)
            for (int i = Helpers.First; i < Helpers.End; i++)
            {
                into.In(i);
                Put(into, HomeInfoSpot.Remove, ListX + RemoveX, Helpers.YOf(i) + RemoveY, RemoveWidth, RemoveHeight, i, thing: View.Helpers[i].GetHashCode());
            }
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((HomeInfoSpot)hit.Part)
        {
            case HomeInfoSpot.Fold: View.Toggle(); break;
            case HomeInfoSpot.Edit: View.Edit(); break;
            case HomeInfoSpot.Report: View.TellAuthority(); break;
            case HomeInfoSpot.Vote: View.Vote(); break;
            case HomeInfoSpot.Bank: View.CallFor(HomeInfoView.Call.Bank); break;
            case HomeInfoSpot.Doctor: View.CallFor(HomeInfoView.Call.Doctor); break;
            case HomeInfoSpot.Book: View.OpenBook(); break;
            case HomeInfoSpot.Leave: View.Leave(); break;
            case HomeInfoSpot.Balance: View.SetBudget(); break;
            case HomeInfoSpot.Remove: View.Remove(hit.Index); break;
        }
    }

    // somebody else's house has neither button
    protected override bool Runs => View.Waits && View.Now.Form == HomeInfoDialogController.Form.Self;
    protected override void Run(double dt) { if (View.Pass((float)dt)) Mark(Clocks); }

    public override (int Part, int Index) PadFirst => ((int)HomeInfoSpot.Fold, 0);

    /// <summary>What a part says about itself: its text and where the text stands to it.</summary>
    public (string Key, int Align)? TipOf(PlaceHit hit) => (HomeInfoSpot)hit.Part switch
    {
        HomeInfoSpot.Fold => ("$s_tooltip_homeinfo_minimize", 8),
        HomeInfoSpot.Edit => ("$s_home_info_tooltip_btn_notice_modify", 7),
        HomeInfoSpot.Report => ("$s_home_info_tooltip_btn_report", 5),
        HomeInfoSpot.Vote => ("$s_home_info_tooltip_btn_recommend", 5),
        HomeInfoSpot.Bank => ("$s_gamemenu_btn_homebank_tooltip", 5),
        HomeInfoSpot.Doctor => ("$s_gamemenu_btn_homedoctor_tooltip", 5),
        HomeInfoSpot.Book => ("$s_home_info_tooltip_btn_visitors_book", 5),
        HomeInfoSpot.Leave => ("$s_home_info_tooltip_btn_homeleave", 5),
        HomeInfoSpot.Balance => ("$s_home_info_tooltip_btn_housing_balance", 5),
        _ => null,
    };
}

/// <summary>The home's info panel drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="HomeInfoDialogController"/> as the movie's callbacks do.</summary>
public sealed class HomeInfoWindowHost : PlacedWindowHost
{
    public readonly HomeInfoWindow Window;

    public HomeInfoWindowHost(HomeInfoDialogController c) : this(c, new HomeInfoWindow(new HomeInfoView())) { }

    HomeInfoWindowHost(HomeInfoDialogController c, HomeInfoWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
        window.Resized = Resize;
    }

    protected override bool Fits => true;
    /// <summary>It is a part of the display: the pad's focus comes to it only when it is asked for.</summary>
    protected override bool PadEntersByItself => false;

    protected override void ShowTooltip(in Place at)
    {
        if (at.Off || Window.TipOf(at.Hit) is not var (key, align)) return;
        // the original's vote button is placed by its middle, and so is its text
        double half = (HomeInfoSpot)at.Part == HomeInfoSpot.Vote ? 10 : 0;
        TextTooltip(Localize(key), at.X + half, at.Y + half, at.Width, at.Height, align);
    }
}
