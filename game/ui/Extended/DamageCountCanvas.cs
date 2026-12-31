using Godot;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="DamageCountWindow"/>: the panel of the original's window for what is picked up at another size, and the client's
/// own tabs, boxes and buttons on it.</summary>
public sealed partial class DamageCountCanvas : PlacedCanvas
{
    public const string Movie = DamageCountDialogController.MovieName;
    const string Dialog = "itemgetopt_dialog", Tab = "export_btn_tab", Radio = "export_radio_white", DarkBox = "export_checkboxt_black", Before = "export_btn_page_prev", After = "export_btn_page_next", DarkBar = "export_scroll_dark";
    const double TabOwnWidth = 72, IconSize = 26, NameX = 34, AmountRight = 62, AmountWide = 130, RateWide = 56;
    static readonly StringName NodeName = "DamageCountCanvas";
    static readonly Func<string, string, bool> tabParts = static (n, _) => n is null or TextField;
    static readonly Color share = new(0xffc40038), head = new(0x00000050), gold = new(0xffcf4aff), soft = new(0xc8c8c8ff);

    readonly DamageCountWindow win;
    readonly DamageCountView view;

    public DamageCountWindow Window => win;

    public DamageCountCanvas(DamageCountWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    static NativePicture Panel(NativePictures p) => p.Fitted(Dialog, "m_bg", 0, At(DamageCountWindow.W, DamageCountWindow.H));
    static NativePicture Ground(NativePictures p) => p.Fitted(Dialog, "m_bg2", 0, At(DamageCountWindow.FieldWidth, DamageCountWindow.FieldHeight));
    static NativePicture Title(NativePictures p) => p.Part(Dialog, "title", static (n, _) => n == TextField, 0, Transform2D.Identity);

    protected override bool HasLight => false;
    protected override string BarOf(int list) => DarkBar;
    protected override bool BarStays(int list) => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, DarkBar, DamageCountWindow.BarWidth, DamageCountWindow.ListHeight - 2 * DamageCountWindow.BarArrow);
        Panel(p); Ground(p); Title(p);
        Rests(p, CheckBox); Rests(p, DarkBox); Rests(p, Radio); Rests(p, ButtonA); Rests(p, Before); Rests(p, After);
        AskStretched(p, Tab, DamageCountWindow.TabWidth / TabOwnWidth, part: tabParts);
        AskStretched(p, ListRow, DamageCountWindow.MemberWidth / ListRowWide);
        Only(p, CheckBox, TextField);
    }

    // ---- one letter size for the page of the columns

    const double TickX = 29, ChosenTextWidth = DamageCountWindow.ChosenWidth - 2 * DamageCountWindow.ArrowSize - 16;
    readonly Dictionary<PaintStyle, PaintStyle> evened = new();     // by the grown style: a new text size or language makes new ones

    /// <summary>The names on the page of the columns grow alike with the text size, as far as the longest has room: each for itself, a short
    /// name would stand large beside a long one that stayed small.</summary>
    protected override PaintStyle StyleOf(PictureText t)
    {
        var s = base.StyleOf(t);
        if (!view.OnColumns || s.Grown <= 1 || s.Wrap || t.Rect.Size.X > DamageCountWindow.FigureWidth) return s;     // the foot stays as on the other page
        if (evened.TryGetValue(s, out var even)) return even;
        float widest = 0, room = (float)Math.Min(ChosenTextWidth, DamageCountWindow.FigureWidth - TickX - 1) - 4;
        foreach (var figure in view.Figures) widest = Math.Max(widest, text.WholeWidth(s, view.NameOf(figure), t.Scale.Y));
        if (evened.Count > 32) evened.Clear();
        return evened[s] = widest <= room ? s : t.Style.Sized(Math.Max(1, s.Grown * room / widest));
    }

    /// <summary>A text in the letters of a check box, at a place of this window.</summary>
    PictureText In(double x, double y, double w, double h) => Field(CheckBox, TextField) with { Rect = Box(x, y, w, h) };
    void Say(DrawLayer l, string s, double x, double y, double w, double h, Color? color = null) => One(l, In(x, y, w, h), s, Vector2.Zero, 0, color);
    /// <summary>The same with its end at the right edge of the place.</summary>
    void SayRight(DrawLayer l, string s, double right, double y, double w, double h, Color? color = null)
    {
        var t = In(right - w, y, w, h);
        One(l, t, s, At(w - 4 - WidthOf(t, s), 0), 0, color);
    }
    static void Fill(DrawLayer l, double x, double y, double w, double h, Color c) => RenderingServer.CanvasItemAddRect(l.Id, Box(x, y, w, h), c, false);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Panel(pics), Vector2.Zero);
        DrawPicture(back, Ground(pics), At(DamageCountWindow.FieldX, DamageCountWindow.FieldY));
        var title = Named(Title(pics), TextField);
        DrawText(back, title with { Rect = new Rect2(At(DamageCountWindow.Edge, 0) with { Y = title.Rect.Position.Y }, At(DamageCountWindow.CloseX - 2 * DamageCountWindow.Edge, 0) with { Y = title.Rect.Size.Y }) },
            view.TitleText, Vector2.Zero);
    }

    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & PlacedMarks.Content) == 0) return;
        texts.Clear();
        if (view.OnColumns)
        {
            Say(texts, assets.Str(DamageCountView.ColourLabel), DamageCountWindow.Edge, DamageCountWindow.ThemeY - 24, 2 * DamageCountWindow.FigureWidth, 20, gold);
            Lines(texts, In(DamageCountWindow.ChosenX, DamageCountWindow.Top, DamageCountWindow.ChosenWidth, 44), Plain(view.MostText), Vector2.Zero);
            for (int i = 0; i < view.Side.Columns.Count; i++)
            {
                double y = DamageCountWindow.ChosenY + i * DamageCountWindow.ChosenStep;
                Fill(texts, DamageCountWindow.ChosenX, y + 2, DamageCountWindow.ChosenWidth, DamageCountWindow.ChosenStep - 4, head);
                Say(texts, view.NameOf(view.Side.Columns[i]), DamageCountWindow.ChosenX + 6, y + 7, ChosenTextWidth, 20);
            }
            return;
        }
        const double X = DamageCountWindow.RightX, Y = DamageCountWindow.SumY, Third = DamageCountWindow.RightWidth / 3, High = DamageCountWindow.SumHeight;
        if (view.Lines.Count == 0)
        {
            var t = In(X, DamageCountWindow.ListY, DamageCountWindow.RightWidth, DamageCountWindow.ListHeight);
            One(texts, t, view.NoneText, At((DamageCountWindow.RightWidth - WidthOf(t, view.NoneText)) / 2, DamageCountWindow.ListHeight / 2 - 10));
            return;
        }
        Say(texts, view.TotalText, X, Y, Third, High, gold);
        var rate = In(X + Third, Y, Third, High);
        One(texts, rate, view.PerSecondText, At((Third - WidthOf(rate, view.PerSecondText)) / 2, 0));
        SayRight(texts, view.TimeText, X + DamageCountWindow.RightWidth, Y, Third, High);
    }
    DrawLayer texts;
    protected override void Make()
    {
        base.Make();
        texts = NewLayer();
    }

    protected override Face? FaceOf(in Place p)
    {
        switch ((DamageCountSpot)p.Part)
        {
            case DamageCountSpot.Close: return new(Exit);
            case DamageCountSpot.Page: return new(Tab, p.Index == 0 ? DamageCountView.BreakdownLabel : DamageCountView.ColumnsLabel) { Wide = TabOwnWidth, Part = tabParts, Selected = p.Index == 1 == view.OnColumns };
            case DamageCountSpot.Member: return Choice(p, Plain(view.Members[p.Index].Name), view.Members[p.Index].Id == view.Member) with { Html = true };
            case DamageCountSpot.Topic: return Dot(p, view.NameOf(DamageCountView.Topics[p.Index]), DamageCountView.Topics[p.Index] == view.Topic);
            case DamageCountSpot.Theme: return Dot(p, p.Index == 0 ? DamageCountView.DarkLabel : DamageCountView.YellowLabel, (int)view.Choices.Theme == p.Index);
            case DamageCountSpot.Figure: return Tick(p, view.NameOf((SnapshotFigure)p.Index), view.IsColumn((SnapshotFigure)p.Index));
            case DamageCountSpot.BossOnly: return Tick(p, DamageCountView.BossOnlyLabel, view.Side.BossOnly) with { Symbol = DarkBox };   // dark letters on the light foot
            case DamageCountSpot.Left: return new(Before);
            case DamageCountSpot.Right: return new(After);
            case DamageCountSpot.Reset: return new(ButtonA, view.Say(DamageCountView.ResetLabel));
            default: return null;
        }

        static Face Dot(in Place p, string label, bool on) => new(Radio, label) { Selected = on, Room = Box(25, 1, p.Width - 26, 22) };
        // larger letters stand halfway down their field, the movie's at its top: both at the middle of the tick
        Face Tick(in Place p, string label, bool on) => new(CheckBox, label) { Selected = on, Room = Box(TickX, LargeText ? -3 : 1, p.Width - TickX - 1, 26), Off = At(0, 4) };
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        const double Wide = DamageCountWindow.ListWidth, High = DamageCountWindow.RowHeight, TextY = 5, TextHigh = 20;
        var line = view.Lines[row];
        var l = v.Under;
        if (line.Head) Fill(l, 0, 1, Wide, High - 2, head);
        else Fill(l, 0, 1, Wide * line.Rate / Ms2.Net.Extended.MeterSnapshot.Whole, High - 2, share);
        if (line.Icon.Length > 0) RowIcon(v, Box(4, (High - IconSize) / 2, IconSize, IconSize), line.Icon);
        double x = line.Head ? 6 : NameX;
        Color? ink = line.Head ? gold : null;
        Say(l, line.Name, x, TextY, Wide - AmountRight - AmountWide - x, TextHigh, ink);
        SayRight(l, line.AmountText, Wide - AmountRight, TextY, AmountWide, TextHigh, ink);
        SayRight(l, line.RateText, Wide - 2, TextY, RateWide, TextHigh, line.Head ? gold : soft);
    }
}
