using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the creation guide's window.</summary>
public enum GuideMovieSpot { None, Body, Bar, Close, Up, Down, Thumb, Track }

/// <summary>
/// The film of the character creation drawn by the engine (the places of the movie uiguidemoviedialog). It is modal: the window is as large as
/// the stage, dark around the film, and nothing under it is pressed.
/// </summary>
public sealed class GuideMovieWindow : PlacedWindow
{
    /// <summary>The stage the movie is made for, and the film's frame on it.</summary>
    public const double StageWidth = 1920, StageHeight = 1080, FrameWidth = 1620, FrameHeight = 954;
    /// <summary>The film in its frame, 16 to 9.</summary>
    public const double FilmX = 13, FilmY = 51, FilmWidth = 1594, FilmHeight = 896.625;
    public const double CloseX = 1590, CloseY = 10, CloseWidth = 26, CloseHeight = 27;
    /// <summary>What stays free beside the frame on a small stage.</summary>
    const double Around = 10;

    static readonly PressSounds sounds = PressSounds.Of(
        (GuideMovieSpot.None, "nothing"), (GuideMovieSpot.Body, "the film"), (GuideMovieSpot.Bar, "the window stays in the middle"),
        (GuideMovieSpot.Up, "there is no list"), (GuideMovieSpot.Down, "there is no list"), (GuideMovieSpot.Thumb, "there is no list"), (GuideMovieSpot.Track, "there is no list"));
    public static PressSounds PartSounds => sounds;

    public GuideMovieView View { get; }
    public GuideMovieWindow(GuideMovieView view) : base(0)
    {
        View = view;
        view.Moved = () => Relay(PlacedMarks.All);
        view.Captioned = () => Mark(PlacedMarks.Content);
    }

    public override double Width => View.Stage.Width;
    public override double Height => View.Stage.Height;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    /// <summary>The upper left corner of the film's frame.</summary>
    public (double X, double Y) Corner => (Math.Round((Width - FrameWidth) / 2), Math.Round((Height - FrameHeight) / 2));

    protected override void Lay(PlaceList into)
    {
        var (x, y) = Corner;
        into.Add((int)GuideMovieSpot.Close, 0, x + CloseX, y + CloseY, CloseWidth, CloseHeight);
    }
    protected override void Click(PlaceHit hit, bool shift) { }
    public override (int Part, int Index) PadFirst => ((int)GuideMovieSpot.Close, 0);

    /// <summary>The scale of the window on a stage: its own size, larger on a tall stage as the creation is, smaller where it does not fit.</summary>
    public static double Scale(double stageWidth, double stageHeight) =>
        Math.Min(Math.Min(stageWidth / (FrameWidth + 2 * Around), stageHeight / (FrameHeight + 2 * Around)), Math.Max(1, CharacterListController.StageScale(stageHeight)));
}

public sealed class GuideMovieWindowHost : PlacedWindowHost
{
    public readonly GuideMovieWindow Window;
    public GuideMovieWindowHost(GuideMovieDialogController controller) : this(controller, new GuideMovieWindow(new GuideMovieView())) { }
    GuideMovieWindowHost(GuideMovieDialogController controller, GuideMovieWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        window.CloseAsked = window.View.Leave;
        window.View.Moved += Resize;
        controller.Native = window.View;
    }
    protected override (double Open, double Close)? FadeOnly => (0.25, 0.2);
}

/// <summary>The film on a phone: as large as the screen lets it be, with the way out beside it, or on its corner where there is no room beside it.</summary>
public sealed class PhoneGuideMovieWindow : PhoneWindow
{
    public const int LayoutWidth = 2200;
    const string CloseIcon = "close";
    public static readonly string[] Pictures = [CloseIcon];

    /// <summary>The page and its host, joined to the film's controller.</summary>
    public static (PhoneWindowHost Host, PhoneWindow Page) For(GuideMovieDialogController controller, PhoneKit kit)
    {
        var page = new PhoneGuideMovieWindow(kit, new GuideMovieView());
        return (new PhoneGuideMovieHost(controller, page), page);
    }

    public readonly GuideMovieView View;
    /// <summary>Gives the text of a key in the player's language.</summary>
    public Func<string, string> Translate = static k => k;
    readonly PhoneArea stage, caption, leave;
    readonly PhoneRect film, close;

    public PhoneGuideMovieWindow(PhoneKit kit, GuideMovieView view) : base(kit)
    {
        View = view;
        int left = M.SafeLeft, wide = M.SafeRight - left, high = M.SafeBottom - M.SafeTop, side = M.Button;
        int width = Math.Min(wide, high * 16 / 9), height = width * 9 / 16;
        // the film moves aside for the button as far as it can
        int free = wide - width, beside = side + M.Gap;
        film = new PhoneRect(left + (free >= 2 * beside ? free / 2 : Math.Max(0, free - beside)), M.SafeTop + (high - height) / 2, width, height);
        close = new PhoneRect(Math.Min(M.SafeRight - side, film.Right + M.Gap), M.SafeTop + (free >= beside ? 0 : M.Gap), side, side);
        stage = AddArea("film", 0, 0);
        stage.Look = PhoneLook.None;
        stage.Box = new PhoneRect(0, 0, M.Screen.Width, M.Screen.Height);
        caption = AddArea("caption", 0, 0);     // over the film
        caption.Look = PhoneLook.None;
        int foot = M.Text(CaptionSize) * 3;     // two lines and the rim under them
        caption.Box = new PhoneRect(film.X, film.Bottom - foot, film.W, foot);
        leave = AddArea("leave", 0, 0);         // over the film too, which has no room beside it on most screens
        leave.Look = PhoneLook.None;
        leave.Box = close;
        view.CentredSize = (M.Screen.Width, M.Screen.Height);
        view.CoversStage = true;
        view.Back = StepBack;
        view.Moved = MarkAll;
        view.Captioned = () => Mark(caption);
    }

    protected override bool Framed => false;
    protected override PhoneRect Covers => stage.Box;
    protected override void AskClose() => View.Leave();
    public void Closed() => Rest();
    public override (PhoneArea Area, PhoneRect Box, string Movie)? Film => (stage, film, View.Film);

    const int CaptionSize = 72;

    /// <summary>The caption stands in the middle at the film's foot, white in a black line as the subtitles are.</summary>
    void BuildCaption()
    {
        if (View.Words(Translate) is not { Length: > 0 } s) return;
        int size = M.Text(CaptionSize), line = PhoneKit.LinePitch(size), n = 0;
        var lines = Kit.Wrap([new PhoneRun(s, PhoneKit.White)], size, film.W - 2 * M.Gap);
        int y = film.Bottom - M.S(40) - lines.Count * line;
        foreach (var runs in lines)
        {
            string text = string.Concat(runs.Select(static r => r.Text)).Trim();
            var p = new PhonePart { Name = "caption " + n++, Kind = PhoneKind.Text, Look = PhoneLook.None, Box = new PhoneRect(film.X, y, film.W, line) };
            p.Texts.Add(new PhoneText(text, size, PhoneKit.White, film.X + film.W / 2, y + line / 2, PhoneAlign.Middle, M.S(6)));
            caption.Parts.Add(p);
            y += line;
        }
    }

    protected override void Build(PhoneArea area)
    {
        if (area == caption) BuildCaption();
        if (area == leave) leave.Parts.Add(Kit.Button("close", close, null, View.Leave, icon: CloseIcon, iconHeight: M.S(56), row: "head"));
        if (area != stage) return;
        var ground = new PhonePart { Name = "ground", Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = stage.Box };
        ground.Icons.Add(new PhoneIcon(PhoneIcon.Fill, stage.Box, 0x000000));
        stage.Parts.Add(ground);
    }
}

sealed class PhoneGuideMovieHost : PhoneWindowHost
{
    readonly GuideMovieDialogController controller;
    readonly PhoneGuideMovieWindow page;
    public PhoneGuideMovieHost(GuideMovieDialogController controller, PhoneGuideMovieWindow page) : base(controller.Movie, page, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, this.page) = (controller, page);
        page.View.Opening = Build;
        page.View.Report = (name, args) => Send(name, args);
        page.Translate = Localize;
        controller.Native = page.View;
    }
    protected override (double Open, double Close)? FadeOnly => (0.25, 0.2);
    protected override void Built(Ms2.Avm2.Flash.AsMovieClip e) => page.MarkAll();
    public override void Release()
    {
        if (controller.Native == page.View) controller.Native = null;
        page.Closed();
    }
}
