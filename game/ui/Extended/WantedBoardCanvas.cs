using System.Globalization;
using Godot;
using Ms2.Net.Extended;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="WantedBoardWindow"/>: the game's own frame, buttons and slots, the letters of the movie's fields, and the board
/// with its posters in plain shapes.</summary>
public sealed partial class WantedBoardCanvas : PlacedCanvas
{
    public const string Movie = WantedBoardDialogController.MovieName;

    /// <summary>Whether the data has the window's movie: only an extended server's has.</summary>
    public static bool In(UiAssets assets) => assets.Packs.Exists("Resource/Gfx", Movie + ".gfx");
    const string Dialog = "UIWantedBoardDialog", Card = "UIWantedBoardCard", Act = "export_btn_type_b", Back_ = "export_btn_left", On = "export_btn_right";
    static readonly StringName NodeName = "WantedBoardCanvas";

    // the parts of a poster from its step's corner, the same for each: x and width of its texts, then from the top down
    const double TextX = WantedBoardWindow.PosterX + 9, TextWidth = WantedBoardWindow.PosterWidth - 18;
    const double HeadY = 12, KindY = 47, StarsY = 73, PictureY = 84, PictureSize = 78, NameY = 166, LineY = 209, GoalY = 266, WhereY = 323, RibbonY = 360, RibbonHigh = 20,
        GainsY = 446, GaugeY = 469, GaugeHigh = 8, CountY = 479;
    const double PictureX = (WantedBoardWindow.Step - PictureSize) / 2, SignSize = 54, Top = 5, PinSize = 5, ActWide = 106, StampHigh = 20, StarStep = 15, StarSize = 6.5;
    const double FootX = 10, FootY = 684, FootWidth = 796, FootHigh = 26, PipStep = 15, PipSize = 5, NoteX = 18, NoteWidth = 624;

    static readonly Color edge = new(0x5a3a20ff), inner = new(0x3f2814ff), wood = new(0xb98a55ff), shade = new(0, 0, 0, .28f), paper = new(0xf1dfb2ff), line = new(0xb8965eff),
        ribbon = new(0x8c2f1cff), lit = new(0xa8321cff), unlit = new(0xcdb98bff), gaugeBack = new(0x8d6e48ff), gauge = new(0xe9ae35ff), taken = new(0xa8231cf0), done = new(0x1f7a3af0),
        foot = new(0x484848ff), pip = new(0xffcf4aff), noPip = new(0x7c7c7cff), warning = new(0x8c2f1cff), range = new(0x555555ff), pin = new(0xb3261eff), glint = new(0xf0958aff), frame = new(0x5b3a1cff), behind = new(0xd9c08aff);
    static readonly Vector2[] star = Star(StarSize);
    static readonly string[] signs = [.. Enumerable.Range(1, WantedBoardTable.Signs).Select(static i => "m_icon" + i.ToString(CultureInfo.InvariantCulture))];
    static readonly string[] fields = ["m_head", "m_sub", "m_name", "m_say", "m_obj", "m_info", "m_ribbon", "m_reward", "m_barLabel", "m_stamp"];
    static readonly string[] footFields = ["m_held", "m_nextBatch", "m_empty"];

    readonly WantedBoardWindow win;
    readonly WantedBoardView view;
    DrawLayer clock, shown;

    public WantedBoardWindow Window => win;

    public WantedBoardCanvas(WantedBoardWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    static NativePicture SignOf(NativePictures p, int icon) => p.Fitted(Card, signs[icon - 1], 0, At(SignSize, SignSize));

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Frame(p, Dialog);
        Rests(p, Act); Rests(p, Back_); Rests(p, On);
        foreach (string f in fields) Only(p, Card, f);
        foreach (string f in footFields) Only(p, Dialog, f);
        for (int i = 1; i <= WantedBoardTable.Signs; i++) SignOf(p, i);
        AskSlots(p);
    }

    protected override int? LitSlots => 0;
    protected override string BarOf(int list) => null;

    protected override void Make()
    {
        base.Make();
        clock = NewLayer();
        shown = NewLayer();
    }

    static Vector2[] Star(double size)
    {
        var p = new Vector2[10];
        for (int i = 0; i < p.Length; i++)
        {
            double r = i % 2 == 0 ? size : size * .45, turn = Math.PI * i / 5;
            p[i] = At(r * Math.Sin(turn), -r * Math.Cos(turn));
        }
        return p;
    }

    static void Fill(DrawLayer l, double x, double y, double w, double h, Color c) => RenderingServer.CanvasItemAddRect(l.Id, Box(x, y, w, h), c, false);

    /// <summary>A text in the letters of one of the movie's fields, at a place of this window.</summary>
    PictureText In(string symbol, string field, double x, double y, double w, double h) => Field(symbol, field) with { Rect = Box(x, y, w, h) };
    void Say(DrawLayer l, string field, double y, string s, Color? color = null) => One(l, In(Card, field, TextX, y, TextWidth, 18), s, Vector2.Zero, 0, color);
    /// <summary>A line on a band or under the pin, whose height does not grow with the text size the player chose: it grows by a sixth at most.</summary>
    void Band(DrawLayer l, PictureText t, string s, Color? color = null) => One(l, t, s, Vector2.Zero, WidthOf(t, s) * Math.Min(1, 116.0 / Settings.TextSize), color);
    void Tell(DrawLayer l, string field, double y, double high, string s) => Lines(l, In(Card, field, TextX, y, TextWidth, high), Plain(s), Vector2.Zero, middle: true);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_wanted_board_title"), pics.PlaceOf(Dialog, "m_titleLabel") ?? At(78, 19));
        Fill(back, WantedBoardWindow.BoardX, WantedBoardWindow.BoardY, WantedBoardWindow.BoardWidth, WantedBoardWindow.BoardHeight, edge);
        Fill(back, WantedBoardWindow.BoardX + 5, WantedBoardWindow.BoardY + 5, WantedBoardWindow.BoardWidth - 10, WantedBoardWindow.BoardHeight - 10, inner);
        Fill(back, WantedBoardWindow.BoardX + 7, WantedBoardWindow.BoardY + 7, WantedBoardWindow.BoardWidth - 14, WantedBoardWindow.BoardHeight - 14, wood);
        if (view.Cards.Count == 0)
            Lines(back, In(Dialog, "m_empty", WantedBoardWindow.ListX, WantedBoardWindow.ListY, WantedBoardWindow.Page * WantedBoardWindow.Step, WantedBoardWindow.ListHeight),
                Plain(assets.Str("$s_wanted_board_empty")), Vector2.Zero, middle: true);
        Fill(back, FootX, FootY, FootWidth, FootHigh, foot);
        var held = In(Dialog, "m_held", NoteX, FootY + 4, 300, FootHigh - 8);
        One(back, held, view.HeldText, Vector2.Zero);
        double pips = NoteX + WidthOf(held, view.HeldText) + 16;
        for (int i = 0; i < Math.Min(view.MostHeld, WantedBoardBook.Shown); i++)
            RenderingServer.CanvasItemAddCircle(back.Id, At(pips + i * PipStep, FootY + FootHigh / 2), (float)PipSize, i < view.Held ? pip : noPip, true);
        // why no further notice can be taken stands where the player looks for more of them
        if (!view.Full || view.Cards.Count == 0) return;
        var why = In(Dialog, "m_held", NoteX, WantedBoardWindow.FootY + 3, NoteWidth, 18);
        Fill(back, FootX, WantedBoardWindow.FootY, Math.Min(NoteWidth, WidthOf(why, view.FullText)) + 2 * (NoteX - FootX), WantedBoardWindow.ArrowSize, warning);
        One(back, why, view.FullText, Vector2.Zero);
    }

    protected override void FillOwn(PlacedMarks own)
    {
        clock.Clear();
        One(clock, In(Dialog, "m_nextBatch", FootX + FootWidth - 8 - 380, FootY + 4, 380, FootHigh - 8), view.NextText, Vector2.Zero);
    }

    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & (PlacedMarks.Content | PlacedMarks.Scrolled)) == 0) return;
        shown.Clear();
        if (view.Cards.Count > WantedBoardWindow.Page)
            One(shown, In(Card, "m_barLabel", WantedBoardWindow.BackX + WantedBoardWindow.ArrowSize, WantedBoardWindow.FootY + 3,
                WantedBoardWindow.OnX - WantedBoardWindow.BackX - WantedBoardWindow.ArrowSize, 18), win.RangeText, Vector2.Zero, 0, range);
    }

    protected override Face? FaceOf(in Place p) => (WantedSpot)p.Part switch
    {
        WantedSpot.Close => new(Exit),
        WantedSpot.Back => new(Back_),
        WantedSpot.On => new(On),
        WantedSpot.Act => new(Act, view.ActKey(view.Cards[p.Index])) { Wide = ActWide, High = WantedBoardWindow.ActHeight },
        WantedSpot.Item => SlotFace(p),
        _ => null,
    };

    protected override void DrawRow(int list, int row, RowView v)
    {
        var c = view.Cards[row];
        var l = v.Under;
        const double X = WantedBoardWindow.PosterX, Wide = WantedBoardWindow.PosterWidth, High = WantedBoardWindow.ListHeight - 6 - Top, Middle = WantedBoardWindow.Step / 2;
        bool over = c.State == WantedState.Claimed;
        Fill(l, X + 4, Top + 6, Wide, High, shade);
        Fill(l, X, Top, Wide, High, paper);
        ServerCanvas.Outline(l, Box(X + 4, Top + 4, Wide - 8, High - 8), 1, line);
        RenderingServer.CanvasItemAddCircle(l.Id, At(Middle, PinSize + 1), (float)PinSize, pin, true);
        RenderingServer.CanvasItemAddCircle(l.Id, At(Middle - 1.5, PinSize - .5), 1.5f, glint, true);
        Band(l, In(Card, "m_head", TextX, HeadY, TextWidth, 34), assets.Str(c.Head));
        if (c.Kind != null) Say(l, "m_sub", KindY, assets.Str(c.Kind));
        for (int i = 0; i < WantedBoardTable.MostDanger && c.Poster.Danger > 0; i++)
            RenderingServer.CanvasItemAddPolygon(l.Id, Array.ConvertAll(star, s => s + At(Middle + (i - (WantedBoardTable.MostDanger - 1) / 2.0) * StarStep, StarsY)), [i < c.Poster.Danger ? lit : unlit]);

        Fill(l, PictureX - 2, PictureY - 2, PictureSize + 4, PictureSize + 4, frame);
        Fill(l, PictureX, PictureY, PictureSize, PictureSize, behind);
        if (c.Poster.Icon > 0) DrawPicture(l, SignOf(pics, c.Poster.Icon), At(Middle - SignSize / 2, PictureY + (PictureSize - SignSize) / 2));
        else if (c.Picture.Length > 0) RowIcon(v, Box(PictureX, PictureY, PictureSize, PictureSize), c.Picture, gray: over);
        if (c.State != WantedState.Open)
        {
            var stamp = RowLayer(v);
            Fill(stamp, PictureX, PictureY + PictureSize - StampHigh, PictureSize, StampHigh, c.State == WantedState.InProgress ? taken : done);
            Band(stamp, In(Card, "m_stamp", PictureX, PictureY + PictureSize - StampHigh - 1, PictureSize, StampHigh), assets.Str(c.State == WantedState.InProgress ? "$s_wanted_board_taken" : "$s_wanted_board_done"), Colors.White);
        }

        Tell(l, "m_name", NameY, 42, c.Name);
        Tell(l, "m_say", LineY, 56, c.Line);
        Tell(l, "m_obj", GoalY, 56, c.Objective);
        Tell(l, "m_info", WhereY, 35, view.WhereText(c));
        if (over) { Tell(l, "m_reward", RibbonY, 140, assets.Str("$s_wanted_board_claimed")); return; }
        Fill(l, X, RibbonY, Wide, RibbonHigh, ribbon);
        Band(l, In(Card, "m_ribbon", TextX, RibbonY, TextWidth, 18), assets.Str("$s_wanted_board_reward"));
        for (int i = 0; i < c.Items.Count; i++) RowSlot(v, At(WantedBoardWindow.SlotX(i, c.Items.Count), WantedBoardWindow.SlotY), WantedBoardWindow.SlotSize, view, c.Items[i]);
        Say(l, "m_reward", GainsY, view.GainsText(c));
        if (c.State == WantedState.Open || c.Notice.Goal <= 0) return;
        Fill(l, TextX, GaugeY, TextWidth, GaugeHigh, gaugeBack);
        Fill(l, TextX, GaugeY, TextWidth * Math.Clamp((double)c.Notice.Progress / c.Notice.Goal, 0, 1), GaugeHigh, gauge);
        Say(l, "m_barLabel", CountY, WantedBoardView.ProgressText(c));
    }
}
