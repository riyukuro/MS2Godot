using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Guide;

namespace Ms2.Ui.Hud;

/// <summary>How large the guide's words come out in the fonts of the screen; the canvas answers.</summary>
public interface IGuideMeasure
{
    /// <summary>The width of a run in a line of the tutorial or of the panel, markup allowed.</summary>
    double Words(bool tutorial, string html);
    /// <summary>The width of the name on a key.</summary>
    double KeyName(string key);
    /// <summary>The width of a sign, as it is in the movie file.</summary>
    double Sign(string name);
    /// <summary>The size of a balloon's words.</summary>
    (double W, double H) Balloon(string words);
    /// <summary>The height of a tip's words in their field.</summary>
    double Tip(string html);
}

/// <summary>
/// The guide over the field drawn by the engine: the line of a tutorial, the panel of a summary, the tip that waits for its close
/// button, and the arrows and balloons that point at something. <see cref="GuideEventController"/> says what shows and where an arrow
/// points; this lays it out. Only a tip takes the mouse (and on a phone the button that skips a line of the tutorial), so nothing here
/// can keep the player from what lies below.
/// </summary>
/// <remarks>Sizes, places and times are those of the running movie. On a phone (<see cref="Phone"/>) the tutorial's band, which is as
/// wide as the screen, is a panel like the summary's, a long line goes on in a second row instead of being made small, and the display
/// says where the panel and the tip stand.</remarks>
public sealed class NativeGuide : NativeHudPart
{
    public enum Spot { None, Tip, Close, Skip, Line }
    public enum PieceKind { Words, Key, Directions, Sign }

    /// <summary>A piece of a line: its place on the line and how large it is drawn.</summary>
    public sealed class Piece
    {
        public PieceKind Kind { get; init; }
        public string Text { get; init; }
        public double X { get; internal set; }
        public double Y { get; internal set; }
        public double W { get; internal set; }
        public double Scale { get; internal set; } = 1;
    }

    /// <summary>A line that is up. <see cref="Frame"/> and <see cref="LineFrame"/> are frames of the movie's two clips.</summary>
    public sealed class Line
    {
        public bool Tutorial { get; init; }
        public IReadOnlyList<(PieceKind Kind, string Text)> Said { get; internal set; }
        public List<Piece> Pieces { get; } = new();
        public int Frame { get; internal set; }
        public int LineFrame { get; internal set; }
        /// <summary>Goes up with each text, for the canvas.</summary>
        public int Turn { get; internal set; }
        public bool Leaving => Frame >= PaneLeaves;
        /// <summary>The width of the pieces, and the plate behind them (the tutorial's band on a computer is no plate).</summary>
        public double Width { get; internal set; }
        public double PlateW { get; internal set; }
        public double PlateH { get; internal set; } = PlateHeight;
        /// <summary>Where the pieces begin on the pane, and their size.</summary>
        public double X { get; internal set; }
        public double Y { get; internal set; }
        public double Scale { get; internal set; } = 1;
        public int Rows { get; internal set; } = 1;
    }

    /// <summary>A tip.</summary>
    public sealed class Tip
    {
        public string Text { get; init; }
        public int Turn { get; init; }
        public int Frame { get; internal set; }
        public double H { get; internal set; }
        public bool Leaving => Frame >= TipLeaves;
        /// <summary>The height of its ground, which opens to that of the words.</summary>
        public double GroundH => TipShut + Math.Clamp((Frame - TipOpens) / 18.0, 0, 1) * (H - TipShut);
    }

    /// <summary>An arrow; with words or a key it is a balloon.</summary>
    public sealed class Arrow
    {
        public int Id { get; init; }
        /// <summary>0 the arrow is above what it hangs under (its tip looks up), 1 to the right, 2 down, 3 to the left.</summary>
        public int Direction { get; init; }
        public int Align { get; init; }
        public string Text { get; init; }
        public string Key { get; init; }
        public bool Plain => Text == null && Key == null;
        public (double X, double Y)? Target { get; internal set; }
        public bool Flipped { get; internal set; }
        public int Side => Flipped ? GuideBalloonLayout.Mirror(Direction) : Direction;
        public double W { get; internal set; }
        public double H { get; internal set; }
        public double KeyW { get; internal set; }
        /// <summary>The body's corner on the stage, and the tip's on the body.</summary>
        public double X { get; internal set; }
        public double Y { get; internal set; }
        public double TipX { get; internal set; }
        public double TipY { get; internal set; }
        public bool Seen { get; internal set; }
        public int Frame { get; internal set; }
    }

    // ---- the movie's measures

    /// <summary>The panes' clip: the last frame of the coming, the first of the going, and the one it is gone at; the clip of its line.</summary>
    const int PaneStands = 25, PaneLeaves = 26, PaneGone = 46, LineStands = 10;
    const int TipStands = 41, TipLeaves = 42, TipGone = 63, TipCloses = 29;
    public const int ArrowFrames = 40;

    /// <summary>The frame a tip's ground is wide and opens from, and its height until then.</summary>
    public const int TipOpens = 11;
    const double TipShut = 70;
    public const double BandWidth = 1922, PlateHeight = 90, TipWidth = 694, SkipFrom = 136;
    /// <summary>The sign in front of a tutorial's line, and where the line's pieces begin behind it.</summary>
    const double MarkWidth = 148, FirstPiece = 160;
    const double KeyLeast = 62, KeyRim = 42, SummaryPiece = .8, PlateRim = 50, LineOffset = 4;
    const double SkipWidth = 124, SkipGap = 36, SummaryMargin = 90;
    /// <summary>What a summary's line with nothing but words takes, and one with a sign.</summary>
    const double RowPitch = 56, SignPitch = 84;
    static readonly RectD CloseBox = new(649, 16, 26, 27);
    /// <summary>A finger's close button.</summary>
    public static readonly RectD PhoneClose = new(626, 8, 52, 54);
    public static readonly RectD PhoneClosePress = new(584, -25, 126, 120);

    readonly Func<uint> now;
    readonly Player player;
    readonly List<Arrow> arrows = new();
    NoticeClock clock;
    (double W, double H) stage;
    IGuideMeasure measure;
    Spot over;
    int turns;
    bool phone;
    double rowWidth = double.PositiveInfinity, skipHeight = 60;
    (double X, double Y, double Scale) lineSeat = (0, 0, 1), tipSeat = (0, 0, 1);
    double arrowScale = 1;

    protected override int TooltipId => -18;

    /// <summary>The tip's close button was pressed.</summary>
    internal Action Closed = static () => { };
    /// <summary>The button of a phone that stands for the skip key was pressed.</summary>
    internal Action Skipped = static () => { };

    public NativeGuide(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (this.now, player) = (now, host.Player);
        clock = new(now());
        stage = (player.StageW, player.StageH);
    }

    public static NativePartHost NewHost(GuideEventController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(new RectD(0, 0, 1, 1));
        return host;
    }

    /// <summary>Where the tutorial's band has the sign of its key: at the screen's edge, or at its own end on a wider screen.</summary>
    public double SkipX => Math.Min(stage.W, BandWidth) - SkipFrom - Math.Min(0, (stage.W - BandWidth) / 2);

    /// <summary>The line that is up, null for none.</summary>
    public Line Shown { get; private set; }
    public Tip ShownTip { get; private set; }
    public IReadOnlyList<Arrow> Arrows => arrows;
    /// <summary>Goes up when an arrow comes or goes.</summary>
    public int ArrowTurn { get; private set; }

    /// <summary>Whether something is up, so that a frame has work.</summary>
    public bool Any => Shown != null || ShownTip != null || arrows.Count > 0;

    /// <summary>The canvas's fonts. Nothing shows before they are there; set again when they changed.</summary>
    public IGuideMeasure Measure
    {
        get => measure;
        set { measure = value; LayOutAll(); }
    }

    void LayOutAll()
    {
        if (measure == null) return;
        if (Shown is { } line) LayOut(line);
        if (ShownTip is { } tip) tip.H = (int)(measure.Tip(tip.Text) + 78);
        foreach (var a in arrows) { Size(a); Seat(a); }
        HitsChanged();
        MarkAll();
    }

    /// <summary>Everything is to be drawn from the start; the canvas takes it back.</summary>
    public bool Anew { get; set; }
    public override void MarkAll() { Anew = true; Mark(); }

    // ---- what the controller says

    /// <summary>A line comes, <paramref name="first"/>: with its pane; else only its words change.</summary>
    internal void ShowLine(bool tutorial, IReadOnlyList<(PieceKind, string)> said, bool first)
    {
        clock.Rest(now());
        if (first || Shown is not { Leaving: false } line || line.Tutorial != tutorial) Shown = line = new Line { Tutorial = tutorial };
        (line.Said, line.LineFrame, line.Turn) = (said, 0, ++turns);
        LayOut(line);
        HitsChanged();
        Mark();
    }

    internal void HideLine(bool tutorial)
    {
        if (Shown is not { Leaving: false } line || line.Tutorial != tutorial) return;
        line.Frame = PaneLeaves;
        HitsChanged();
        Mark();
    }

    /// <summary>The movie's isShowing: true only while the pane comes.</summary>
    internal bool Comes(bool tutorial) => Shown is { } line && line.Tutorial == tutorial && line.Frame < PaneStands;

    internal void ShowTip(string text)
    {
        clock.Rest(now());
        ShownTip = new Tip { Text = text, Turn = ++turns, H = measure == null ? 0 : (int)(measure.Tip(text) + 78) };
        HitsChanged();
        Mark();
    }

    /// <summary>The tip goes, or is gone <paramref name="atOnce"/>.</summary>
    internal void HideTip(bool atOnce)
    {
        if (ShownTip is not { } tip || tip.Leaving && !atOnce) return;
        if (atOnce) ShownTip = null; else tip.Frame = TipLeaves;
        HitsChanged();
        Mark();
    }

    internal bool TipShows => ShownTip is { Leaving: false };

    /// <summary>All but the arrows is gone at once.</summary>
    internal void Clear()
    {
        if (Shown == null && ShownTip == null) return;
        (Shown, ShownTip) = (null, null);
        HitsChanged();
        Mark();
    }

    /// <summary>The line that was up before the display was made again stands at once.</summary>
    internal void Stand()
    {
        if (Shown is { Leaving: false } line) (line.Frame, line.LineFrame) = (PaneStands, LineStands);
        if (ShownTip is { Leaving: false } tip) tip.Frame = TipStands;
        HitsChanged();
        Mark();
    }

    internal void AddArrow(int id, int direction, int align, string text, string key)
    {
        clock.Rest(now());
        var a = new Arrow { Id = id, Direction = direction, Align = align, Text = text, Key = key };
        arrows.Add(a);
        foreach (var each in arrows) each.Frame = 0;      // the movie's all begin anew with it, so they swing together
        Size(a);
        ArrowTurn++;
        Mark();
    }

    internal void RemoveArrow(int id)
    {
        if (arrows.RemoveAll(a => a.Id == id) == 0) return;
        ArrowTurn++;
        Mark();
    }

    /// <summary>What an arrow points at, null while it is not there.</summary>
    internal void Point(int id, (double X, double Y)? at)
    {
        Arrow a = null;
        for (int i = 0; i < arrows.Count && a == null; i++) if (arrows[i].Id == id) a = arrows[i];
        if (a == null || a.Target == at && a.Seen == (at != null && measure != null)) return;
        a.Target = at;
        Seat(a);
        Mark();
    }

    internal bool ArrowSeen
    {
        get
        {
            foreach (var a in arrows) if (a.Seen) return true;
            return false;
        }
    }

    // ---- time

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (stage != (player.StageW, player.StageH))
        {
            stage = (player.StageW, player.StageH);
            LayOutAll();
        }
        if (!Any) return;
        for (int n = clock.Frames(now()); n > 0; n--) Turn();
    }

    internal void Turn()
    {
        if (Shown is { } line)
        {
            bool stood = line.Frame == PaneStands;
            if (stood && line.LineFrame < LineStands || !stood)
            {
                if (line.LineFrame < LineStands) line.LineFrame++;
                if (!stood) line.Frame++;
                if (line.Frame >= PaneGone) Shown = null;
                if (line.Frame is PaneStands or PaneGone) HitsChanged();
                Mark();
            }
        }
        if (ShownTip is { } tip && tip.Frame != TipStands)
        {
            tip.Frame++;
            if (tip.Frame >= TipGone) ShownTip = null;
            if (tip.Frame is TipCloses or TipGone) HitsChanged();
            Mark();
        }
        foreach (var a in arrows)
        {
            if (a.Target == null) continue;
            a.Frame = (a.Frame + 1) % ArrowFrames;
            Mark();
        }
    }

    // ---- a phone

    /// <summary>The form for fingers.</summary>
    public bool Phone
    {
        get => phone;
        set
        {
            if (phone == value) return;
            phone = value;
            LayOutAll();
        }
    }

    /// <summary>On a phone: how wide a row of a line may be, and how high the skip button, in the pane's units. Gives the pane's box.</summary>
    public RectD LineBox(double rows, double skip)
    {
        if (rowWidth != rows || skipHeight != skip)
        {
            (rowWidth, skipHeight) = (rows, skip);
            if (Shown is { } line && measure != null) { LayOut(line); line.Turn = ++turns; HitsChanged(); Mark(); }
        }
        return Shown is { } l ? new RectD(0, 0, l.PlateW, l.PlateH) : default;
    }

    public RectD TipBox => ShownTip is { } tip ? new RectD(0, 0, TipWidth, tip.H) : default;

    /// <summary>Where a phone's display puts the line, the tip, and how large it draws the balloons.</summary>
    public void SeatAt((double X, double Y, double Scale) line, (double X, double Y, double Scale) tip, double balloons)
    {
        if (lineSeat == line && tipSeat == tip && arrowScale == balloons) return;
        (lineSeat, tipSeat, arrowScale) = (line, tip, balloons);
        foreach (var a in arrows) Seat(a);
        HitsChanged();
        Mark();
    }

    // ---- places

    /// <summary>The pane's corner on the stage.</summary>
    public (double X, double Y, double Scale) LineSeat =>
        Phone ? lineSeat
        : Shown is not { } line ? (0, 0, 1)
        : line.Tutorial ? ((stage.W - BandWidth) / 2, Math.Floor(stage.H * .1), 1)
        : ((stage.W - line.PlateW) / 2, Math.Floor(stage.H * .15), 1);

    public (double X, double Y, double Scale) TipSeat =>
        Phone ? tipSeat
        : ShownTip is not { } tip ? (0, 0, 1)
        : ((stage.W - TipWidth) / 2, Math.Ceiling(stage.H * .8) - (tip.H + 43), 1);

    /// <summary>A window has the phone's screen: only the arrows at its controls show, the line and the tip come again when it has gone.</summary>
    public bool OnlyArrows
    {
        get => onlyArrows;
        set
        {
            if (onlyArrows == value) return;
            onlyArrows = value;
            HitsChanged();
            Mark();
        }
    }
    bool onlyArrows;

    /// <summary>An arrow or balloon stands at its target.</summary>
    public bool Points
    {
        get
        {
            foreach (var a in arrows) if (a.Seen) return true;
            return false;
        }
    }

    public double ArrowScale => Phone ? arrowScale : 1;

    void LayOut(Line line)
    {
        line.Pieces.Clear();
        if (measure == null) return;
        if (Phone) { LayOutRows(line); return; }
        double off = 0;
        foreach (var (kind, text) in line.Said)
        {
            var piece = new Piece { Kind = kind, Text = text };
            line.Pieces.Add(piece);
            off = Put(piece, line.Tutorial, off);
        }
        line.Width = off;
        if (line.Tutorial)
        {
            // a line too long for the band is made smaller until it keeps clear of the skip button on both sides
            double all = MarkWidth + off, room = Math.Min(BandWidth, stage.W) - 2 * (SkipWidth + 12 + SkipGap);
            line.Scale = all > room && room > 0 ? room / all : 1;
            line.X = (BandWidth - all * line.Scale) / 2;
        }
        else
        {
            double all = off, room = stage.W - SummaryMargin;
            foreach (var p in line.Pieces) all = Math.Max(all, p.X + p.W * p.Scale + (p.Kind == PieceKind.Words ? LineOffset : 0));
            line.Scale = all > room && room > 0 ? room / all : 1;
            line.PlateW = all * line.Scale + PlateRim;
            line.X = (line.PlateW - off * line.Scale) / 2;
        }
        // a smaller line stays halfway down where the whole one stood
        line.Y = (line.Tutorial ? 5.5 : 19) * (1 - line.Scale);
        (line.Rows, line.PlateH) = (1, PlateHeight);
    }

    /// <summary>Puts a piece at <paramref name="off"/> and gives where the next one begins.</summary>
    double Put(Piece p, bool tutorial, double off)
    {
        double small = tutorial ? 1 : SummaryPiece;
        switch (p.Kind)
        {
            case PieceKind.Words:
                (p.X, p.Y, p.W) = (off, 0, measure.Words(tutorial, p.Text));
                return off + (int)p.W;
            case PieceKind.Key:
                (p.X, p.Y, p.W, p.Scale) = (off + (tutorial ? 4 : 2), tutorial ? 0 : -5, KeyWidth(p.Text), small);
                return (int)(p.X + p.W * small);
            case PieceKind.Directions:
                (p.X, p.Y, p.W, p.Scale) = (off, 0, DirectionsWidth, small);
                return off + (int)(DirectionsWidth * small);
            default:
                (p.X, p.Y, p.W, p.Scale) = (off, -20, measure.Sign(p.Text), SummaryPiece);
                return off + (int)(p.W * SummaryPiece);
        }
    }
    const double DirectionsWidth = 186;

    double KeyWidth(string name) => Math.Max(KeyLeast, measure.KeyName(name) + KeyRim);

    /// <summary>Phones: the pieces go on in the next row where one is full, each row in the middle of the plate.</summary>
    void LayOutRows(Line line)
    {
        var words = new List<Piece>();
        foreach (var (kind, text) in line.Said)
            if (kind != PieceKind.Words) words.Add(new Piece { Kind = kind, Text = text });
            else foreach (string word in GuideWords.Split(text)) words.Add(new Piece { Kind = kind, Text = word });
        var rows = new List<(int First, int End, double W)>();
        double off = 0;
        int first = 0;
        for (int i = 0; i < words.Count; i++)
        {
            bool breaks = words[i] is { Kind: PieceKind.Words, Text: "\n" };
            double end = breaks ? off : Put(words[i], false, off);
            if (breaks || end > rowWidth && i > first)
            {
                rows.Add((first, i, off));
                first = breaks ? i + 1 : i;
                off = 0;
                if (breaks) continue;
                end = Put(words[i], false, 0);
            }
            off = end;
        }
        if (first < words.Count || rows.Count == 0) rows.Add((first, words.Count, off));
        double pitch = 0, widest = 0;
        foreach (var w in words) pitch = Math.Max(pitch, w.Kind is PieceKind.Sign or PieceKind.Directions ? SignPitch : RowPitch);
        foreach (var r in rows) widest = Math.Max(widest, r.W);
        for (int r = 0; r < rows.Count; r++)
        {
            double from = Math.Floor((widest - rows[r].W) / 2);
            for (int i = rows[r].First; i < rows[r].End; i++)
            {
                // words that follow each other are one text again
                int next = i;
                string text = words[i].Text;
                if (words[i].Kind == PieceKind.Words) while (next + 1 < rows[r].End && words[next + 1].Kind == PieceKind.Words) text += words[++next].Text;
                var p = new Piece { Kind = words[i].Kind, Text = text, X = from + words[i].X, Y = words[i].Y + r * pitch, W = words[next].X + words[next].W - words[i].X, Scale = words[i].Scale };
                line.Pieces.Add(p);
                i = next;
            }
        }
        line.Rows = Math.Max(1, rows.Count);
        line.Width = widest;
        line.Scale = 1;
        double skip = line.Tutorial ? KeyWidth(SkipWord) * SkipSize + PlateRim / 2 : 0;
        line.PlateW = widest + PlateRim + skip;
        line.PlateH = Math.Max(PlateHeight + (line.Rows - 1) * pitch, line.Tutorial ? skipHeight + 24 : 0);
        line.X = PlateRim / 2;
        line.Y = (line.PlateH - PlateHeight - (line.Rows - 1) * pitch) / 2;
    }

    /// <summary>The word on the skip button, from the game's own texts.</summary>
    public string SkipWord { get; set; } = "";
    double SkipSize => skipHeight / 60;

    /// <summary>The skip button's place on a phone's pane.</summary>
    public RectD SkipBox => Shown is { Tutorial: true } line && Phone && measure != null
        ? new RectD(line.PlateW - PlateRim / 2 - KeyWidth(SkipWord) * SkipSize, (line.PlateH - skipHeight) / 2, KeyWidth(SkipWord) * SkipSize, skipHeight) : default;

    void Size(Arrow a)
    {
        if (measure == null || a.Plain) return;
        if (a.Key != null)
        {
            a.KeyW = KeyWidth(a.Key);
            (a.W, a.H) = (Math.Max(112, a.KeyW + 25), 96);
            return;
        }
        var (w, h) = measure.Balloon(a.Text);
        (a.W, a.H) = (w + 30, h + 70);
    }

    /// <summary>
    /// The balloon beside its target, kept on the screen with its tip on the target (<see cref="GuideBalloonLayout"/>, the same rules
    /// as the movie's balloons follow): along its edge it slides, and one without room goes to the target's other side.
    /// </summary>
    void Seat(Arrow a)
    {
        a.Seen = a.Target != null && measure != null;
        if (!a.Seen) return;
        var (tx, ty) = a.Target.Value;
        double s = ArrowScale;
        if (a.Plain)
        {
            var (dx, dy) = a.Direction switch { 0 => (-32, 40), 1 => (-104, -33), 2 => (-32, -107), _ => (40, -33) };
            (a.X, a.Y) = (tx + dx * s, ty + dy * s);
            return;
        }
        bool onScreen = tx >= 0 && tx <= stage.W && ty >= 0 && ty <= stage.H;
        bool upright = a.Direction is 0 or 2;         // an up or down arrow sits on the balloon's top or bottom edge
        double along = upright ? stage.H : stage.W, target = upright ? ty : tx;
        var (own, len) = Span(a, a.Direction, s);
        if (!onScreen) a.Flipped = false;
        else
        {
            var (pos, span) = a.Flipped ? Span(a, a.Side, s) : (own, len);
            if (GuideBalloonLayout.ShouldFlip(a.Flipped, target + pos, span, target, own, len, along)) a.Flipped = !a.Flipped;
        }
        int side = a.Side;
        double tipX = upright ? a.Align switch { 0 => 0, 1 => (a.W - 60) / 2, _ => a.W - 60 } : side == 1 ? a.W : 0;
        double tipY = !upright ? a.Align switch { 0 => 0, 1 => a.H / 2 - 31, _ => a.H - 62 } : side == 2 ? a.H : 0;
        var (cx, cy) = side switch { 0 => (-27 - tipX, 55.0), 1 => (-45 - a.W, -24 - tipY), 2 => (-27 - tipX, -42 - a.H), _ => (52.0, -24 - tipY) };
        (a.X, a.Y) = (tx + cx * s, ty + cy * s);
        double shift = !onScreen ? 0 : GuideBalloonLayout.ShiftKeepingTip(
            upright ? GuideBalloonLayout.ShiftIn(a.X, a.W * s, stage.W) : GuideBalloonLayout.ShiftIn(a.Y, a.H * s, stage.H),
            (upright ? tipX : tipY) * s, (upright ? a.W : a.H) * s, (upright ? 60 : 62) * s);
        if (upright) { a.X += shift; tipX -= shift / s; }
        else { a.Y += shift; tipY -= shift / s; }
        (a.TipX, a.TipY) = (tipX, tipY);
    }

    /// <summary>What a balloon and its arrow take from the target on along the way it points.</summary>
    static (double From, double Length) Span(Arrow a, int side, double s) => side switch
    {
        0 => (17 * s, (a.H + 38) * s),
        1 => ((-45 - a.W) * s, (a.W + 37) * s),
        2 => ((-42 - a.H) * s, (a.H + 37) * s),
        _ => (15 * s, (a.W + 37) * s),
    };

    // ---- presses

    static readonly object[] Hits = Array.ConvertAll(Enum.GetValues<Spot>(), static s => (object)s);

    /// <summary>The place of a part on the stage.</summary>
    public RectD PlaceOf(Spot spot)
    {
        var (own, seat) = spot switch
        {
            Spot.Tip => (TipBox, TipSeat),
            Spot.Close => (Phone ? PhoneClose : CloseBox, TipSeat),
            Spot.Skip => (SkipBox, LineSeat),
            Spot.Line when Shown is { } l => (new RectD(0, 0, l.Tutorial && !Phone ? BandWidth : l.PlateW, l.PlateH), LineSeat),
            _ => default,
        };
        return On(own, seat);
    }
    public override RectD PlaceOf(object hit) => hit is Spot spot ? PlaceOf(spot) : default;

    /// <summary>What a finger closes a tip with: more than the button that is drawn.</summary>
    public RectD ClosePress => Phone ? On(PhoneClosePress, TipSeat) : PlaceOf(Spot.Close);

    static RectD On(RectD own, (double X, double Y, double Scale) seat) => new(seat.X + own.X * seat.Scale, seat.Y + own.Y * seat.Scale, own.W * seat.Scale, own.H * seat.Scale);

    /// <summary>Whether a part takes a press now: a button once it can be seen.</summary>
    public bool Takes(Spot spot) => measure != null && !onlyArrows && spot switch
    {
        Spot.Tip => TipShows,
        Spot.Close => ShownTip is { Leaving: false, Frame: >= TipCloses },
        Spot.Skip => Phone && Shown is { Tutorial: true, Frame: PaneStands },
        _ => false,
    };

    protected override void AddHits(AsGraphics g)
    {
        if (Takes(Spot.Tip)) Add(PlaceOf(Spot.Tip));
        // only what of it lies outside the tip: where two rectangles of a drawing overlap is a hole
        if (Phone && Takes(Spot.Close))
        {
            var (tip, press) = (PlaceOf(Spot.Tip), ClosePress);
            Add(new RectD(press.X, press.Y, press.W, tip.Y - press.Y));
            Add(new RectD(tip.X + tip.W, tip.Y, press.X + press.W - tip.X - tip.W, press.Y + press.H - tip.Y));
        }
        if (Takes(Spot.Skip)) Add(PlaceOf(Spot.Skip));

        void Add(RectD b) => g.drawRect(b.X, b.Y, b.W, b.H);
    }

    public override object At(double x, double y)
    {
        if (Takes(Spot.Skip) && Within(PlaceOf(Spot.Skip))) return Hits[(int)Spot.Skip];
        if (Takes(Spot.Close) && Within(ClosePress)) return Hits[(int)Spot.Close];
        return Takes(Spot.Tip) && Within(PlaceOf(Spot.Tip)) ? Hits[(int)Spot.Tip] : null;

        bool Within(RectD b) => x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H;
    }

    public string LookOf(Spot spot) => spot == over ? "over" : "up";

    protected override void HoverChanged(object hit)
    {
        var spot = hit is Spot s ? s : Spot.None;
        if (spot == over) return;
        over = spot;
        if (Any) Mark();
    }

    public override void Press(object hit)
    {
        if (hit is not Spot spot || !Takes(spot)) return;
        if (spot == Spot.Close) Closed();
        else if (spot == Spot.Skip) Skipped();
    }

    public override AsTooltip TooltipOf(object hit) => null;
}
