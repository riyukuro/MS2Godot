using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="BoardWindow"/>: the ground and the list of the limit break or the transfer movie around its board
/// (<see cref="BoardFilm"/>).</summary>
sealed partial class BoardCanvas : NativeWindowCanvas
{
    static readonly StringName NodeName = "BoardCanvas";

    public const string LimitBreakMovie = "uiunlimitedenchantdialog", TransferMovie = "uiitemenchanttransformdialog";
    const string Button = "export_btn_type_b_168_54", Bar = "export_scroll_dark",
        BarUp = Bar + "/upArrow", BarDown = Bar + "/downArrow", BarThumb = Bar + "/thumb";

    const int BagSlots = BoardWindow.ShownSlots, FirstBoardSlot = BagSlots;
    static Vector2 At(double x, double y) => new((float)x, (float)y);

    readonly BoardWindow win;
    readonly BoardFilm film;
    readonly string mark;
    readonly BagSlotLook look = new();
    readonly DrawLayer[] slots = new DrawLayer[BagSlots], markLights = new DrawLayer[BagSlots];
    readonly Part[] marks = new Part[BagSlots], bar = new Part[3];
    readonly string[] markOf = new string[BagSlots];

    Part button;
    string buttonKey;
    double thumbHigh, thumbNatural;

    public BoardCanvas(BoardWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(MovieOf(host.Window.Kind), host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        mark = MarkOf(win.Kind);
        win.Row = BoardFilm.RowIn(pics, win.Kind);
        film = new BoardFilm(this, pics, assets.Str, win);
        Name = NodeName;
    }

    public static string MovieOf(BoardKind kind) => kind == BoardKind.LimitBreak ? LimitBreakMovie : TransferMovie;

    // ---- pictures

    static string DialogOf(BoardKind kind) => kind == BoardKind.LimitBreak ? "UIUnlimitedEnchantDialog" : "uiitemenchanttransformdialog";
    static string MarkOf(BoardKind kind) => DialogOf(kind) + "_slot/m_selected";
    static NativePicture BackOf(NativePictures pics, BoardKind kind) => pics.Part(DialogOf(kind), "back", static (n, _) => n == null, 0, Transform2D.Identity);
    /// <summary>What stands over the list; the transfer's movie has it in the list's own clip.</summary>
    static NativePicture HeadOf(NativePictures pics, BoardKind kind) => kind == BoardKind.LimitBreak
        ? pics.Part(DialogOf(kind), "head", static (n, _) => n is "m_title" or "m_warning", 0, Transform2D.Identity)
        : pics.Part(DialogOf(kind), "head", static (n, _) => n is null or "m_title" or "m_warning", 0, Transform2D.Identity, "m_targetItems");

    /// <summary>Names every picture the window draws, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures pics, BoardKind kind)
    {
        BackOf(pics, kind); HeadOf(pics, kind);
        foreach (var s in BagSlotLook.Symbols) pics.Get(s, 0);
        foreach (var s in new[] { Button, BarUp, BarDown, BarThumb, MarkOf(kind) }) Rests(pics, s);
        pics.Get(MarkOf(kind), 0);
        pics.Get(Clock, 1);
        BoardFilm.Ask(pics, kind);
    }
    public static void AskLimitBreak(NativePictures pics) => Ask(pics, BoardKind.LimitBreak);
    public static void AskTransfer(NativePictures pics) => Ask(pics, BoardKind.Transfer);

    // ---- layers

    protected override void Make()
    {
        var back = NewLayer();
        DrawPicture(back, BackOf(pics, win.Kind), Vector2.Zero);
        var head = HeadOf(pics, win.Kind);
        DrawPicture(back, head, Vector2.Zero);
        var texts = NewLayer();
        bool limit = win.Kind == BoardKind.LimitBreak;
        foreach (var t in head.Texts)       // the transfer's movie draws its two lines this much lower than their fields stand
            DrawRich(texts, t, assets.Str(t.Name == "m_title" ? limit ? "$s_unlimited_enchant_dialog_title" : "$s_item_enchant_transform_title"
                : limit ? "$s_unlimited_enchant_dialog_notice" : "$s_item_enchant_transform_notice"), new Vector2(0, limit ? 0 : t.Name == "m_title" ? 2 : 1), shrinks: true);
        for (int i = 0; i < BagSlots; i++) Put(slots[i] = NewLayer(), SlotAt(i));
        for (int i = 0; i < BagSlots; i++)
        {
            marks[i] = NewPart(mark, i, DrawMark);
            markLights[i] = NewLayer(true);
        }
        bar[0] = NewPart(BarUp, 0, DrawPart);
        bar[1] = NewPart(BarDown, 0, DrawPart);
        bar[2] = NewPart(BarThumb, 0, DrawThumb);
        film.Make(null, At(BoardWindow.BoardX, BoardWindow.BoardY));
        button = NewPart(Button, 0, DrawButton);
        MakeGlow();
    }

    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));
    void DrawPart(Part p) => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero);

    /// <summary>The thumb is as long as the shown rows' share of the track.</summary>
    void DrawThumb(Part p)
    {
        if (thumbNatural == 0) thumbNatural = pics.Get(p.Symbol, 0).Bounds.Size.Y;
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Transform2D.Identity.Scaled(new Vector2(1, (float)(win.ItemScroll.ThumbHeight / thumbNatural)))), Vector2.Zero);
    }

    // ---- filling

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if ((d & (BoardDirty.Info | BoardDirty.Values)) != 0)
        {
            for (int i = 0; i < BoardFilm.Slots; i++) DrawSlot(FirstBoardSlot + i);
            film.DrawTexts();
        }
        if ((d & (BoardDirty.Info | BoardDirty.Motion)) != 0) film.Step();
        if ((d & (BoardDirty.Info | BoardDirty.Items)) != 0) DrawBag();
        if ((d & (BoardDirty.Items | BoardDirty.ItemBar | BoardDirty.Light)) != 0) DrawBar();
        if ((d & (BoardDirty.Info | BoardDirty.Button | BoardDirty.Light)) != 0) ShowButton();
        if ((d & (BoardDirty.Info | BoardDirty.Items | BoardDirty.Values | BoardDirty.Light | BoardDirty.Motion)) != 0) DrawGlow();
    }

    string StateOf(BoardPart part)
    {
        var hit = new BoardHit(part);
        return !win.Enabled(hit) ? "disabled" : win.Hover != hit ? "up" : win.Down(hit) ? "down" : "over";
    }

    void ShowButton()
    {
        bool renamed = buttonKey != win.ButtonLabel;
        buttonKey = win.ButtonLabel;
        if (!win.ButtonShown) { Hide(button); return; }
        string state = StateOf(BoardPart.Submit);
        if (button.State != state) Show(button, state);
        else if (renamed) { button.Layer.Clear(); DrawButton(button); }
    }

    void DrawButton(Part p)
    {
        var at = At(BoardWindow.ButtonX, BoardWindow.ButtonY);
        var pic = pics.Get(p.Symbol, p.Frame);
        DrawPicture(p.Layer, pic, at);
        if (pic.Texts.Count > 0 && buttonKey != null) DrawTextWithin(p.Layer, pic.Texts[0], assets.Str(buttonKey), at, EnchantCanvas.ButtonRoom);
    }

    // ---- slots

    static Vector2 SlotAt(int slot)
    {
        var (x, y) = BoardWindow.SlotPlace(slot);
        return At(x, y);
    }

    protected override void DrawSlot(int slot)
    {
        var layer = slot < BagSlots ? slots[slot] : film.Slot(slot - FirstBoardSlot);
        if (layer == null) return;
        string binding = BindingAt(slot);
        if (binding != null) win.Read(binding, look); else look.Clear();
        DrawSlotLook(layer, slot, look, false);
    }

    /// <summary>What stands in a slot, of the list or of the board; null for an empty one.</summary>
    string BindingAt(int slot) => slot < BagSlots ? win.ItemBinding(slot) : BoardFilm.BindingOf(win, slot - FirstBoardSlot);
    protected override BagSlotLook ShownLook(int slot) => BindingAt(slot) is { } binding ? win.Read(binding, look) : null;

    protected override void AskNear()
    {
        for (int i = 0; i < BoardWindow.Columns; i++) { NearSlot(i - BoardWindow.Columns); NearSlot(i + BagSlots); }
    }
    void NearSlot(int slot)
    {
        if (win.ItemBinding(slot) is { } binding) Near(win.Read(binding, look).Icon);
    }

    void DrawBag()
    {
        for (int i = 0; i < BagSlots; i++)
        {
            DrawSlot(i);
            string binding = win.ItemBinding(i);
            if (binding != markOf[i]) { Hide(marks[i]); markLights[i].Clear(); markOf[i] = binding; }
            if (binding != null && win.Marked != 0 && win.ItemAt(binding) == win.Marked) { if (marks[i].State != "selected") Show(marks[i], "selected"); }
            else if (marks[i].State == "selected") Show(marks[i], "released");
        }
    }

    void DrawMark(Part p)
    {
        var at = SlotAt(p.Index);
        var pic = pics.Get(p.Symbol, p.Frame);
        DrawPicture(p.Layer, pic, at);
        markLights[p.Index].Clear();
        DrawPicture(markLights[p.Index], pic, at, true);
    }

    void DrawBar()
    {
        var scroll = win.ItemScroll;
        Put(bar[0].Layer, At(scroll.X, scroll.Y));
        Put(bar[1].Layer, At(scroll.X, scroll.Y + scroll.Arrow + scroll.Track));
        Put(bar[2].Layer, At(scroll.X, scroll.ThumbY));
        if (StateOf(BoardPart.ItemUp) is var u && bar[0].State != u) Show(bar[0], u);
        if (StateOf(BoardPart.ItemDown) is var w && bar[1].State != w) Show(bar[1], w);
        if (scroll.Last == 0) Hide(bar[2]);
        else if (thumbHigh != scroll.ThumbHeight && bar[2].State != null) { bar[2].Layer.Clear(); DrawThumb(bar[2]); }
        thumbHigh = scroll.ThumbHeight;
        if (scroll.Last > 0 && (scroll.Dragging ? "down" : StateOf(BoardPart.ItemThumb)) is var t && bar[2].State != t) Show(bar[2], t);
    }

    void DrawGlow()
    {
        var h = win.Hover;
        int slot = h.Part switch
        {
            BoardPart.Item => h.Index - win.ItemScroll.First * BoardWindow.Columns,
            BoardPart.Chosen => FirstBoardSlot + BoardFilm.Chosen,
            BoardPart.Result => FirstBoardSlot + BoardFilm.Result,
            BoardPart.Line => FirstBoardSlot + BoardFilm.FirstLine + h.Index,
            _ => -1,
        };
        var (x, y) = slot < 0 ? (0, 0) : win.PlaceOf(h);
        GlowOn(slot, At(x, y));
    }
}
