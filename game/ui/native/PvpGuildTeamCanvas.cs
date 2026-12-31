using System;
using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The guild battle's top window, drawn natively: the picture of <see cref="PvpGuildTeamWindow"/>. Every picture is drawn once. What runs
/// (the bars with the line at their end, the light over a low one, the clock's digits and its red beat, the way in) only moves, is cut or
/// is hidden; the letters are written again when they change. The pictures and their motion come from the player's own movie file.
/// </summary>
public sealed partial class PvpGuildTeamCanvas : PvpListCanvas
{
    public const string Movie = "uipvpguildteamdialog";
    const string Dialog = "pvp_guild_team_dialog", Component = "pvp_guild_team_component", ComponentName = "m_pvpGuildTeamComponent";
    const string LeftRow = "pvp_guild_team_left_player", RightRow = "pvp_guild_team_right_player";
    const string BarFill = "pvp_guild_team_bar_hp_left", BarUnder = "pvp_guild_team_bar_hp_under_left", Rage = "/m_rageEffect";
    const string Camera = "pvp_guild_team_btn_observer_camera", ClockSymbol = "pvp_guild_team_MotionTimer", ClockName = "m_combatTimer", Digit = "UIPvPGuildTeamDialog_fla.timer_22";
    const string RowGround = "m_closeBG", PlayerName = "m_playerName", JobPlace = "m_jobCode", RageBar = "m_rageBar", EndLine = "m_line";
    static readonly string[] texts = ["m_roundText", "m_leftGuildScore", "m_rightGuildScore", "m_leftGuildName", "m_rightGuildName"];

    /// <summary>The clock's parts by depth, and the frame of its red ground.</summary>
    const int GroundDepth = 2, HingeDepth = 67, ColonDepth = 71, RedFrame = 10;
    /// <summary>A bar's fill, and the two lights over what a low bar has lost.</summary>
    const int FillDepth = 3, GlowDepth = 2, GlossDepth = 4;
    /// <summary>The frame in which both lights are brightest: they are drawn as they are there.</summary>
    const int Brightest = 30;
    /// <summary>The way in ends here, and the red clock's beat begins here.</summary>
    const int Landed = 20, Beat = 15;

    const float MarkIn = 11, MarkSize = 90, RightMarkX = 973;
    const float LeftBar = 36, RightBar = 1, BarY = 3, RowWide = 282, RowHigh = 28;
    /// <summary>How far the movie's mask lets a full bar reach; an empty one keeps a thin edge.</summary>
    const float BarWide = 283, Edge = 0.93f;
    /// <summary>Where the picture of the bright line ends.</summary>
    const float LineEnd = 7;
    static readonly StringName NodeName = "PvpGuildTeamCanvas";

    /// <summary>One fighter's row: what is drawn in it and where its lights are.</summary>
    sealed class Row
    {
        public PvpGuildFighter Fighter;
        public DrawLayer Empty, Under, Lights, Glow, Gloss, Fill, Low, Line, Words;
        public NativeSweep.Part GlowPath, GlossPath;
        public bool? WasLow, WasAlarm;
        public double Clock;
        public bool Shown;
        public string Name;
        public int Job;
    }

    readonly PvpGuildTeamWindow window;
    readonly PvpGuildTeamView view;
    readonly Row[] rows;
    DrawLayer root, clock, clockGround, words;
    FlipDigits digits;
    (Transform2D Xf, Color Mul)[] ways, comes;
    Transform2D rest;
    double came, beat;
    int cameFrame = -1, beatFrame = -1, letters = -1;
    bool? red;
    bool face;

    public PvpGuildTeamCanvas(PvpGuildTeamWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        window = host.Window;
        view = window.View;
        rows = Array.ConvertAll(view.Fighters, static f => new Row { Fighter = f });
        Name = NodeName;
    }

    static bool Unnamed(string name, string cls) => string.IsNullOrEmpty(name);
    static string RowOf(bool left) => left ? LeftRow : RightRow;
    static (Transform2D Xf, Color Mul)[] ClockWays(NativePictures p) => p.Tracks(Component).Parts.Find(static c => c.Name == ClockName).Frames;
    static (Transform2D Xf, Color Mul)[] WayIn(NativePictures p) => p.Tracks(Dialog).Parts.Find(static c => c.Name == ComponentName).Frames;
    static NativePicture FillOf(NativePictures p, string bar) => p.Part(bar, "fill", Unnamed, 0, Transform2D.Identity, from: FillDepth, to: FillDepth);
    static NativePicture LightOf(NativePictures p, bool left, int depth) => p.Part(RowOf(left) + Rage, "light" + depth, Unnamed, Brightest, Transform2D.Identity, from: depth, to: depth);
    static NativePicture ClockGround(NativePictures p, Transform2D at, bool red) => p.Part(ClockSymbol, "ground", Unnamed, red ? RedFrame : 0, at, to: GroundDepth);
    static NativePicture ClockOver(NativePictures p, Transform2D at) => p.Part(ClockSymbol, "over", Unnamed, 0, at, from: HingeDepth, to: ColonDepth);
    static NativePicture JobOf(NativePictures p, int job) => p.Get(PvpGuildJobs.Symbol, p.FrameOf(PvpGuildJobs.Symbol, PvpGuildJobs.Label(job)));

    public static void Ask(NativePictures p)
    {
        Frame(p, Component);
        WayIn(p);
        foreach (string field in texts) Only(p, Component, field);
        for (int i = 0; i < 2; i++)
        {
            string row = RowOf(i == 0);
            Only(p, row, RowGround); Only(p, row, PlayerName);
            LightOf(p, i == 0, GlowDepth); LightOf(p, i == 0, GlossDepth); p.Tracks(row + Rage);
        }
        FillOf(p, BarFill); FillOf(p, BarUnder); Only(p, BarFill, RageBar); Only(p, BarFill, EndLine);
        foreach (int job in PvpJobs.All) JobOf(p, job);
        var rest = ClockWays(p)[0].Xf;
        ClockGround(p, rest, false); ClockGround(p, rest, true); ClockOver(p, rest);
        FlipDigits.Ask(p, ClockSymbol, Digit, rest, PvpGuildTeamView.Digits);
        Rests(p, Camera);
    }

    /// <summary>The clock's face is a picture of fixed size: its letters stay as large as it is made for.</summary>
    protected override PaintStyle StyleOf(PictureText t) => face ? t.Style : base.StyleOf(t);

    protected override void Make()
    {
        Inside = root = NewLayer();
        base.Make();
        comes = WayIn(pics);
        ways = ClockWays(pics);
        rest = ways[0].Xf;
        foreach (var r in rows) Make(r);
        words = NewLayer();
        clock = NewLayer();
        clockGround = NewLayer(clock);
        digits = new(this, pics, ClockSymbol, Digit, rest, PvpGuildTeamView.Digits, clock);
        var over = NewLayer(clock);
        var top = ClockOver(pics, rest);
        DrawPicture(over, top, Vector2.Zero);
        face = true;
        foreach (var t in top.Texts) DrawText(over, t, t.Initial, Vector2.Zero);
        face = false;
        Come();
    }

    static Vector2 Corner(PvpGuildFighter f) { var (x, y) = PvpGuildTeamWindow.RowOf(f.Index); return At(x, y); }

    void Make(Row r)
    {
        bool left = r.Fighter.Left;
        var at = new Transform2D(0, Corner(r.Fighter) + new Vector2(left ? LeftBar : RightBar, BarY));
        r.Empty = NewLayer();
        DrawPicture(r.Empty, Only(pics, RowOf(left), RowGround), Corner(r.Fighter));
        r.Under = Cut(at);
        DrawPicture(r.Under, FillOf(pics, BarUnder), Vector2.Zero);
        r.Lights = Cut(at);
        RenderingServer.CanvasItemSetCustomRect(r.Lights.Id, true, new Rect2(0, 0, RowWide, RowHigh));
        var paths = pics.Tracks(RowOf(left) + Rage).Parts;
        (r.Glow, r.GlowPath) = (Light(r.Lights, LightOf(pics, left, GlowDepth)), paths.Find(static p => p.Depth == GlowDepth));
        (r.Gloss, r.GlossPath) = (Light(r.Lights, LightOf(pics, left, GlossDepth)), paths.Find(static p => p.Depth == GlossDepth));
        r.Fill = Cut(at);
        DrawPicture(r.Fill, FillOf(pics, BarFill), Vector2.Zero);
        r.Low = Light(r.Fill, Only(pics, BarFill, RageBar));
        r.Line = Light(r.Fill, Only(pics, BarFill, EndLine));
        r.Words = NewLayer();
    }

    DrawLayer Cut(Transform2D at)
    {
        var l = NewLayer();
        RenderingServer.CanvasItemSetTransform(l.Id, at);
        RenderingServer.CanvasItemSetClip(l.Id, true);
        return l;
    }

    DrawLayer Light(DrawLayer inside, NativePicture picture)
    {
        var l = NewLayer(inside, additive: true);
        DrawPicture(l, picture, Vector2.Zero, picture.HasAdd);
        return l;
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var ground = Frame(pics, Component);
        DrawPicture(back, ground, Vector2.Zero);
        foreach (var t in ground.Texts) DrawText(back, t, t.Initial, Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (PvpGuildTeamSpot)p.Part == PvpGuildTeamSpot.Camera ? new(Camera) : null;

    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & PlacedMarks.Content) != 0)
        {
            words.Clear();
            DrawImage(words, view.LeftMark, At(MarkIn, MarkIn), MarkSize, MarkSize);
            DrawImage(words, view.RightMark, At(RightMarkX, MarkIn), MarkSize, MarkSize);
            Say(0, view.Round);
            Say(1, view.LeftScore.ToString(CultureInfo.InvariantCulture));
            Say(2, view.RightScore.ToString(CultureInfo.InvariantCulture));
            Say(3, view.LeftGuild);
            Say(4, view.RightGuild);
            foreach (var r in rows) Write(r, marks == PlacedMarks.All);
        }
        foreach (var r in rows) Pose(r);
        PoseClock(marks == PlacedMarks.All);

        void Say(int field, string text) => One(words, Component, texts[field], text, Vector2.Zero);
    }

    void Write(Row r, bool anew)
    {
        var f = r.Fighter;
        if (!anew && r.Shown == f.Shown && r.Name == f.Name && r.Job == f.Job) return;
        (r.Shown, r.Name, r.Job) = (f.Shown, f.Name, f.Job);
        r.Words.Clear();
        if (!f.Shown) return;
        string row = RowOf(f.Left);
        var at = Corner(f);
        One(r.Words, row, PlayerName, f.Name, at);
        if (Array.IndexOf(PvpJobs.All, f.Job) >= 0) DrawPicture(r.Words, JobOf(pics, f.Job), at + (pics.PlaceOf(row, JobPlace) ?? Vector2.Zero));
    }

    /// <summary>Puts a fighter's bar where it is: nothing is drawn anew.</summary>
    void Pose(Row r)
    {
        var (f, bar) = (r.Fighter, r.Fighter.Bar);
        RenderingServer.CanvasItemSetVisible(r.Empty.Id, !f.Shown);
        RenderingServer.CanvasItemSetVisible(r.Under.Id, f.Shown);
        RenderingServer.CanvasItemSetVisible(r.Fill.Id, f.Shown);
        bool low = f.Shown && bar.Low;
        if (r.WasLow != low)
        {
            r.WasLow = low;
            RenderingServer.CanvasItemSetVisible(r.Low.Id, low);
        }
        bool alarm = f.Shown && bar.Alarm;
        if (r.WasAlarm != alarm)
        {
            (r.WasAlarm, r.Clock) = (alarm, 0);
            RenderingServer.CanvasItemSetVisible(r.Lights.Id, alarm);
            PoseLights(r);
        }
        if (!f.Shown) return;
        float fill = Math.Max(Edge, BarWide * (float)bar.Fill), under = Math.Max(Edge, BarWide * (float)bar.Under);
        float from = f.Left ? 1 + BarWide * (1 - (float)bar.Fill) : 0;
        RenderingServer.CanvasItemSetCustomRect(r.Fill.Id, true, new Rect2(from, 0, fill, RowHigh));
        RenderingServer.CanvasItemSetCustomRect(r.Under.Id, true, new Rect2(f.Left ? BarWide * (1 - (float)bar.Under) : -1, -1, under, RowHigh + 2));
        RenderingServer.CanvasItemSetVisible(r.Line.Id, bar.Line);
        if (!bar.Line) return;
        float end = f.Left ? Mathf.Floor(from) + 8 : Mathf.Floor(fill) + (bar.Fill > 0 ? 7 : 8);
        RenderingServer.CanvasItemSetTransform(r.Line.Id, new Transform2D(0, new Vector2(end - LineEnd, 0)));
    }

    static void PoseLights(Row r)
    {
        PoseLight(r.Glow, r.GlowPath, r.Clock);
        PoseLight(r.Gloss, r.GlossPath, r.Clock);
    }

    static void PoseLight(DrawLayer l, NativeSweep.Part path, double clock)
    {
        var (xf, mul) = path.Frames[(int)clock % path.Frames.Length];
        var (drawn, bright) = path.Frames[Brightest];
        RenderingServer.CanvasItemSetTransform(l.Id, xf * drawn.AffineInverse());
        RenderingServer.CanvasItemSetModulate(l.Id, new Color(1, 1, 1, bright.A > 0 ? mul.A / bright.A : 0));
    }

    void PoseClock(bool anew)
    {
        if (red != view.Busy || anew)
        {
            red = view.Busy;
            clockGround.Clear();
            DrawPicture(clockGround, ClockGround(pics, rest, view.Busy), Vector2.Zero);
            beat = 0;
        }
        if (letters != window.Letters || anew)
        {
            letters = window.Letters;
            face = true;
            digits.Letters(window.Clock);
            face = false;
        }
        digits.Pose(window.Clock);
        int now = view.Busy ? Beat + (int)beat % (ways.Length - Beat) : 0;
        if (now == beatFrame) return;
        beatFrame = now;
        RenderingServer.CanvasItemSetTransform(clock.Id, ways[now].Xf * rest.AffineInverse());
        RenderingServer.CanvasItemSetModulate(clock.Id, ways[now].Mul);
    }

    /// <summary>The window drops in from above when it opens.</summary>
    void Come()
    {
        int now = Math.Min(Landed, (int)came);
        if (now == cameFrame) return;
        cameFrame = now;
        RenderingServer.CanvasItemSetTransform(root.Id, comes[now].Xf);
        RenderingServer.CanvasItemSetModulate(root.Id, comes[now].Mul);
    }

    bool AnyAlarm { get { foreach (var r in rows) if (r.WasAlarm == true) return true; return false; } }
    protected override bool Moves => cameFrame < Landed || view.Busy || AnyAlarm || base.Moves;

    protected override void Move(double delta)
    {
        base.Move(delta);
        double frames = delta * pics.Rate;
        if (cameFrame < Landed) { came += frames; Come(); }
        foreach (var r in rows)
        {
            if (r.WasAlarm != true) continue;
            r.Clock = (r.Clock + frames) % r.GlowPath.Frames.Length;
            PoseLights(r);
        }
        if (!view.Busy) return;
        beat = (beat + frames) % (ways.Length - Beat);
        PoseClock(false);
    }

    protected override void DrawRow(int list, int index, RowView v) { }
}
