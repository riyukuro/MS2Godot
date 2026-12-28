using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The quest postbox drawn from <see cref="QuestPostWindow"/>: the ground once, the rows with their signs and names, the
/// scroll bar and what the mouse lights. The pictures and the text formats come from the player's own movie file.</summary>
public sealed partial class QuestPostCanvas : GuildCanvasBase
{
    public const string Movie = "uiquestpostboxdialog";
    const string Dialog = "UIQuestPostBoxDialog", Row = Dialog + "_renderer", Sign = Row + "/m_icon", Exit = Dialog + "/m_close";
    static readonly BarSet Bar = new(Dialog + "/m_scrollBar", 24);
    static readonly StringName NodeName = "QuestPostCanvas";
    /// <summary>The first line between two rows and the title over the list, in the file's order.</summary>
    const int LineDepth = 7, TitleDepth = 26;
    const double LineX = 11.7, LineOver = 2;
    const string LevelField = "m_level";
    /// <summary>A row's height in the file, and the frame from which its sign stands lower.</summary>
    const float FileRow = 32;
    const int SignLower = 20;
    /// <summary>How much larger the closing cross is for a finger.</summary>
    const float FingerCross = 1.5f;

    readonly QuestPostWindow win;
    /// <summary>What it draws (for the scripted runs).</summary>
    public QuestPostWindow Window => win;
    readonly List<Part> rows = new();
    DrawLayer lines, rowBox, texts;
    Part close;
    Part[] bar;
    bool linesForFingers;

    public QuestPostCanvas(QuestPostHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    static NativePicture Ground(NativePictures p) => p.Part(Dialog, "ground", Unnamed_, 0, Transform2D.Identity, to: LineDepth - 1);
    static NativePicture Line(NativePictures p) => p.Part(Dialog, "line", Unnamed_, 0, Transform2D.Identity, from: LineDepth, to: LineDepth);
    static NativePicture Titles(NativePictures p) => p.Part(Dialog, "titles", Unnamed_, 0, Transform2D.Identity, from: TitleDepth);
    static int SignFrame(NativePictures p, string icon) => p.FrameOf(Sign, icon);
    static NativePicture RowGround(NativePictures p, int frame, float high) => p.Part(Row, "ground", static (n, _) => n is null, frame, Scaled(1, high));
    static NativePicture RowText(NativePictures p, int frame, string field) => p.Part(Row, field, (n, _) => n == field, frame, Transform2D.Identity);

    /// <summary>Everything the window can show.</summary>
    public static void Ask(NativePictures p)
    {
        Ground(p); Line(p); Titles(p);
        Rests(p, Row, f => { RowGround(p, f, 1); RowText(p, f, LevelField); RowText(p, f, TextField); });
        foreach (string icon in new[] { "epic", "event", "world" }) p.Get(Sign, SignFrame(p, icon));
        foreach (string s in new[] { Exit, Bar.Up, Bar.Down, Bar.Thumb }) Rests(p, s);
        p.Get(Bar.Track);
    }

    protected override void Make()
    {
        var back = NewLayer();
        DrawPicture(back, Ground(pics), Vector2.Zero);
        lines = NewLayer();
        rowBox = NewLayer();
        texts = NewLayer();
        bar =
        [
            NewPart(Bar.Track, (int)QuestPostPart.ScrollTrack, DrawBar), NewPart(Bar.Up, (int)QuestPostPart.ScrollUp, DrawBar),
            NewPart(Bar.Down, (int)QuestPostPart.ScrollDown, DrawBar), NewPart(Bar.Thumb, (int)QuestPostPart.ScrollThumb, DrawBar),
        ];
        close = NewPart(Exit, 0, DrawCross);
    }

    protected override void Fill()
    {
        bool again = win.RowsChanged || !Filled;
        win.Drawn();
        if (!Filled || linesForFingers != win.Fingers) DrawLines();
        if (again) DrawTitles();
        while (rows.Count < QuestPostWindow.MouseRows) rows.Add(NewPart(Row, rows.Count, DrawRow, NewLayer(rowBox)));
        for (int i = 0; i < rows.Count; i++)
        {
            int row = win.Scroll.First + i;
            if (i < win.ShownRows && row < win.Rows.Count) ShowAgain(rows[i], win.StateOf(new(QuestPostPart.Row, row)), again);
            else if (rows[i].State != null) Hide(rows[i]);
        }
        ShowAgain(close, win.StateOf(new(QuestPostPart.Close)), again);
        foreach (var p in bar)
            if (win.Fingers && win.Scroll.Last == 0 || p.Index == (int)QuestPostPart.ScrollThumb && win.Scroll.Last == 0) { if (p.State != null) Hide(p); }
            else ShowAgain(p, win.StateOf(new((QuestPostPart)p.Index)), again);
    }

    /// <summary>The title and the line under the list, again when the text size or the window's size changes.</summary>
    void DrawTitles()
    {
        texts.Clear();
        TitleSize = float.PositiveInfinity;
        foreach (var t in Titles(pics).Texts)
        {
            double room = t.Rect.Position.Y < QuestPostWindow.BarHeight ? QuestPostWindow.Width - 2 * 66 : 0;
            Label(texts, t, Vector2.Zero, room);
            string s = assets.Str(t.Initial);
            TitleSize = Math.Min(TitleSize, Grown(t) * (float)(WidthOf(t, s, room) / Math.Max(1, TextWidth(t, s))));
        }
    }

    /// <summary>How large the smaller of the two was drawn, 1 being the movie's size.</summary>
    internal float TitleSize { get; private set; }

    void ShowAgain(Part p, string state, bool again)
    {
        if (again || p.State != state) Show(p, state);
    }

    void DrawLines()
    {
        linesForFingers = win.Fingers;
        lines.Clear();
        var line = Line(pics);
        for (int i = 1; i < win.ShownRows; i++)
            DrawPicture(lines, line, At(LineX, QuestPostWindow.ListY + i * win.Step - LineOver) - line.Bounds.Position);
    }

    void DrawRow(Part p)
    {
        int index = win.Scroll.First + p.Index;
        if (index >= win.Rows.Count) return;
        var row = win.Rows[index];
        var box = win.RowBox(p.Index);
        var at = At(box.X, box.Y);
        // a finger's rows are higher and have all that is on them in their middle
        float free = (float)(box.H - FileRow) / 2;
        Put(p.Layer, new Transform2D(0, at));
        DrawPicture(p.Layer, RowGround(pics, p.Frame, (float)box.H / FileRow), Vector2.Zero);
        var inside = new Vector2(0, free);
        DrawPicture(p.Layer, pics.Get(Sign, SignFrame(pics, row.Icon)), inside + new Vector2(0, p.Frame >= SignLower ? 1 : 0));
        One(p.Layer, Named(RowText(pics, p.Frame, LevelField), LevelField), row.Level, inside);
        var title = Named(RowText(pics, p.Frame, TextField), TextField);
        if (TitleOf(title, row.Title, (float)box.H) is { } high) DrawRich(p.Layer, high, Plain(row.Title), Vector2.Zero, middle: true, shrinks: true, freely: true);
        else One(p.Layer, title, row.Title, inside);
    }

    /// <summary>A name too long for its line goes on in a second one where a finger's row has the height for it; null leaves it on its line.</summary>
    PictureText TitleOf(PictureText t, string name, float high) => win.Fingers && TextWidth(t, name) > t.Rect.Size.X - 4 * t.Scale.X
        ? t with { Style = t.Style.Wrapped(), Rect = new Rect2(t.Rect.Position.X, 2, t.Rect.Size.X, high - 4) } : null;

    /// <summary>How large the name of a row is drawn, 1 being the movie's size.</summary>
    internal float NameSize(int shown)
    {
        var t = Named(RowText(pics, 0, TextField), TextField);
        string name = win.Rows[win.Scroll.First + shown].Title;
        return TitleOf(t, name, (float)win.RowBox(shown).H) is { } high ? Grown(high) * LaidOut(high, Plain(name), true, true).Size : Grown(t);
    }

    void DrawCross(Part p)
    {
        var picture = pics.Get(p.Symbol, p.Frame);
        var box = win.Close;
        float size = win.Fingers ? FingerCross : 1;
        var free = At(box.W, box.H) - picture.Bounds.Size * size;
        Put(p.Layer, new Transform2D(0, new Vector2(size, size), 0, At(box.X, box.Y) + (win.Fingers ? free / 2 : Vector2.Zero)));
        DrawPicture(p.Layer, picture, Vector2.Zero);
    }

    void DrawBar(Part p)
    {
        var s = win.Scroll;
        double y = (QuestPostPart)p.Index switch
        {
            QuestPostPart.ScrollUp => s.Y, QuestPostPart.ScrollDown => s.Y + s.Arrow + s.Track, QuestPostPart.ScrollThumb => s.ThumbY, _ => s.Y + s.Arrow,
        };
        double tall = (QuestPostPart)p.Index switch { QuestPostPart.ScrollThumb => s.ThumbHeight, QuestPostPart.ScrollTrack => s.Track, _ => s.Arrow };
        var natural = pics.Get(p.Symbol, p.Frame);
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Scaled(s.Width / natural.Bounds.Size.X, tall / natural.Bounds.Size.Y)), At(s.X, y));
    }
}
