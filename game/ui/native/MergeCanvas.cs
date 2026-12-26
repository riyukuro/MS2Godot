using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="MergeWindow"/>: the item merge movie's ground, its two lists and its button around the scene with the moulds
/// (<see cref="MergeFilm"/>).</summary>
sealed partial class MergeCanvas : NativeWindowCanvas
{
    static readonly StringName NodeName = "MergeCanvas";

    public const string Movie = "uiitemmergeoptiondialog";
    /// <summary>A slot of the two lists, and its rim for an item with a merged value.</summary>
    public const string SlotOf = MergeFilm.Dialog + "_ingredientSlot", Rim = "m_optionBG";
    const string Dialog = MergeFilm.Dialog, Button = "export_btn_type_c_186", Info = "export_btn_info", Bar = "export_scroll_dark", BarUp = Bar + "/upArrow",
        BarDown = Bar + "/downArrow", BarThumb = Bar + "/thumb", Mark = SlotOf + "/m_selected", OverLight = SlotOf + "/@27,20",
        Row = Dialog + "_mergeOption", Values = Dialog + "_option", ValuesThumb = Dialog + "_scroll_thumb", ValuesBar = "m_scrollBar";
    const int GroundDepth = 1, Shown = MergeWindowState.Columns * MergeWindowState.ShownRows, AllSlots = 2 * Shown;

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static Vector2 At(MergeWindow.Rect box) => At(box.X, box.Y);
    static Transform2D Scaled(double x, double y) => new(new Vector2((float)x, 0), new Vector2(0, (float)y), Vector2.Zero);
    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));

    readonly MergeWindow win;
    readonly BagSlotLook look = new();
    readonly DrawLayer[] slots = new DrawLayer[AllSlots], markLights = new DrawLayer[AllSlots];
    readonly Part[] marks = new Part[AllSlots], bars = new Part[3 * MergeWindow.Bars], infos = new Part[2], values = new Part[2];
    readonly string[] markOf = new string[AllSlots];
    readonly double[] thumbs = new double[MergeWindow.Bars];
    MergeFilm film;
    DrawLayer closed, rows, track, second, secondBar;
    Part button;
    string buttonLabel;
    double listThumb, valuesThumb;

    public MergeCanvas(MergeWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    protected override string SlotLight => OverLight;

    // ---- pictures

    static NativePicture Bag(NativePictures p, string bag) => p.Part(Dialog, "bag", static (n, _) => n == null, 0, Transform2D.Identity, bag);

    /// <summary>The bar beside the values without the thumb it has in the layout.</summary>
    static NativePicture TrackOf(NativePictures p) => p.Part(Values, "track", static (n, _) => n == "track", 0, Transform2D.Identity, ValuesBar);

    /// <summary>Names every picture the window draws, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures p)
    {
        MergeFilm.Ask(p);
        Bag(p, "m_itemBag");
        Bag(p, "m_ingredientBag");
        foreach (string s in new[] { "m_itemBagDesc", "m_ingredientBagDesc", "m_closeMsg", "m_priceTxt" }) Only(p, Dialog, s);
        foreach (string s in new[] { Button, Info, BarUp, BarDown, BarThumb, Mark, ValuesThumb }) Rests(p, s);
        Only(p, SlotOf, Rim);
        TrackOf(p);
        Unnamed(p, Values, "ground", 0);
        p.Get(Row);
        p.Get(OverLight);
        if (p.Tracks(MergeFilm.Dialog + "/m_mold").Parts.Exists(static c => c.Name == "fusionOptionSelect")) Rests(p, MergeFilm.ValueButton);
        p.Get(Clock, 1);
        foreach (string s in BagSlotLook.Symbols) p.Get(s, 0);
    }

    PictureText Field(NativePicture p, string name = null)
    {
        foreach (var t in p.Texts) if (name == null || t.Name == name) return t;
        pics.Fail("no text field " + name);
        return new PictureText(name ?? "", new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
    }

    // ---- layers, from the back to the front

    protected override void Make()
    {
        var back = NewLayer();
        film = new MergeFilm(this, pics, assets.Str, win);
        film.Make(null, Vector2.Zero);
        var words = NewLayer();
        DrawPicture(words, Bag(pics, "m_itemBag"), Vector2.Zero);
        second = NewLayer();
        DrawPicture(second, Bag(pics, "m_ingredientBag"), Vector2.Zero);
        foreach (var p in pics.Tracks(Dialog).Parts)
        {
            if (p.Name != null || p.Pictures is not { } still) continue;
            var at = p.Frames[0].Xf.Origin;
            if (still[0].Texts.Count > 0) DrawTextWithin(words, still[0].Texts[0], assets.Str(still[0].Texts[0].Initial), at, still[0].Texts[0].Rect.Size.X - 4, middle: true);
            else DrawPicture(p.Depth == GroundDepth ? back : words, still[0], at);
        }
        Say(words, "m_itemBagDesc", MergeWindowState.ItemsText);
        Say(second, "m_ingredientBagDesc", MergeWindowState.CrystalsText);
        Say(words, "m_priceTxt", MergeWindowState.MergeText);
        closed = NewLayer();
        for (int i = 0; i < AllSlots; i++)
        {
            slots[i] = NewLayer();
            Put(slots[i], SlotAt(i));
        }
        for (int i = 0; i < AllSlots; i++)
        {
            marks[i] = NewPart(Mark, i, DrawMark);
            markLights[i] = NewLayer(true);
        }
        MakeGlow();
        secondBar = NewLayer();
        for (int bar = 0; bar < MergeWindow.PreviewBar; bar++)
        {
            DrawLayer Its() => bar == MergeWindow.CrystalBar ? NewLayer(secondBar) : null;
            bars[bar * 3] = NewPart(BarUp, bar, DrawPart, Its());
            bars[bar * 3 + 1] = NewPart(BarDown, bar, DrawPart, Its());
            bars[bar * 3 + 2] = NewPart(BarThumb, bar, DrawThumb, Its());
        }
        for (int i = 0; i < infos.Length; i++) infos[i] = NewPart(Info, i, p => DrawPicture(p.Layer, pics.Get(Info, p.Frame), At(win.BoxOf(new(MergePart.Info, p.Index)))));
        button = NewPart(Button, 0, DrawButton);
        MakeValues();
        for (int i = 0; i < values.Length; i++) if (film.Choices[i] is { } l) values[i] = NewPart(MergeFilm.ValueButton, i, DrawValue, NewLayer(l));

        void Say(DrawLayer l, string field, string key)
        {
            var t = Field(Only(pics, Dialog, field));
            DrawTextWithin(l, t with { Rect = t.Rect with { Size = new Vector2(Math.Min(t.Rect.Size.X, 244), t.Rect.Size.Y) } }, assets.Str(key), Vector2.Zero, Math.Min(t.Rect.Size.X, 244) - 4);
        }
    }

    Vector2 SlotAt(int slot)
    {
        var part = slot < Shown ? MergePart.Item : MergePart.Crystal;
        return At(win.BoxOf(new(part, win.TopRow(part) * MergeWindowState.Columns + slot % Shown)));
    }

    /// <summary>What is in a shown slot now.</summary>
    MergeHit HitOf(int slot)
    {
        var part = slot < Shown ? MergePart.Item : MergePart.Crystal;
        return new(part, win.TopRow(part) * MergeWindowState.Columns + slot % Shown);
    }

    // ---- filling

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if ((d & MergeDirty.Moulds) != 0) film.DrawMoulds();
        if ((d & MergeDirty.Outcome) != 0) { film.DrawOutcome(); ShowValues(); }
        if ((d & MergeDirty.Notice) != 0) film.DrawNotice();
        if ((d & MergeDirty.Preview) != 0) DrawPreview();
        if ((d & (MergeDirty.Motion | MergeDirty.Moulds)) != 0) film.Step();
        if ((d & MergeDirty.Items) != 0) DrawList(0);
        if ((d & MergeDirty.Crystals) != 0) { DrawList(Shown); DrawClosed(); }
        if ((d & MergeDirty.ItemBar) != 0) DrawBar(MergeWindow.ItemBar);
        if ((d & MergeDirty.CrystalBar) != 0) DrawBar(MergeWindow.CrystalBar);
        if ((d & (MergeDirty.PreviewBar | MergeDirty.Preview)) != 0) DrawValuesBar();
        if ((d & MergeDirty.Button) != 0) ShowButton();
        if ((d & MergeDirty.Head) != 0) for (int i = 0; i < infos.Length; i++) Show(infos[i], StateOf(new(MergePart.Info, i)));
        if ((d & (MergeDirty.Items | MergeDirty.Crystals | MergeDirty.Light)) != 0) DrawGlow();
    }

    string StateOf(MergeHit hit) => !win.Enabled(hit) ? "disabled" : win.Hover != hit ? "up" : win.Down(hit) ? "down" : "over";

    // ---- the lists

    void DrawList(int first)
    {
        for (int i = first; i < first + Shown; i++)
        {
            DrawSlot(i);
            var hit = HitOf(i);
            string binding = win.BindingOf(hit);
            if (binding != markOf[i]) { Hide(marks[i]); markLights[i].Clear(); markOf[i] = binding; }
            if (binding != null && win.Marked(hit)) { if (marks[i].State != "selected") Show(marks[i], "selected"); }
            else if (marks[i].State == "selected") Show(marks[i], "released");
        }
    }

    protected override void DrawSlot(int slot)
    {
        if ((uint)slot >= AllSlots) return;
        string binding = win.BindingOf(HitOf(slot));
        if (binding == null || slot >= Shown && !win.CrystalsShown) look.Clear(); else win.Read(binding, look);
        DrawSlotLook(slots[slot], slot, look, false);
        if (!look.Empty && win.MergedAt(binding)) DrawPicture(slots[slot], Only(pics, SlotOf, Rim), Vector2.Zero);
    }
    protected override BagSlotLook ShownLook(int slot) => win.BindingOf(HitOf(slot)) is { } binding ? win.Read(binding, look) : null;

    protected override void AskNear()
    {
        NearRowsOf(MergePart.Item);
        if (win.CrystalsShown) NearRowsOf(MergePart.Crystal);
    }
    void NearRowsOf(MergePart part)
    {
        int first = win.TopRow(part) * MergeWindowState.Columns;
        for (int i = 0; i < MergeWindowState.Columns; i++) { NearSlot(new(part, first - MergeWindowState.Columns + i)); NearSlot(new(part, first + Shown + i)); }
    }
    void NearSlot(MergeHit hit) { if (win.BindingOf(hit) is { } binding) Near(win.Read(binding, look).Icon); }

    void DrawMark(Part p)
    {
        var pic = pics.Get(Mark, p.Frame);
        DrawPicture(p.Layer, pic, SlotAt(p.Index));
        markLights[p.Index].Clear();
        DrawPicture(markLights[p.Index], pic, SlotAt(p.Index), true);
    }

    /// <summary>While no item is picked, a text stands in the place of the second list, its heading and its bar.</summary>
    void DrawClosed()
    {
        RenderingServer.CanvasItemSetVisible(second.Id, win.CrystalsShown);
        RenderingServer.CanvasItemSetVisible(secondBar.Id, win.CrystalsShown);
        closed.Clear();
        if (!win.CrystalsShown) DrawRich(closed, Field(Only(pics, Dialog, "m_closeMsg")), assets.Str(MergeWindowState.EmptyText), Vector2.Zero, middle: true, shrinks: true);
    }

    void DrawGlow()
    {
        int slot = -1;
        if (win.Hover.Part is MergePart.Item or MergePart.Crystal)
            for (int i = 0; i < AllSlots && slot < 0; i++) if (HitOf(i) == win.Hover) slot = i;
        GlowOn(slot, slot < 0 ? Vector2.Zero : SlotAt(slot));
    }

    // ---- the scroll bars

    void DrawPart(Part p) => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero);

    /// <summary>The thumb is as long as the shown rows' share of the track.</summary>
    void DrawThumb(Part p)
    {
        ref double natural = ref p.Index == MergeWindow.PreviewBar ? ref valuesThumb : ref listThumb;
        if (natural == 0) natural = pics.Get(p.Symbol, 0).Bounds.Size.Y;
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Scaled(1, win.Scroll(p.Index).ThumbHeight / natural)), Vector2.Zero);
    }

    void DrawBar(int bar)
    {
        var (up, down) = (bars[bar * 3], bars[bar * 3 + 1]);
        var scroll = win.Scroll(bar);
        Put(up.Layer, At(scroll.X, scroll.Y));
        Put(down.Layer, At(scroll.X, scroll.Y + scroll.Arrow + scroll.Track));
        if (StateOf(new(MergePart.BarUp, bar)) is var u && up.State != u) Show(up, u);
        if (StateOf(new(MergePart.BarDown, bar)) is var w && down.State != w) Show(down, w);
        PlaceThumb(bar, At(scroll.X, scroll.ThumbY));
    }

    void PlaceThumb(int bar, Vector2 at)
    {
        var (thumb, scroll) = (bars[bar * 3 + 2], win.Scroll(bar));
        Put(thumb.Layer, at);
        if (scroll.Last == 0) Hide(thumb);
        else if (thumbs[bar] != scroll.ThumbHeight && thumb.State != null) { thumb.Layer.Clear(); DrawThumb(thumb); }
        thumbs[bar] = scroll.ThumbHeight;
        if (scroll.Last > 0 && (scroll.Dragging ? "down" : StateOf(new(MergePart.BarThumb, bar))) is var t && thumb.State != t) Show(thumb, t);
    }

    // ---- the values that can come of it

    /// <summary>What is seen of the values, and where the movie begins with them.</summary>
    static readonly Rect2 ValuesHole = new(0, 3, 450, 126);
    static readonly Vector2 ValuesTextAt = new(34, 9);
    DrawLayer hole;
    Vector2 valuesAt;

    void MakeValues()
    {
        var ground = NewLayer(film.Values);
        DrawPicture(ground, Unnamed(pics, Values, "ground", 0), Vector2.Zero);
        hole = NewLayer(film.Values);
        RenderingServer.CanvasItemSetClip(hole.Id, true);
        rows = NewLayer(hole);
        track = NewLayer(film.Values);
        // the bar's places are the window's; the clip it is in stands at its rest
        var scroll = win.Scroll(MergeWindow.PreviewBar);
        valuesAt = At(scroll.X, scroll.Y) - (pics.PlaceOf(Values, ValuesBar) ?? Vector2.Zero);
        bars[3 * MergeWindow.PreviewBar + 2] = NewPart(ValuesThumb, MergeWindow.PreviewBar, DrawThumb, NewLayer(film.Values));
    }

    /// <summary>A heading and a line for each value. It scrolls by whole lines.</summary>
    void DrawPreview()
    {
        rows.Clear();
        if (win.ShownOptions.Length == 0) { win.PreviewLaid(0, 1); return; }
        var pic = pics.Get(Row);
        var (heading, option) = (Field(pic, "grade"), Field(pic, "option"));
        var block = BlockOf(option, win.ShownOptions);
        var title = BlockOf(heading, win.ShownTitle);
        float under = Math.Max(option.Rect.Position.Y, heading.Rect.Position.Y + title.Height), room = ValuesHole.End.Y - ValuesTextAt.Y;
        // as many lines as have room under each other; none is shown in part
        int fit = 1;
        while (fit <= block.Count && LineTop(fit) + block.Lines[fit - 1].Height <= room) fit++;
        win.PreviewLaid(1 + block.Count, fit);
        int first = win.Scroll(MergeWindow.PreviewBar).First, last = Math.Min(block.Count, first + fit - 1);
        float up = first > 0 ? LineTop(first) - heading.Rect.Position.Y : 0;
        float end = last > 0 ? ValuesTextAt.Y - up + LineTop(last) + block.Lines[last - 1].Height + 3 : ValuesHole.End.Y;
        RenderingServer.CanvasItemSetCustomRect(hole.Id, true, new Rect2(0, ValuesTextAt.Y - 2, ValuesHole.Size.X, Math.Min(end, ValuesHole.End.Y) - ValuesTextAt.Y + 2));
        var at = ValuesTextAt - new Vector2(0, up);
        if (first == 0) DrawBlock(rows, heading, title, at);
        DrawBlock(rows, option, block, at + new Vector2(0, under - option.Rect.Position.Y));

        float LineTop(int line) => under + block.Lines[line - 1].Top;
    }

    void DrawValuesBar()
    {
        track.Clear();
        var scroll = win.Scroll(MergeWindow.PreviewBar);
        if (scroll.Last > 0) DrawPicture(track, TrackOf(pics), Vector2.Zero);
        PlaceThumb(MergeWindow.PreviewBar, At(scroll.X + 2, scroll.ThumbY) - valuesAt);
    }

    // ---- the button and the two values to choose from

    void ShowButton()
    {
        string label = win.ButtonLabel;
        bool renamed = buttonLabel != label;
        buttonLabel = label;
        if (StateOf(new(MergePart.Submit)) is var state && button.State != state) Show(button, state);
        else if (renamed) { button.Layer.Clear(); DrawButton(button); }
    }

    void DrawButton(Part p)
    {
        var at = At(win.BoxOf(new(MergePart.Submit)));
        var pic = pics.Get(Button, p.Frame);
        DrawPicture(p.Layer, pic, at);
        if (string.IsNullOrEmpty(buttonLabel)) return;
        DrawRich(p.Layer, Field(pic), buttonLabel[0] == '$' ? assets.Str(buttonLabel) : buttonLabel, at, middle: true, shrinks: true);
    }

    void ShowValues()
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] is not { } p) continue;
            if (win.Outcome is not { Choice: true }) { Hide(p); continue; }
            Show(p, (win.KeepNew == (i == 1) ? "selected_" : "") + StateOf(new(MergePart.Value, i)));
        }
    }

    void DrawValue(Part p)
    {
        if (win.Outcome is not { Choice: true } o) return;
        var pic = pics.Get(MergeFilm.ValueButton, p.Frame);
        DrawPicture(p.Layer, pic, Vector2.Zero);
        DrawRich(p.Layer, Field(pic), p.Index == 1 ? o.New : o.Old, Vector2.Zero, shrinks: true);
    }
}
