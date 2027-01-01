using Ms2.Ui.Pad;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>One fighter of the guild battle's top window: the left side's three come first, then the right side's.</summary>
public sealed class PvpGuildFighter
{
    internal PvpGuildFighter(int index) => Index = index;
    public int Index { get; }
    public bool Left => Index < PvpGuildTeamView.Side;
    /// <summary>A place without a fighter shows only its dark ground.</summary>
    public bool Shown { get; internal set; }
    public string Name { get; internal set; } = "";
    public int Job { get; internal set; }
    /// <summary>The camera can be pressed: not while the own character fights.</summary>
    public bool CameraOn { get; internal set; }
    /// <summary>The camera is with this fighter.</summary>
    public bool Watched { get; internal set; }
    public GuildHpBar Bar { get; } = new();
}

/// <summary>What the guild battle's top window (0x4ec4) shows, and its two presses. The window with a mouse and the phone's card draw the
/// same one.</summary>
public sealed class PvpGuildTeamView : WindowView
{
    public const int Side = 3;
    /// <summary>Four digits, minutes and seconds.</summary>
    public const int Digits = 4;

    /// <summary>Something else is shown.</summary>
    public Action Moved = static () => { };
    /// <summary>Only the time or a fighter's hp is another: the rest stands as it is drawn.</summary>
    public Action Ran = static () => { };
    /// <summary>A fighter's camera: watch, or stop watching.</summary>
    public Action<string> Observe = static _ => { };
    /// <summary>A fighter's menu, at a place on the stage.</summary>
    public Action<double, double, string> Menu = static (_, _, _) => { };

    public PvpGuildFighter[] Fighters { get; } = [.. Enumerable.Range(0, 2 * Side).Select(static i => new PvpGuildFighter(i))];
    public string LeftGuild { get; private set; } = "";
    public string RightGuild { get; private set; } = "";
    public string LeftMark { get; private set; } = "";
    public string RightMark { get; private set; } = "";
    /// <summary>The round's words: before any round is told the first one, as the movie's own field has it.</summary>
    public string Round { get; private set; } = "ROUND 1";
    public int LeftScore { get; private set; }
    public int RightScore { get; private set; }
    /// <summary>The time left, "mmss".</summary>
    public string Time { get; private set; } = "0000";
    /// <summary>Little time is left: the clock is red.</summary>
    public bool Busy { get; private set; }

    public void ShowGuilds(string left, string right)
    {
        if (left == LeftGuild && right == RightGuild) return;
        (LeftGuild, RightGuild) = (left, right);
        Moved();
    }

    public void ShowMark(bool left, string path)
    {
        path ??= "";
        if (path == (left ? LeftMark : RightMark)) return;
        if (left) LeftMark = path; else RightMark = path;
        Moved();
    }

    public void ShowRound(string text)
    {
        if (text == Round) return;
        Round = text;
        Moved();
    }

    public void ShowScores(int left, int right)
    {
        if (left == LeftScore && right == RightScore) return;
        (LeftScore, RightScore) = (left, right);
        Moved();
    }

    public void ShowTime(string time, bool busy)
    {
        if (time == Time && busy == Busy) return;
        (Time, Busy) = (time, busy);
        Ran();
    }

    public void ShowFighter(PvpGuildFighter f, string name, int job, long hp, long max)
    {
        (f.Shown, f.Name, f.Job) = (true, name ?? "", job);
        f.Bar.Come(ShareOf(hp, max));
        Moved();
    }

    public void ShowHp(PvpGuildFighter f, long hp, long max)
    {
        double share = ShareOf(hp, max);
        if (share == f.Bar.Share) return;
        f.Bar.Set(share);
        Ran();
    }

    public void ShowCamera(PvpGuildFighter f, bool on, bool watched)
    {
        if (on == f.CameraOn && watched == f.Watched) return;
        (f.CameraOn, f.Watched) = (on, watched);
        Moved();
    }

    /// <summary>Empties a place. Its bar keeps the share it had.</summary>
    public void Hide(PvpGuildFighter f)
    {
        if (!f.Shown) return;
        (f.Shown, f.Name, f.Job, f.CameraOn, f.Watched) = (false, "", 0, false, false);
        Moved();
    }

    static double ShareOf(long hp, long max) => max <= 0 ? 0 : Math.Clamp(hp / (double)max, 0, 1);
}

public enum PvpGuildTeamSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Camera, Name }

/// <summary>The guild battle's top window as a window with a mouse draws it (the movie uipvpguildteamdialog, 1074 wide).</summary>
public sealed class PvpGuildTeamWindow : PlacedWindow
{
    public const double Wide = 1074, High = 144;
    /// <summary>Where the rows stand: the first of each side, and how far the next is below.</summary>
    public const double LeftX = 105, RightX = 650, RowY = 9, RowStep = 30;
    const double LeftCamera = -1, RightCamera = 284, CameraY = -1, CameraWide = 36, CameraHigh = 38;
    const double LeftName = 77, RightName = 46, NameY = 9, NameWide = 200, NameHigh = 24;
    static readonly PressSounds sounds = PressSounds.Of((PvpGuildTeamSpot.None, "nothing"), (PvpGuildTeamSpot.Body, "the panel"),
        (PvpGuildTeamSpot.Name, "a name: only the right button does something"));

    /// <summary>The turning digits of the clock.</summary>
    public readonly ClockDigits Clock = new(PvpGuildTeamView.Digits);
    /// <summary>Goes up whenever a letter of the clock is another.</summary>
    public int Letters { get; private set; }
    const string NoTime = "0000";
    double time;
    bool timed;

    public PvpGuildTeamView View { get; }
    public PvpGuildTeamWindow(PvpGuildTeamView view)
    {
        View = view;
        (view.CentredSize, view.LeftOfMiddle) = ((Wide, High), 61);
        view.Moved = () => Relay(PlacedMarks.Content);
        view.Ran = Follow;
        Clock.Stand(view.Time);
        timed = view.Time != NoTime;
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    /// <summary>The corner of a fighter's row.</summary>
    public static (double X, double Y) RowOf(int index) => (index < PvpGuildTeamView.Side ? LeftX : RightX, RowY + index % PvpGuildTeamView.Side * RowStep);

    void Follow()
    {
        // the first time stands; every later one turns the digits that change
        if (timed) Clock.Set(View.Time); else Clock.Stand(View.Time);
        timed = timed || View.Time != NoTime;
        Letters++;
        Mark(PlacedMarks.Own);
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        foreach (var f in View.Fighters)
        {
            if (!f.Shown) continue;
            var (x, y) = RowOf(f.Index);
            into.Add((int)PvpGuildTeamSpot.Name, f.Index, x + (f.Left ? LeftName : RightName), y + NameY, NameWide, NameHigh, pad: false);
            into.Add((int)PvpGuildTeamSpot.Camera, f.Index, x + (f.Left ? LeftCamera : RightCamera), y + CameraY, CameraWide, CameraHigh, off: !f.CameraOn);
        }
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        if ((PvpGuildTeamSpot)hit.Part == PvpGuildTeamSpot.Camera && Of(hit) is { CameraOn: true } f) View.Observe(f.Name);
    }

    public override bool Chosen(PlaceHit hit) => (PvpGuildTeamSpot)hit.Part == PvpGuildTeamSpot.Camera && Of(hit) is { Watched: true };
    public override bool HasRightClick(PlaceHit hit) => (PvpGuildTeamSpot)hit.Part == PvpGuildTeamSpot.Name && Of(hit) != null;
    protected override void RightClick(PlaceHit hit, double x, double y)
    {
        if (!HasRightClick(hit)) return;
        (x, y) = OnStage(x, y);
        View.Menu(x, y, Of(hit).Name);
    }

    PvpGuildFighter Of(PlaceHit hit) => hit.Index >= 0 && hit.Index < View.Fighters.Length && View.Fighters[hit.Index] is { Shown: true } f ? f : null;

    // ---- the clock's digits and the bars

    bool BarsMove { get { foreach (var f in View.Fighters) if (f.Bar.Moving) return true; return false; } }
    protected override bool Runs => Clock.Turning || BarsMove || base.Runs;

    protected override void Run(double dt)
    {
        base.Run(dt);
        foreach (var f in View.Fighters) f.Bar.Run(dt);
        bool letters = false;
        time = Math.Min(time + dt, 1);
        for (; time >= Step - 1e-9; time -= Step) letters |= Clock.Tick();
        if (!Clock.Turning) time = 0;
        if (letters) Letters++;
        Mark(PlacedMarks.Own);
    }
    const double Step = 1 / 60.0;

    public override (int Part, int Index) PadFirst => ((int)PvpGuildTeamSpot.Camera, 0);
    /// <summary>The cameras are higher than their rows and lie over each other: a pad goes from row to row.</summary>
    public override (double X, double Y, double Width, double Height) PadBox(in Place p)
        => (PvpGuildTeamSpot)p.Part == PvpGuildTeamSpot.Camera ? (p.X, p.Y - CameraY, p.Width, RowStep) : base.PadBox(p);
    public override string PadWord(PlaceHit hit) => (PvpGuildTeamSpot)hit.Part == PvpGuildTeamSpot.Camera ? Of(hit)?.Name : null;
}

public sealed class PvpGuildTeamWindowHost : PlacedWindowHost
{
    public readonly PvpGuildTeamWindow Window;
    protected override bool Fits => true;
    public PvpGuildTeamWindowHost(PvPGuildTeamDialogController c, PvpGuildTeamView view, Action released) : this(c, new PvpGuildTeamWindow(view), released) { }
    PvpGuildTeamWindowHost(PvPGuildTeamDialogController c, PvpGuildTeamWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }
}

/// <summary>The guild battle on a phone: a card at the top with the round, the time and the scores, and under them the six fighters. While
/// the own character fights nothing on it takes a finger; who only watches taps a fighter for the camera and holds one for the menu.</summary>
public sealed class PhonePvpGuildTeamCard : PhoneCardWindow
{
    public const int LayoutWidth = 2300;
    const uint FillTone = 0xb8432a, LowTone = 0xff8a1e, LostTone = 0x5a6472;
    const int CellWide = 372, ClockSize = 60, NameSize = 36, RoundSize = 34;

    public PvpGuildTeamView View { get; }
    public override WindowView Shown => View;
    /// <summary>A place on the screen as one on the stage of the dialogs.</summary>
    public Func<double, double, (double X, double Y)> OnStage = static (x, y) => (x, y);

    public PhonePvpGuildTeamCard(PhoneKit kit, PvpGuildTeamView view) : base(kit)
    {
        View = view;
        Take(view);
        view.Moved = view.Ran = Renew;
        // what stands on the page stands still: a card has no digits or bars that run
        foreach (var f in view.Fighters) f.Bar.Settle();
    }

    public override void Start() => Renew();

    bool Tapped { get { foreach (var f in View.Fighters) if (f.CameraOn) return true; return false; } }
    int Line(double letters) => PhoneKit.LinePitch(M.Text(letters));
    int HeadHigh => Line(ClockSize) + Line(NameSize) + M.Gap;
    int BarLine => M.S(40);
    int CellHigh => Tapped ? Math.Max(M.Button, Line(NameSize) + BarLine + 3 * M.Gap) : Line(NameSize) + BarLine + 3 * M.Gap / 2;

    /// <summary>How many places of the fuller side are taken: between two rounds nobody stands there, and the card is only its head.</summary>
    int Rows { get { int rows = 0; foreach (var f in View.Fighters) if (f.Shown) rows = Math.Max(rows, f.Index % PvpGuildTeamView.Side + 1); return rows; } }

    /// <summary>The six in one row; three over each other on each side, where the screen has no room for that; and the head alone beside
    /// the card of the revival, which leaves no room for the fighters.</summary>
    protected override int Shapes => 3;
    protected override int Spare => 1;
    protected override bool Yields => true;
    protected override (int W, int H) SizeOf(int shape) => shape switch
    {
        0 => (6 * M.S(CellWide) + 9 * M.Gap, High(Math.Min(Rows, 1))),
        1 => (2 * M.S(CellWide) + 4 * M.Gap, High(Rows)),
        _ => (2 * M.S(CellWide) + 4 * M.Gap, High(0)),
    };
    int High(int rows) => HeadHigh + M.Gap + rows * (CellHigh + M.Gap);

    protected override void BuildCard(PhoneRect box)
    {
        Head(new PhoneRect(box.X, box.Y, box.W, HeadHigh));
        if (Shape == 2) return;
        int g = M.Gap, wide = M.S(CellWide), top = box.Y + HeadHigh;
        foreach (var f in View.Fighters)
        {
            int n = f.Index % PvpGuildTeamView.Side;
            var at = Shape == 0
                ? new PhoneRect(f.Left ? box.X + n * (wide + g) : box.Right - (PvpGuildTeamView.Side - n) * (wide + g) + g, top, wide, CellHigh)
                : new PhoneRect(f.Left ? box.X : box.Right - wide, top + n * (CellHigh + g), wide, CellHigh);
            if (f.Shown) Cell(f, at);
        }
    }

    void Head(PhoneRect at)
    {
        int g = M.Gap, size = M.Text(ClockSize), first = at.Y + Line(ClockSize) / 2, second = at.Y + Line(ClockSize) + Line(NameSize) / 2, centre = at.X + at.W / 2;
        string time = string.Concat(View.Time.AsSpan(0, 2), ":", View.Time.AsSpan(2, 2));
        int clock = (int)Math.Ceiling(Kit.Width("00:00", size)), left = centre - clock / 2 - 2 * g, right = centre + clock / 2 + 2 * g, mark = Line(ClockSize) - g / 2;
        Area.Parts.Add(Kit.Text("time", time, size, View.Busy ? PhoneKit.Bad : PhoneKit.White, centre, first, PhoneAlign.Middle, clock));
        int l = Score("left score", View.LeftScore, left, PhoneAlign.Right), r = Score("right score", View.RightScore, right, PhoneAlign.Left);
        Mark("left mark", View.LeftMark, left - l - 2 * g - mark);
        Mark("right mark", View.RightMark, right + r + 2 * g);
        int round = (int)Math.Ceiling(Kit.Width(View.Round, M.Text(RoundSize))), half = (at.W - round) / 2 - 3 * g;
        if (round > 0) Area.Parts.Add(Kit.Text("round", View.Round, M.Text(RoundSize), PhoneKit.Quiet, centre, second, PhoneAlign.Middle, round));
        Area.Parts.Add(Kit.Text("left guild", View.LeftGuild, M.Text(NameSize), PhoneKit.White, centre - round / 2 - 2 * g, second, PhoneAlign.Right, half));
        Area.Parts.Add(Kit.Text("right guild", View.RightGuild, M.Text(NameSize), PhoneKit.White, centre + round / 2 + 2 * g, second, PhoneAlign.Left, half));

        int Score(string name, int score, int x, PhoneAlign align)
        {
            string s = Number(score);
            int w = (int)Math.Ceiling(Kit.Width(s, size));
            Area.Parts.Add(Kit.Text(name, s, size, PhoneKit.White, x, first, align, w));
            return w;
        }
        void Mark(string name, string path, int x)
        {
            if (path.Length > 0) Area.Parts.Add(Picture(name, new PhoneRect(x, first - mark / 2, mark, mark), path));
        }
    }

    void Cell(PvpGuildFighter f, PhoneRect at)
    {
        string name = "fighter " + Id(f.Index + 1);
        int g = M.Gap, sign = BarLine, inner = at.H - Line(NameSize) - g - BarLine, top = at.Y + inner / 2, low = top + Line(NameSize) + g, x = at.X + g, wide = at.W - 2 * g;
        var bar = new PhoneRect(x + sign + g, low + (BarLine - M.S(24)) / 2, wide - sign - g, M.S(24));
        int full = (int)Math.Round(bar.W * f.Bar.Share);
        if (f.CameraOn)
        {
            var card = Card(name + " camera", at, () => View.Observe(f.Name), f.Watched ? PhoneLook.Yellow : PhoneLook.Card);
            card.Key = f.Name;
            card.Hold = () => { var (sx, sy) = OnStage(LastTap.X, LastTap.Y); View.Menu(sx, sy, f.Name); };
            Area.Parts.Add(card);
        }
        Area.Parts.Add(Kit.Text(name, f.Name, M.Text(NameSize), f.Watched ? 0x201a08 : PhoneKit.White, x, top + Line(NameSize) / 2, width: wide));
        Area.Parts.Add(Picture(name + " job", new PhoneRect(x, low, sign, sign), PvpGuildJobs.Phone(f.Job), f.Watched ? 0x201a08u : 0xffffff));
        var hp = Picture(name + " hp", bar, PhoneIcon.Fill, LostTone);
        if (full > 0) hp.Icons.Add(new PhoneIcon(PhoneIcon.Fill, bar with { W = full }, f.Bar.Low ? LowTone : FillTone));
        Area.Parts.Add(hp);
    }

    static PhonePart Picture(string name, PhoneRect at, string picture, uint tone = 0xffffff)
    {
        var p = new PhonePart { Name = name, Kind = PhoneKind.Picture, Box = at };
        p.Icons.Add(new PhoneIcon(picture, at, tone));
        return p;
    }
}

/// <summary>The card on the stage of the dialogs: a fighter's menu opens where the finger was.</summary>
public sealed class PhonePvpGuildTeamHost : PhoneProgressHost
{
    (double X, double Y, double Scale) stage = (0, 0, 1);

    public PhonePvpGuildTeamHost(PvPGuildTeamDialogController c, PhonePvpGuildTeamCard card) : base(c, card, () => { if (c.Native == card.View) c.Native = null; })
    {
        card.OnStage = (x, y) => ((x - stage.X) / stage.Scale, (y - stage.Y) / stage.Scale);
        c.Native = card.View;
    }

    protected override void Placed(double x, double y, double scale) => stage = (x, y, scale);
}

/// <summary>The jobs' signs of the guild battle, the ones of the party's list.</summary>
public static class PvpGuildJobs
{
    public const string Symbol = "export_job_icon_party_and_guild";
    const string Prefix = "commonjobicon#" + Symbol + "@";
    public static readonly string[] Pictures = [.. PvpJobs.All.Select(Phone)];
    /// <summary>The label of a job's sign. A beginner has the laurels here already (measured on the original).</summary>
    public static string Label(int job) => PvpJobs.Label(job == 10 ? 11 : job);
    public static string Phone(int job) => Prefix + Label(job) + ":all";
}
