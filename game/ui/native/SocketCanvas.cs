using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="SocketWindow"/>: the gems and sockets movie's ground, tabs and item lists around the open page
/// (<see cref="SocketFilm"/>).</summary>
sealed partial class SocketCanvas : NativeWindowCanvas
{
    static readonly StringName NodeName = "SocketCanvas";

    public const string MovieName = "uiitemsocketsystemdialog";
    const string Dialog = "UIItemSocketSystemDialog", Mark = Dialog + "_slot/m_selected", Tab = "export_btn_tab", Exit = "export_btn_exit",
        Button = "export_btn_type_b_168_54", InfoButton = "export_btn_info", TakeButton = "export_btn_cancel",
        Bar = "export_scroll_dark", BarUp = Bar + "/upArrow", BarDown = Bar + "/downArrow", BarThumb = Bar + "/thumb";

    const int Lists = SocketWindowState.MostLists, FirstSecond = SocketWindow.Columns * SocketWindow.TallRows,
        ListSlots = FirstSecond + SocketWindow.Columns * SocketWindow.ShortRows, FirstBoardSlot = ListSlots;
    /// <summary>A tab's natural width; the bar makes its tabs wider.</summary>
    const double TabNatural = 72;
    static readonly Transform2D TabPlace = Transform2D.Identity.Scaled(new Vector2((float)(SocketWindow.TabWidth / TabNatural), 1));
    static Vector2 At(double x, double y) => new((float)x, (float)y);

    readonly SocketWindow win;
    readonly SocketFilm film;
    readonly BagSlotLook look = new();
    readonly DrawLayer[] slots = new DrawLayer[ListSlots], markLights = new DrawLayer[ListSlots], grounds = new DrawLayer[Lists];
    readonly Part[] marks = new Part[ListSlots], tabs = new Part[SocketWindowState.Pages], infos = new Part[Lists], takes = new Part[SocketWindow.MostHoles];
    readonly Part[,] bars = new Part[Lists, 3];
    readonly string[] markOf = new string[ListSlots];
    readonly double[] thumbHigh = new double[Lists];

    DrawLayer words;
    Part button, exit;
    string buttonKey;
    double thumbNatural;
    (int Tab, int Lists, bool Second, string Help, bool Result) framed = (-1, 0, false, null, false);

    public SocketCanvas(SocketWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(MovieName, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        film = new SocketFilm(this, pics, assets.Str, win);
        Name = NodeName;
    }

    // ---- the pictures

    static NativePicture BackOf(NativePictures p) => p.Part(Dialog, "back", static (n, _) => n is null or "m_title", 0, Transform2D.Identity);
    static string ListOf(int tab, int list) => SocketFilm.Symbols[tab] + "/m_slots" + (list == 0 ? "0" : "1");
    /// <summary>The ground a list stands on, placed from <see cref="GroundPlace"/>. The gem upgrade's only list is not a part of its own: its
    /// ground is one of the page's.</summary>
    static NativePicture GroundOf(NativePictures p, int tab, int list) =>
        p.Part(HasList(p, tab, list) ? ListOf(tab, list) : SocketFilm.Symbols[tab], "ground", static (n, _) => n == null, 0, Transform2D.Identity);
    Vector2 GroundPlace(int list)
    {
        var page = At(SocketWindow.PageX, SocketWindow.PageY);
        if (win.ListCount == 1) return pics.PlaceOf(SocketFilm.Symbols[win.Tab], "m_slots0") + page ?? page;
        // a list with a title has its slots 25 below its corner
        return At(SocketWindow.ListX, win.ListY(list) - 25);
    }
    static NativePicture TabFace(NativePictures p, int frame, Transform2D place) => p.Part(Tab, "tab", static (n, _) => n is null or "textField", frame, place);
    static bool HasList(NativePictures p, int tab, int list) => p.PlaceOf(SocketFilm.Symbols[tab], list == 0 ? "m_slots0" : "m_slots1") != null;

    /// <summary>Everything the window can show, prepared before it is first opened.</summary>
    public static void Ask(NativePictures pics)
    {
        BackOf(pics);
        for (int t = 0; t < SocketWindowState.Pages; t++)
        {
            if (!pics.Has(SocketFilm.Symbols[t])) continue;
            for (int i = 0; i < Lists; i++)
            {
                if (!HasList(pics, t, i)) { if (i == 0) GroundOf(pics, t, 0); continue; }
                GroundOf(pics, t, i);
                pics.Get(ListOf(t, i) + "/m_title");
            }
            if (HasList(pics, t, 1)) pics.Get(SocketFilm.Symbols[t] + "/m_msgSlots1");
        }
        foreach (var s in BagSlotLook.Symbols) pics.Get(s, 0);
        foreach (var s in new[] { Button, InfoButton, TakeButton, Exit, BarUp, BarDown, BarThumb, Mark }) Rests(pics, s);
        Rests(pics, Tab, f => { TabFace(pics, f, TabPlace); TabFace(pics, f, Transform2D.Identity); });
        pics.Get(Mark, 0);
        pics.Get(Clock, 1);
        SocketFilm.Ask(pics);
    }

    // ---- layers

    protected override void Make()
    {
        var back = NewLayer();
        var ground = BackOf(pics);
        DrawPicture(back, ground, Vector2.Zero);
        var title = NewLayer();
        foreach (var t in ground.Texts) DrawRich(title, t, assets.Str("$s_itemsocketsystem_title"), Vector2.Zero, shrinks: true);
        for (int i = 0; i < tabs.Length; i++) tabs[i] = NewPart(Tab, i, DrawTab);
        for (int i = 0; i < Lists; i++) grounds[i] = NewLayer();
        words = NewLayer();
        for (int i = 0; i < ListSlots; i++) slots[i] = NewLayer();
        for (int i = 0; i < ListSlots; i++)
        {
            marks[i] = NewPart(Mark, i, DrawMark);
            markLights[i] = NewLayer(true);
        }
        for (int i = 0; i < Lists; i++)
        {
            bars[i, 0] = NewPart(BarUp, i, DrawPart);
            bars[i, 1] = NewPart(BarDown, i, DrawPart);
            bars[i, 2] = NewPart(BarThumb, i, DrawThumb);
            infos[i] = NewPart(InfoButton, i, DrawPart);
        }
        film.Make(null, At(SocketWindow.PageX, SocketWindow.PageY));
        for (int i = 0; i < takes.Length; i++)
            if (film.Take(SocketWindowState.Equip, i) is { } at) takes[i] = NewPart(TakeButton, i, DrawPart, at);
        button = NewPart(Button, 0, DrawButton);
        exit = NewPart(Exit, 0, DrawPart);
        Put(exit.Layer, At(SocketWindow.CloseX, SocketWindow.CloseY));
        MakeGlow();
    }

    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));
    void DrawPart(Part p) => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero);

    /// <summary>The thumb is as long as the shown rows' share of the track.</summary>
    void DrawThumb(Part p)
    {
        if (thumbNatural == 0) thumbNatural = pics.Get(p.Symbol, 0).Bounds.Size.Y;
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Transform2D.Identity.Scaled(new Vector2(1, (float)(win.Scroll(p.Index).ThumbHeight / thumbNatural)))), Vector2.Zero);
    }

    // ---- filling

    protected override void Fill()
    {
        var d = win.TakeDirty();
        bool info = (d & SocketDirty.Info) != 0, lists = (d & (SocketDirty.Info | SocketDirty.Lists)) != 0;
        if (info)
        {
            film.DrawBoard();
            for (int i = 0; i < SocketFilm.Slots; i++) DrawSlot(FirstBoardSlot + i);
            DrawFrames();
        }
        if ((d & (SocketDirty.Info | SocketDirty.Motion)) != 0) film.Step();
        if (lists) DrawLists();
        if (lists || (d & SocketDirty.Bars) != 0) DrawBars();
        if (info || (d & SocketDirty.Tabs) != 0) DrawTabs();
        if (info || (d & SocketDirty.Button) != 0) ShowButtons();
        if (lists || (d & (SocketDirty.Light | SocketDirty.Motion)) != 0) DrawGlow();
    }

    string StateOf(SocketHit hit) => !win.Enabled(hit) ? "disabled" : win.Hover != hit ? "up" : win.Down(hit) ? "down" : "over";
    string SelectedStateOf(SocketHit hit) => win.Hover != hit ? "selected_up" : win.Down(hit) ? "selected_down" : "selected_over";
    void Turn(Part p, string state) { if (p.State != state) Show(p, state); }

    // ---- the tabs and the buttons

    void DrawTabs()
    {
        for (int i = 0; i < tabs.Length; i++)
        {
            var hit = new SocketHit(SocketPart.Tab, i);
            if (i >= win.Tabs.Count) Hide(tabs[i]); else Turn(tabs[i], win.Tabs[i] == win.Tab ? SelectedStateOf(hit) : StateOf(hit));
        }
        for (int i = 0; i < Lists; i++)
        {
            var hit = new SocketHit(SocketPart.Info, i);
            if (win.InfoKey(i) == null) { Hide(infos[i]); continue; }
            var (x, y) = win.PlaceOf(hit);
            Put(infos[i].Layer, At(x, y));
            Turn(infos[i], StateOf(hit));
        }
        Turn(exit, StateOf(new(SocketPart.Close)));
    }

    void DrawTab(Part p)
    {
        var (x, y) = win.PlaceOf(new SocketHit(SocketPart.Tab, p.Index));
        DrawPicture(p.Layer, TabFace(pics, p.Frame, TabPlace), At(x, y));
        foreach (var t in TabFace(pics, p.Frame, Transform2D.Identity).Texts)
            DrawText(p.Layer, t with { Rect = new Rect2(1, t.Rect.Position.Y, (float)SocketWindow.TabWidth - 2, t.Rect.Size.Y) },
                assets.Str("$s_itemsocketsystem_tab_" + SocketWindowState.PageNames[win.Tabs[p.Index]]), At(x, y));
    }

    void ShowButtons()
    {
        bool renamed = buttonKey != win.ButtonLabel;
        buttonKey = win.ButtonLabel;
        if (!win.ButtonShown) Hide(button);
        else if (StateOf(new(SocketPart.Submit)) is var state && button.State != state) Show(button, state);
        else if (renamed) { button.Layer.Clear(); DrawButton(button); }
        for (int i = 0; i < takes.Length; i++)
            if (takes[i] is { } take)
                if (win.Tab == SocketWindowState.Equip && win.CanTakeOut(i)) Turn(take, StateOf(new(SocketPart.Take, i))); else Hide(take);
    }

    void DrawButton(Part p)
    {
        var at = At(SocketWindow.ButtonX, SocketWindow.ButtonY);
        var pic = pics.Get(p.Symbol, p.Frame);
        DrawPicture(p.Layer, pic, at);
        if (pic.Texts.Count > 0 && buttonKey != null) DrawTextWithin(p.Layer, pic.Texts[0], assets.Str(buttonKey), at, EnchantCanvas.ButtonRoom);
    }

    // ---- the lists

    /// <summary>The lists' grounds and titles, and the text that stands in the second one's place.</summary>
    void DrawFrames()
    {
        var now = (win.Tab, win.ListCount, win.ListShown(1), win.HelpNow, win.IsResult);
        if (now == framed) return;
        framed = now;
        words.Clear();
        for (int i = 0; i < Lists; i++)
        {
            grounds[i].Clear();
            if (!win.ListShown(i)) continue;
            DrawPicture(grounds[i], GroundOf(pics, win.Tab, i), GroundPlace(i));
            if (SocketWindowState.TitleKey(win.Tab, i) is not { } key) continue;
            foreach (var t in pics.Get(ListOf(win.Tab, i) + "/m_title").Texts)
                DrawRich(words, t, assets.Str(key), At(SocketWindow.TitleX, win.ListY(i) - SocketWindow.TitleUp), shrinks: true);
        }
        if (win.HelpNow is { } help)
        {
            string page = SocketFilm.Symbols[win.Tab];
            foreach (var t in pics.Get(page + "/m_msgSlots1").Texts)
                DrawAllLines(words, t, assets.Str(help), At(SocketWindow.PageX, SocketWindow.PageY) + (pics.PlaceOf(page, "m_msgSlots1") ?? At(400, 297)), marked: true, centred: true);
        }
    }

    static int ListAt(int slot) => slot < FirstSecond ? 0 : 1;
    int ShownAt(int slot) => slot < FirstSecond ? slot : slot - FirstSecond;
    bool InView(int slot) => win.ListShown(ListAt(slot)) && ShownAt(slot) < win.ShownSlots;
    string ListBinding(int slot) => InView(slot)
        ? SocketWindowState.BindingOf(win.List(ListAt(slot)), win.IndexOf(ListAt(slot), ShownAt(slot))) : null;

    static SocketHit BoardHit(int slot) => slot switch
    {
        SocketFilm.Chosen => new(SocketPart.Chosen),
        SocketFilm.Other => new(SocketPart.Other),
        SocketFilm.Equip => new(SocketPart.Equip),
        < SocketFilm.FirstHole => new(SocketPart.Line, slot - SocketFilm.FirstLine),
        _ => new(SocketPart.Hole, slot - SocketFilm.FirstHole),
    };

    protected override void DrawSlot(int slot)
    {
        bool board = slot >= FirstBoardSlot;
        var layer = board ? film.Slot(slot - FirstBoardSlot) : slots[slot];
        if (layer == null) return;
        if (!board && !InView(slot)) { layer.Clear(); return; }
        string binding = BindingAt(slot);
        if (binding != null) win.Read(binding, look); else look.Clear();
        DrawSlotLook(layer, slot, look, false);
    }

    /// <summary>What stands in a slot, of the lists or of the page; null for an empty one and one the page does not show.</summary>
    string BindingAt(int slot) => slot >= FirstBoardSlot ? win.BindingOf(BoardHit(slot - FirstBoardSlot)) : ListBinding(slot);
    protected override BagSlotLook ShownLook(int slot) => BindingAt(slot) is { } binding ? win.Read(binding, look) : null;

    protected override void AskNear()
    {
        for (int list = 0; list < Lists; list++)
        {
            if (!win.ListShown(list)) continue;
            for (int i = 0; i < SocketWindow.Columns; i++) { NearSlot(list, i - SocketWindow.Columns); NearSlot(list, i + win.ShownSlots); }
        }
    }
    void NearSlot(int list, int shown)
    {
        if (SocketWindowState.BindingOf(win.List(list), win.IndexOf(list, shown)) is { } binding) Near(win.Read(binding, look).Icon);
    }

    Vector2 SlotAt(int slot)
    {
        var (x, y) = win.SlotPlace(ListAt(slot), ShownAt(slot));
        return At(x, y);
    }

    void DrawLists()
    {
        for (int i = 0; i < ListSlots; i++)
        {
            if (InView(i)) Put(slots[i], SlotAt(i));
            DrawSlot(i);
            string binding = ListBinding(i);
            if (binding != markOf[i]) { Hide(marks[i]); markLights[i].Clear(); markOf[i] = binding; }
            if (binding != null && win.Marked(ListAt(i), win.IndexOf(ListAt(i), ShownAt(i)))) Turn(marks[i], "selected");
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

    void DrawBars()
    {
        for (int i = 0; i < Lists; i++)
        {
            Part up = bars[i, 0], down = bars[i, 1], thumb = bars[i, 2];
            if (!win.ListShown(i)) { Hide(up); Hide(down); Hide(thumb); continue; }
            var scroll = win.Scroll(i);
            SocketPart first = i == 0 ? SocketPart.ItemUp : SocketPart.SecondUp;
            Put(up.Layer, At(scroll.X, scroll.Y));
            Put(down.Layer, At(scroll.X, scroll.Y + scroll.Arrow + scroll.Track));
            Put(thumb.Layer, At(scroll.X, scroll.ThumbY));
            Turn(up, StateOf(new(first)));
            Turn(down, StateOf(new(first + 1)));
            if (scroll.Last == 0) Hide(thumb);
            else if (thumbHigh[i] != scroll.ThumbHeight && thumb.State != null) { thumb.Layer.Clear(); DrawThumb(thumb); }
            thumbHigh[i] = scroll.ThumbHeight;
            if (scroll.Last > 0) Turn(thumb, scroll.Dragging ? "down" : StateOf(new(first + 2)));
        }
    }

    void DrawGlow()
    {
        var h = win.Hover;
        int slot = h.Part switch
        {
            SocketPart.Item => h.Index - win.IndexOf(0, 0),
            SocketPart.Second => FirstSecond + h.Index - win.IndexOf(1, 0),
            SocketPart.Chosen => FirstBoardSlot + SocketFilm.Chosen,
            SocketPart.Other => FirstBoardSlot + SocketFilm.Other,
            SocketPart.Equip => FirstBoardSlot + SocketFilm.Equip,
            SocketPart.Line => FirstBoardSlot + SocketFilm.FirstLine + h.Index,
            SocketPart.Hole => FirstBoardSlot + SocketFilm.FirstHole + h.Index,
            _ => -1,
        };
        var (x, y) = slot < 0 ? (0, 0) : win.PlaceOf(h);
        GlowOn(slot, At(x, y));
    }
}
