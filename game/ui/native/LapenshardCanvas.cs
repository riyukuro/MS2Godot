using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="LapenshardWindow"/>: the lapenshard movie's ground, tabs, lists and six slots, and its fusion page
/// (<see cref="LapenshardFilm"/>).</summary>
sealed partial class LapenshardCanvas : NativeWindowCanvas
{
    static readonly StringName NodeName = "LapenshardCanvas";

    public const string MovieName = "uilapenshardsystemdialog";
    const string Dialog = "UILapenshardSystemDialog", EquipPage = Dialog + "_EquipTab", Mark = Dialog + "_ToggleSlot/m_selected", Tab = "export_btn_tab", Exit = "export_btn_exit",
        Button = "export_btn_type_b_168_54", TakeButton = "export_btn_cancel", Bar = "export_scroll_dark", BarUp = Bar + "/upArrow", BarDown = Bar + "/downArrow", BarThumb = Bar + "/thumb";

    const int Lists = LapenshardWindowState.MostLists, FirstSecond = LapenshardWindow.Columns * LapenshardWindow.TallRows,
        ListSlots = FirstSecond + LapenshardWindow.Columns * LapenshardWindow.SecondRows, FirstWorn = ListSlots, FirstBoardSlot = FirstWorn + LapenshardWindowState.WornSlots;
    /// <summary>A tab's natural width; the bar makes its tabs wider.</summary>
    const double TabNatural = 72;
    static readonly Transform2D TabPlace = Transform2D.Identity.Scaled(new Vector2((float)(LapenshardWindow.TabWidth / TabNatural), 1));
    static Vector2 At(double x, double y) => new((float)x, (float)y);

    readonly LapenshardWindow win;
    readonly LapenshardWindowHost host;
    readonly LapenshardFilm film;
    readonly BagSlotLook look = new();
    readonly DrawLayer[] slots = new DrawLayer[FirstBoardSlot], markLights = new DrawLayer[ListSlots], pages = new DrawLayer[LapenshardWindowState.Pages],
        lights = new DrawLayer[LapenshardWindowState.WornSlots], glows = new DrawLayer[LapenshardWindowState.WornSlots];
    readonly Part[] marks = new Part[ListSlots], tabs = new Part[LapenshardWindowState.Pages], takes = new Part[LapenshardWindowState.WornSlots];
    readonly Part[,] bars = new Part[Lists, 3];
    readonly string[] markOf = new string[ListSlots];
    readonly double[] thumbHigh = new double[Lists];

    Part button, exit;
    string buttonKey;
    double thumbNatural;
    int page = -1;

    public LapenshardCanvas(LapenshardWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(MovieName, host, host.Window, assets, art, image, missing)
    {
        (win, this.host) = (host.Window, host);
        film = new LapenshardFilm(this, pics, assets.Str, win);
        Name = NodeName;
    }

    // ---- the pictures

    static NativePicture BackOf(NativePictures p) => p.Part(Dialog, "back", static (n, _) => n is null or "m_title", 0, Transform2D.Identity);
    /// <summary>What of a page lies still: its ground, the empty cells of its lists and its own words.</summary>
    static NativePicture GroundOf(NativePictures p, int tab) =>
        p.Part(tab == LapenshardWindowState.Fusion ? LapenshardFilm.Symbol : EquipPage, "ground", static (n, _) => n is null or "__id1_", 0, Transform2D.Identity);
    static NativePicture TabFace(NativePictures p, int frame, Transform2D place) => p.Part(Tab, "tab", static (n, _) => n is null or "textField", frame, place);
    static string SlotSymbol(int index) => Dialog + LapenshardWindowState.KindOfSlot(index) switch { 1 => "_EquipRed", 2 => "_EquipBlue", _ => "_EquipGreen" };
    static NativePicture PlateOf(NativePictures p, int index) => p.Part(SlotSymbol(index), "plate", static (n, _) => n == null, 0, Transform2D.Identity);
    /// <summary>The light round a slot under the mouse comes in with the slot's own frame for that.</summary>
    static string GlowOf(NativePictures p, int index)
    {
        foreach (var part in p.Tracks(SlotSymbol(index)).Parts) if (part.Name == null && part.First > 0) return $"{SlotSymbol(index)}/@{part.Depth},{part.First}";
        return null;
    }

    /// <summary>Everything the window can show, prepared before it is first opened.</summary>
    public static void Ask(NativePictures pics)
    {
        BackOf(pics);
        for (int t = 0; t < LapenshardWindowState.Pages; t++) GroundOf(pics, t);
        for (int i = 0; i < LapenshardWindowState.WornSlots; i += 2)
        {
            PlateOf(pics, i);
            pics.Sweep(SlotSymbol(i) + "/m_equipEffect");
            if (GlowOf(pics, i) is { } glow) pics.Sweep(glow);
        }
        foreach (var s in BagSlotLook.Symbols) pics.Get(s, 0);
        foreach (var s in new[] { Button, TakeButton, Exit, BarUp, BarDown, BarThumb, Mark }) Rests(pics, s);
        Rests(pics, Tab, f => { TabFace(pics, f, TabPlace); TabFace(pics, f, Transform2D.Identity); });
        pics.Get(Mark, 0);
        pics.Get(Clock, 1);
        LapenshardFilm.Ask(pics);
    }

    // ---- layers

    protected override void Make()
    {
        var back = NewLayer();
        var ground = BackOf(pics);
        DrawPicture(back, ground, Vector2.Zero);
        var title = NewLayer();
        foreach (var t in ground.Texts) DrawRich(title, t, assets.Str(LapenshardWindowState.TitleKey), Vector2.Zero, shrinks: true);
        for (int i = 0; i < tabs.Length; i++) tabs[i] = NewPart(Tab, i, DrawTab);
        for (int i = 0; i < pages.Length; i++) MakePage(i);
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
        }
        for (int i = 0; i < takes.Length; i++) MakeWorn(i, pages[LapenshardWindowState.Equip]);
        film.Make(pages[LapenshardWindowState.Fusion], At(LapenshardFilm.PageX, LapenshardFilm.PageY));
        button = NewPart(Button, 0, DrawButton);
        exit = NewPart(Exit, 0, DrawPart);
        Put(exit.Layer, At(LapenshardWindow.CloseX, LapenshardWindow.CloseY));
        MakeGlow();
    }

    void MakePage(int tab)
    {
        pages[tab] = NewLayer();
        var ground = GroundOf(pics, tab);
        DrawPicture(NewLayer(false, pages[tab]), ground, Vector2.Zero);
        var own = NewLayer(false, pages[tab]);
        foreach (var t in ground.Texts)
            if (tab == LapenshardWindowState.Equip) DrawAllLines(own, t, assets.Str(LapenshardWindowState.EquipHelp), Vector2.Zero, marked: true);
            else DrawRich(own, t, assets.Str(LapenshardWindowState.GivenTitle), Vector2.Zero, shrinks: true);
    }

    /// <summary>One of the six slots: its plate, the light of its colour, the lapenshard and the cross.</summary>
    void MakeWorn(int i, DrawLayer under)
    {
        var (x, y) = win.PlaceOf(new LapenHit(LapenPart.Worn, i));
        string symbol = SlotSymbol(i);
        var root = NewLayer(false, under);
        Put(root, At(x, y) - (pics.PlaceOf(symbol, "m_slot") ?? Vector2.Zero));
        DrawPicture(NewLayer(false, root), PlateOf(pics, i), Vector2.Zero);
        lights[i] = Endless(root, symbol + "/m_equipEffect", pics.PlaceOf(symbol, "m_equipEffect") ?? Vector2.Zero);
        if (GlowOf(pics, i) is { } glow) glows[i] = Endless(root, glow, Origin(symbol));
        slots[FirstWorn + i] = NewLayer(false, under);
        Put(slots[FirstWorn + i], At(x, y));
        takes[i] = NewPart(TakeButton, i, DrawPart, NewLayer(false, under));
        var (tx, ty) = win.PlaceOf(new LapenHit(LapenPart.Take, i));
        Put(takes[i].Layer, At(tx, ty));
    }

    Vector2 Origin(string symbol)
    {
        foreach (var part in pics.Tracks(symbol).Parts) if (part.Name == null && part.First > 0) return part.Frames[part.First].Xf.Origin;
        return Vector2.Zero;
    }

    /// <summary>A light that pulses as long as it is shown; the renderer plays it.</summary>
    DrawLayer Endless(DrawLayer under, string symbol, Vector2 at)
    {
        var l = NewLayer(false, under);
        Put(l, at);
        var clip = pics.Sweep(symbol);
        foreach (var p in clip.Parts) clip.Draw(NewLayer(p.Add, l), only: p);
        RenderingServer.CanvasItemSetVisible(l.Id, false);
        return l;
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
        bool info = (d & LapenDirty.Info) != 0, lists = (d & (LapenDirty.Info | LapenDirty.Lists)) != 0;
        if (page != win.Tab)
        {
            page = win.Tab;
            for (int i = 0; i < pages.Length; i++) RenderingServer.CanvasItemSetVisible(pages[i].Id, i == page);
        }
        if (win.Tab == LapenshardWindowState.Fusion)
        {
            if (info)
            {
                film.DrawBoard();
                for (int i = 0; i < LapenshardFilm.Slots; i++) if (!film.Keeps(i)) DrawSlot(FirstBoardSlot + i);
            }
            if ((d & (LapenDirty.Info | LapenDirty.Motion)) != 0) film.Step();
        }
        else if (info || (d & (LapenDirty.Worn | LapenDirty.Light)) != 0) DrawWorn(info || (d & LapenDirty.Worn) != 0);
        if (lists) DrawLists();
        if (lists || (d & LapenDirty.Bars) != 0) DrawBars();
        if (info || (d & LapenDirty.Tabs) != 0) DrawTabs();
        if (info || (d & LapenDirty.Button) != 0) ShowButton();
        if (lists || (d & (LapenDirty.Light | LapenDirty.Motion | LapenDirty.Worn)) != 0) DrawGlow();
    }

    string StateOf(LapenHit hit) => !win.Enabled(hit) ? "disabled" : win.Hover != hit ? "up" : win.Down(hit) ? "down" : "over";
    string SelectedStateOf(LapenHit hit) => win.Hover != hit ? "selected_up" : win.Down(hit) ? "selected_down" : "selected_over";
    void Turn(Part p, string state) { if (p.State != state) Show(p, state); }

    // ---- the tabs and the button

    void DrawTabs()
    {
        for (int i = 0; i < tabs.Length; i++)
        {
            var hit = new LapenHit(LapenPart.Tab, i);
            Turn(tabs[i], i == win.Tab ? SelectedStateOf(hit) : StateOf(hit));
        }
        Turn(exit, StateOf(new(LapenPart.Close)));
    }

    void DrawTab(Part p)
    {
        var (x, y) = win.PlaceOf(new LapenHit(LapenPart.Tab, p.Index));
        DrawPicture(p.Layer, TabFace(pics, p.Frame, TabPlace), At(x, y));
        foreach (var t in TabFace(pics, p.Frame, Transform2D.Identity).Texts)
            DrawText(p.Layer, t with { Rect = new Rect2(1, t.Rect.Position.Y, (float)LapenshardWindow.TabWidth - 2, t.Rect.Size.Y) },
                host.TabName(p.Index), At(x, y));
    }

    void ShowButton()
    {
        bool renamed = buttonKey != win.ButtonLabel;
        buttonKey = win.ButtonLabel;
        if (!win.ButtonOn) Hide(button);          // the original has none either from the press until the result stands
        else if (StateOf(new(LapenPart.Submit)) is var state && button.State != state) Show(button, state);
        else if (renamed) { button.Layer.Clear(); DrawButton(button); }
    }

    void DrawButton(Part p)
    {
        var at = At(LapenshardWindow.ButtonX, LapenshardWindow.ButtonY);
        var pic = pics.Get(p.Symbol, p.Frame);
        DrawPicture(p.Layer, pic, at);
        if (pic.Texts.Count > 0 && buttonKey != null) DrawTextWithin(p.Layer, pic.Texts[0], assets.Str(buttonKey), at, EnchantCanvas.ButtonRoom);
    }

    // ---- what is worn

    void DrawWorn(bool all)
    {
        for (int i = 0; i < takes.Length; i++)
        {
            if (all)
            {
                DrawSlot(FirstWorn + i);
                RenderingServer.CanvasItemSetVisible(lights[i].Id, win.IsLit(i));
            }
            bool on = win.Hover is { Part: LapenPart.Worn or LapenPart.Take } h && h.Index == i;
            if (glows[i] != null) RenderingServer.CanvasItemSetVisible(glows[i].Id, on);
            // the cross is there for the slot under the mouse
            if (on && win.IsWorn(i)) Turn(takes[i], StateOf(new(LapenPart.Take, i))); else Hide(takes[i]);
        }
    }

    // ---- the lists

    static int ListAt(int slot) => slot < FirstSecond ? 0 : 1;
    static int ShownAt(int slot) => slot < FirstSecond ? slot : slot - FirstSecond;
    bool InView(int slot) => win.ListShown(ListAt(slot)) && ShownAt(slot) < win.ShownSlots(ListAt(slot));
    string ListBinding(int slot) => InView(slot)
        ? LapenshardWindowState.BindingOf(win.List(ListAt(slot)), win.IndexOf(ListAt(slot), ShownAt(slot))) : null;

    protected override void DrawSlot(int slot)
    {
        var layer = slot >= FirstBoardSlot ? film.Slot(slot - FirstBoardSlot) : slots[slot];
        if (layer == null) return;
        if (BindingAt(slot) is { } binding) win.Read(binding, look); else look.Clear();
        DrawSlotLook(layer, slot, look, false);
    }

    /// <summary>What stands in a slot, of the lists, of those worn or of the page; null for an empty one and one the page does not show.</summary>
    string BindingAt(int slot) => slot >= FirstBoardSlot ? LapenshardFilm.BindingOf(win, slot - FirstBoardSlot)
        : slot < FirstWorn ? ListBinding(slot) : win.IsWorn(slot - FirstWorn) ? LapenshardWindowState.WornBinding(slot - FirstWorn) : null;
    protected override BagSlotLook ShownLook(int slot) => BindingAt(slot) is { } binding ? win.Read(binding, look) : null;

    protected override void AskNear()
    {
        for (int list = 0; list < Lists; list++)
        {
            if (!win.ListShown(list)) continue;
            for (int i = 0; i < LapenshardWindow.Columns; i++) { NearSlot(list, i - LapenshardWindow.Columns); NearSlot(list, i + win.ShownSlots(list)); }
        }
    }
    void NearSlot(int list, int shown)
    {
        if (LapenshardWindowState.BindingOf(win.List(list), win.IndexOf(list, shown)) is { } binding) Near(win.Read(binding, look).Icon);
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
            string binding = ListBinding(i);
            if (binding != null) { Put(slots[i], SlotAt(i)); DrawSlot(i); } else slots[i].Clear();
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
            if (!win.HasList(i)) { Hide(up); Hide(down); Hide(thumb); continue; }
            var scroll = win.Scroll(i);
            LapenPart first = i == 0 ? LapenPart.ItemUp : LapenPart.SecondUp;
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

    /// <summary>The light over the slot under the mouse. The six slots have their own.</summary>
    void DrawGlow()
    {
        var h = win.Hover;
        int slot = h.Part switch
        {
            LapenPart.Item => h.Index - win.IndexOf(0, 0),
            LapenPart.Second => FirstSecond + h.Index - win.IndexOf(1, 0),
            LapenPart.Source => FirstBoardSlot + LapenshardFilm.Source,
            LapenPart.Next => FirstBoardSlot + LapenshardFilm.Next,
            LapenPart.Result => FirstBoardSlot + LapenshardFilm.Result,
            LapenPart.Line => FirstBoardSlot + LapenshardFilm.FirstLine + h.Index,
            _ => -1,
        };
        var (x, y) = slot < 0 ? (0, 0) : win.PlaceOf(h);
        GlowOn(slot, At(x, y), (float)(LapenshardWindow.SizeOf(h) / LapenshardWindow.SlotSize));
    }
}
