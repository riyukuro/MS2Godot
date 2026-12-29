using System.Globalization;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the job page.</summary>
public enum JobChoiceSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Job, Create, Back }

/// <summary>
/// The job page of the character creation drawn by the engine (the places of the movie uicharactercreateselectdialog). It lies over the
/// whole stage: its parts stand round the middle, the way back in the lower left corner.
/// </summary>
public sealed class JobChoiceWindow : PlacedWindow
{
    /// <summary>The stage the movie is made for.</summary>
    public const double StageWidth = 1920, StageHeight = 1080;
    public const double TabX = 260, TabY = 39, TabWidth = 174, TabHeight = 106, TabPitch = 177, RowPitch = 107;
    public const double CreateX = 851, CreateY = 873, CreateWidth = 218, CreateHeight = 69;
    /// <summary>The film of the shown job.</summary>
    public const double FilmX = 265, FilmY = 544, FilmWidth = 500, FilmHeight = 312;
    public const double CornerX = 20.6, CornerSize = 75, CornerBelow = 19;
    /// <summary>More jobs than these stand in two rows, one above and one below in turn.</summary>
    public const int OneRow = 6;
    /// <summary>What has to stay on a small stage.</summary>
    const double LeastWidth = 1440, LeastHeight = 1020;

    static readonly PressSounds sounds = PressSounds.Of(
        (JobChoiceSpot.None, "nothing"), (JobChoiceSpot.Body, "the page"), (JobChoiceSpot.Bar, "the page has no title bar"), (JobChoiceSpot.Close, "the way out is the back button"),
        (JobChoiceSpot.Up, "there is no list"), (JobChoiceSpot.Down, "there is no list"), (JobChoiceSpot.Thumb, "there is no list"), (JobChoiceSpot.Track, "there is no list"));
    public static PressSounds PartSounds => sounds;

    public JobChoiceView View { get; }
    public JobChoiceWindow(JobChoiceView view) : base(0)
    {
        View = view;
        view.Moved = () => Relay(PlacedMarks.All);
    }

    public override double Width => View.Stage.Width;
    public override double Height => View.Stage.Height;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    /// <summary>Where the movie's stage begins on this one.</summary>
    public (double X, double Y) Corner => ((Width - StageWidth) / 2, (Height - StageHeight) / 2);
    public (double X, double Y) BackAt => (CornerX, Height - CornerBelow - CornerSize);

    /// <summary>The place of a job's tab: with few jobs they are all in the lower row.</summary>
    public (double X, double Y) TabAt(int job)
    {
        var (x, y) = Corner;
        bool two = View.Jobs.Count > OneRow;
        return (x + TabX + (two ? job / 2 : job) * TabPitch, y + TabY + (two && job % 2 == 0 ? 0 : RowPitch));
    }

    protected override void Lay(PlaceList into)
    {
        for (int i = 0; i < View.Jobs.Count; i++)
        {
            var (x, y) = TabAt(i);
            into.Add((int)JobChoiceSpot.Job, i, x, y, TabWidth, TabHeight, View.Jobs[i].JobCode, off: !View.Jobs[i].Enabled);
        }
        var (left, top) = Corner;
        into.Add((int)JobChoiceSpot.Create, 0, left + CreateX, top + CreateY, CreateWidth, CreateHeight, off: !View.CanCreate);
        var (backX, backY) = BackAt;
        into.Add((int)JobChoiceSpot.Back, 0, backX, backY, CornerSize, CornerSize);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((JobChoiceSpot)hit.Part)
        {
            case JobChoiceSpot.Job: View.Pick(hit.Index); break;
            case JobChoiceSpot.Create: View.Create(); break;
            case JobChoiceSpot.Back: View.Leave(); break;
        }
    }

    public override (int Part, int Index) PadFirst => View.Chosen >= 0 ? ((int)JobChoiceSpot.Job, View.Chosen) : ((int)JobChoiceSpot.Back, 0);
    public override bool HasTabs => View.Jobs.Count > 1;
    public override bool StepTab(int by) => View.Step(by);

    /// <summary>The scale of the page on a stage: its own size, larger on a tall stage as the character list is, smaller where its parts do not fit.</summary>
    public static double Scale(double stageWidth, double stageHeight) =>
        Math.Min(Math.Max(1, CharacterListController.StageScale(stageHeight)), Math.Min(stageWidth / LeastWidth, stageHeight / LeastHeight));
}

public sealed class JobChoiceWindowHost : PlacedWindowHost
{
    public readonly JobChoiceWindow Window;
    public JobChoiceWindowHost(CharacterCreateSelectController controller) : this(controller, new JobChoiceWindow(new JobChoiceView())) { }
    JobChoiceWindowHost(CharacterCreateSelectController controller, JobChoiceWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        window.CloseAsked = window.View.Leave;
        window.View.Moved += Resize;
        controller.Native = window.View;
    }
    protected override (double Open, double Close)? FadeOnly => (0.4, 0.25);
}

/// <summary>
/// The job page on a phone: every job on a card at the left, all seen at once; the shown one's name, film and words beside them, its
/// picture and the way on at the right. A tap on a card shows the job, only the button goes on.
/// </summary>
public sealed class PhoneJobChoiceWindow : PhoneWindow
{
    public const int LayoutWidth = 2200;
    const string Movie = "uicharactercreateselectdialog#UICharacterCreateSelectDialog_fla.", Tab = Movie + "tab_chsel_image_15@", Portrait = Movie + "bg_characterimage_7@", BackIcon = "component_v1#export_lobbyicon_exit:alpha";
    /// <summary>The jobs with a picture in every version of the game's files; the first job's tab is the first picture.</summary>
    static readonly int[] drawn = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110];
    const string Beginner = Tab + "0";
    public static readonly string[] Pictures = [BackIcon, Beginner, .. drawn.Select(TabOf)];
    /// <summary>The jobs' large pictures, 13 MB of them: no window of the field shows one.</summary>
    public static readonly string[] Portraits = [.. drawn.Select(PortraitOf)];
    const int Columns = 3;
    const uint Ground = 0x07090c, Soft = 0xc4c9d0, Dimmed = 0x606060;

    static string Label(int job) => "_" + (job * 10).ToString(CultureInfo.InvariantCulture);
    static string TabOf(int job) => job == 1 ? Beginner : Array.IndexOf(drawn, job) >= 0 ? Tab + Label(job) : null;
    static string PortraitOf(int job) => Array.IndexOf(drawn, job) >= 0 ? Portrait + Label(job) : null;

    /// <summary>The page and its host, joined to the page's controller.</summary>
    public static (PhoneWindowHost Host, PhoneWindow Page) For(CharacterCreateSelectController controller, PhoneKit kit)
    {
        var page = new PhoneJobChoiceWindow(kit, new JobChoiceView());
        return (new PhoneJobChoiceHost(controller, page), page);
    }

    public readonly JobChoiceView View;
    /// <summary>Gives the text of a "$key" in the player's language.</summary>
    public Func<string, string> Translate = static k => k;
    string T(string key) => Translate(key);

    readonly PhoneArea stage, words;
    readonly PhoneRect cards, about, film;

    public PhoneJobChoiceWindow(PhoneKit kit, JobChoiceView view) : base(kit)
    {
        View = view;
        int edge = M.S(28), g = M.Gap, left = M.SafeLeft, right = M.SafeRight, top = M.SafeTop + edge, bottom = M.SafeBottom - edge, wide = right - left;
        int under = top + M.Button + g;
        cards = new PhoneRect(left, under, Math.Min(wide * 42 / 100, M.S(1240)), bottom - under);
        int x = cards.Right + 3 * g, room = Math.Min(M.S(900), (right - x) * 6 / 10);
        about = new PhoneRect(x, top, room, bottom - top);
        int high = (int)Math.Min(room * JobChoiceWindow.FilmHeight / JobChoiceWindow.FilmWidth, (bottom - under) * 0.52);
        film = new PhoneRect(x, under, (int)(high * JobChoiceWindow.FilmWidth / JobChoiceWindow.FilmHeight), high);
        stage = AddArea("jobs", 0, 0);
        stage.Look = PhoneLook.None;
        stage.Box = new PhoneRect(0, 0, M.Screen.Width, M.Screen.Height);
        words = AddArea("words", 0, 0, list: true);
        words.Look = PhoneLook.Panel;       // the picture reaches behind it
        words.Box = new PhoneRect(x, film.Bottom + g, room, bottom - film.Bottom - g);
        view.CentredSize = (M.Screen.Width, M.Screen.Height);
        view.CoversStage = true;
        view.Back = StepBack;
        view.Moved = MarkAll;
    }

    protected override bool Framed => false;
    protected override PhoneRect Covers => stage.Box;
    protected override void AskClose() => View.Leave();
    public void Closed() => Rest();
    public override (PhoneArea Area, PhoneRect Box, string Movie)? Film => (stage, film, View.Film);

    protected override void Build(PhoneArea area)
    {
        if (area == stage) BuildStage();
        else if (area == words) BuildWords();
    }

    void BuildStage()
    {
        int g = M.Gap;
        var ground = new PhonePart { Name = "ground", Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = stage.Box };
        ground.Icons.Add(new PhoneIcon(PhoneIcon.Fill, stage.Box, Ground));
        stage.Parts.Add(ground);
        var job = View.Job;
        int foot = about.Bottom - M.Foot;
        if (job != null && PortraitOf(job.JobCode) is { } portrait)
        {
            // it stands at the right, over the button; its weapon may reach behind the film
            int from = about.X + about.W / 3, wide = M.Screen.Width - from, high = Math.Min(foot - g - about.Y, (int)(wide / Kit.Shape(portrait)));
            wide = (int)(high * Kit.Shape(portrait));
            var picture = new PhonePart { Name = "picture", Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = new PhoneRect(M.SafeRight - wide, foot - g - high, wide, high) };
            picture.Icons.Add(new PhoneIcon(portrait, picture.Box));
            stage.Parts.Add(picture);
        }
        if (!string.IsNullOrEmpty(job?.Desc)) stage.Parts.Add(new PhonePart { Name = "paper", Kind = PhoneKind.Panel, Look = PhoneLook.Panel, Box = words.Box });
        stage.Parts.Add(Kit.Button("back", new PhoneRect(cards.X, about.Y, M.S(330), M.Button), T("$s_charcreateselect_btn_prev"), View.Leave, size: M.S(44), icon: BackIcon, iconHeight: M.S(56), row: "head"));

        int count = View.Jobs.Count, rows = Math.Max(1, (count + Columns - 1) / Columns), band = Math.Max(M.S(56), M.Text(52));
        int w = (cards.W - (Columns - 1) * g) / Columns, h = Math.Min((cards.H - (rows - 1) * g) / rows, (int)((w - 2 * g) / Kit.Shape(Beginner)) + band + 2 * g);
        for (int i = 0; i < count; i++)
        {
            int index = i;
            var j = View.Jobs[i];
            bool on = View.Chosen == i;
            var box = new PhoneRect(cards.X + i % Columns * (w + g), cards.Y + i / Columns * (h + g), w, h);
            var card = new PhonePart { Name = "job " + j.JobCode.ToString(CultureInfo.InvariantCulture), Kind = PhoneKind.Field, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Clicks = true, Tap = () => View.Pick(index), Chosen = on, Row = "jobs" };
            if (!j.Enabled) card.Why = "";
            if (TabOf(j.JobCode) is { } tab)
            {
                int high = h - band - 2 * g, wide = Math.Min(w - 2 * g, (int)(high * Kit.Shape(tab)));
                high = (int)(wide / Kit.Shape(tab));
                card.Icons.Add(new PhoneIcon(tab, new PhoneRect(box.X + (w - wide) / 2, box.Y + g, wide, high), j.Enabled ? 0xffffff : Dimmed));
            }
            Kit.Put(card, j.Name ?? "", M.Text(42), !j.Enabled ? PhoneKit.OffInk : on ? PhoneKit.Gold : PhoneKit.White, box.X + w / 2, box.Bottom - g / 2 - band / 2, w - 2 * g, align: PhoneAlign.Middle);
            stage.Parts.Add(card);
        }

        if (job != null) stage.Parts.Add(Kit.Text("name", job.Name ?? "", M.Text(72), PhoneKit.Gold, about.X, about.Y + M.Button / 2, width: M.SafeRight - about.X));
        int button = Math.Min(M.S(720), M.SafeRight - about.Right - 2 * g);
        stage.Parts.Add(Kit.Button("create", new PhoneRect(M.SafeRight - button, foot, button, M.Foot), T("$s_charcreateselect_btn_create_char"), View.Create, PhoneLook.Yellow, why: View.CanCreate ? null : "", size: M.S(56), row: "foot"));
    }

    void BuildWords()
    {
        var l = words.List;
        var b = words.Box;
        l.Clear();
        l.Rim = 0;      // lines have no frames that reach out of the view
        int inset = M.S(32);
        l.View = new PhoneRect(b.X + inset, b.Y + inset, b.W - 2 * inset, b.H - 2 * inset);
        int size = M.Text(42), y = 0, n = 0;
        foreach (var runs in PhoneMarkup.Paragraphs(View.Job?.Desc ?? "", Soft))
            y = Kit.Paragraph(l.Parts, "words " + (n++).ToString(CultureInfo.InvariantCulture), runs, size, 0, y, l.View.W);
        l.Row = PhoneKit.LinePitch(size);
        // whole lines at rest; a last one may take half of the margin at the foot
        if (y > l.View.H) l.View = l.View with { H = (l.View.H + inset / 2) / l.Row * l.Row };
        l.Content = y;
        l.Bar = y > l.View.H ? new PhoneRect(b.Right - M.S(16), l.View.Y, M.S(6), l.View.H) : default;
        l.Sized();
    }
}

sealed class PhoneJobChoiceHost : PhoneWindowHost
{
    readonly CharacterCreateSelectController controller;
    readonly PhoneJobChoiceWindow page;
    public PhoneJobChoiceHost(CharacterCreateSelectController controller, PhoneJobChoiceWindow page) : base(controller.Movie, page, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, this.page) = (controller, page);
        page.View.Opening = Build;
        page.View.Report = (name, args) => Send(name, args);
        page.Translate = Localize;
        controller.Native = page.View;
    }
    protected override (double Open, double Close)? FadeOnly => (0.4, 0.25);
    protected override void Built(Ms2.Avm2.Flash.AsMovieClip e) => page.MarkAll();
    public override void Release()
    {
        if (controller.Native == page.View) controller.Native = null;
        page.Closed();
    }
}
