using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="BreakWindow"/>: the dismantle or the donation movie's grounds, lists and buttons around its film
/// (<see cref="BreakFilm"/>).</summary>
sealed partial class BreakCanvas : NativeWindowCanvas
{
    static readonly StringName NodeName = "BreakCanvas";

    public const string DismantleMovie = "uiitembreakdialog", DonationMovie = "uiitembreakdonationdialog";
    const string Button = "export_btn_type_b_176", Exit = "export_btn_exit", Info = "export_btn_info", ManyButton = "export_btn_type_d",
        DropDown = "export_dropdown_ani", ListGround = "export_scrollinglist_black", ListRow = "export_renderer_dropdown", TextField = "textField",
        Bar = "export_scroll_dark", BarUp = Bar + "/upArrow", BarDown = Bar + "/downArrow", BarThumb = Bar + "/thumb";

    /// <summary>The most choices one of the two lists has.</summary>
    const int MostChoices = 6;
    const int Rows = BreakWindow.ShownRowsOfText;
    /// <summary>The numbers of the slots: the film's (the listed items and the result's), then the expected rows'.</summary>
    const int FirstPreview = BreakFilm.Slots, AllSlots = FirstPreview + Rows;
    const float ButtonRoom = 176 - 28, ManyRoom = 120 - 8;

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static Vector2 At(BreakWindow.Rect box) => At(box.X, box.Y);
    static Transform2D Scaled(double x, double y) => new(new Vector2((float)x, 0), new Vector2(0, (float)y), Vector2.Zero);

    readonly BreakWindow win;
    readonly string dialog;
    readonly BagSlotLook look = new();
    readonly DrawLayer[] slots = new DrawLayer[Rows], texts = new DrawLayer[Rows], grounds = new DrawLayer[Rows];
    readonly Part[] bars = new Part[3 * BreakWindow.Bars], choices = new Part[MostChoices];
    readonly double[] thumbs = new double[BreakWindow.Bars];
    BreakFilm film;
    DrawLayer words, list;
    Part button, many, close, info, type, rank;
    string buttonKey;
    double thumbNatural;

    public BreakCanvas(BreakWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(MovieOf(host.Window.Kind), host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        dialog = BreakFilm.DialogOf(win.Kind);
        Name = NodeName;
    }

    bool Dismantles => win.Kind == BreakKind.Dismantle;
    public static string MovieOf(BreakKind kind) => kind == BreakKind.Donation ? DonationMovie : DismantleMovie;

    // ---- pictures

    /// <summary>A still picture of the window's own symbol at one depth.</summary>
    static NativePicture Still(NativePictures p, BreakKind kind, int depth) =>
        p.Part(BreakFilm.DialogOf(kind), "still" + depth, static (n, c) => n == null && c != Efc, 0, Transform2D.Identity, from: depth, to: depth);
    /// <summary>The depths of the pictures without a name: the window's ground, the title's, and what lies over it.</summary>
    static (int Ground, int Title, int Emblem, int Heading) DepthsOf(BreakKind kind) => kind == BreakKind.Donation ? (2, 39, 37, 0) : (1, 43, 46, 50);
    const int FlameDepth = 27;
    static string FlameOf => BreakFilm.DialogOf(BreakKind.Donation) + "/@27,0";

    static Transform2D ChoiceSize(double width) => Scaled(width / 90, 1);
    static Transform2D RowSize(double width) => Scaled((width - 2) / 171, 1);
    static Transform2D ListSize(double width, int count) => Scaled(width / 20, (count * BreakWindow.ChoiceRow + 2) / 20);
    static readonly Transform2D ManySize = Scaled(120 / 52.0, 1);
    static readonly double[] ChoiceWidths = { 128, 160 };

    /// <summary>Names every picture the window draws, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures p, BreakKind kind)
    {
        var at = DepthsOf(kind);
        foreach (int depth in new[] { at.Ground, at.Title, at.Emblem }) Still(p, kind, depth);
        Only(p, BreakFilm.DialogOf(kind), "m_desc");
        foreach (string s in new[] { Button, Exit, Info }) Rests(p, s);
        p.Get(Clock, 1);
        BreakFilm.Ask(p, kind);
        if (kind == BreakKind.Donation) { p.Sweep(FlameOf); p.Tracks(BreakFilm.DialogOf(kind)); return; }
        AskTitleLight(p);
        Still(p, kind, at.Heading);
        foreach (string s in new[] { BarUp, BarDown, BarThumb, DropDown, ManyButton, ListRow }) Rests(p, s);
        Rests(p, ManyButton, f => p.Get(ManyButton, f, ManySize));
        foreach (double width in ChoiceWidths)
        {
            Rests(p, DropDown, f => p.Get(DropDown, f, ChoiceSize(width)));
            Rests(p, ListRow, f => p.Get(ListRow, f, RowSize(width)));
            for (int n = 1; n <= MostChoices; n++) p.Get(ListGround, 0, ListSize(width, n));
        }
    }
    public static void AskDismantle(NativePictures p) => Ask(p, BreakKind.Dismantle);
    public static void AskDonation(NativePictures p) => Ask(p, BreakKind.Donation);

    PictureText Named(NativePicture p, string name)
    {
        foreach (var t in p.Texts) if (t.Name == name) return t;
        pics.Fail("no text field " + name);
        return new PictureText(name, new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
    }

    // ---- layers, from the back to the front

    protected override void Make()
    {
        var at = DepthsOf(win.Kind);
        var back = NewLayer();
        DrawPicture(back, Still(pics, win.Kind, at.Ground), Vector2.Zero);
        film = new BreakFilm(this, pics, assets.Str, win) { Bars = MakeItemBars };
        film.Make(null, Vector2.Zero);
        if (Dismantles)
        {
            for (int i = 0; i < Rows; i++)
            {
                (grounds[i], slots[i], texts[i]) = (NewLayer(), NewLayer(), NewLayer());
                Put(slots[i], SlotAt(FirstPreview + i));
            }
            MakeBar(BreakWindow.PreviewBar);
            DrawTitleLight(NewLayer(), NewLayer(true));
        }
        else
        {
            var flame = NewLayer(true);
            var clip = pics.Tracks(dialog).Parts.Find(static p => p.Depth == FlameDepth);
            if (clip != null) RenderingServer.CanvasItemSetTransform(flame.Id, clip.Frames[0].Xf);
            pics.Sweep(FlameOf).Draw(flame);
        }
        MakeGlow();
        words = NewLayer();
        var over = NewLayer();
        DrawPicture(over, Still(pics, win.Kind, at.Emblem), Vector2.Zero);
        close = NewPart(Exit, 0, p => DrawPicture(p.Layer, pics.Get(Exit, p.Frame), At(win.BoxOf(BreakPart.Close))));
        button = NewPart(Button, 0, DrawButton);
        info = NewPart(Info, 0, p => DrawPicture(p.Layer, pics.Get(Info, p.Frame), At(win.BoxOf(BreakPart.Info))));
        if (!Dismantles) return;
        type = NewPart(DropDown, (int)BreakPart.Type, DrawChoice);
        rank = NewPart(DropDown, (int)BreakPart.Rank, DrawChoice);
        many = NewPart(ManyButton, 0, DrawMany);
        list = NewLayer();
        for (int i = 0; i < choices.Length; i++) choices[i] = NewPart(ListRow, i, DrawListRow);
    }

    void MakeItemBars(DrawLayer under)
    {
        if (!Dismantles) return;
        MakeBar(BreakWindow.ItemBar, under);
        MakeBar(BreakWindow.ResultBar, under);
    }

    void MakeBar(int bar, DrawLayer under = null)
    {
        bars[bar * 3] = NewPart(BarUp, bar, DrawPart, NewLayer(false, under));
        bars[bar * 3 + 1] = NewPart(BarDown, bar, DrawPart, NewLayer(false, under));
        bars[bar * 3 + 2] = NewPart(BarThumb, bar, DrawThumb, NewLayer(false, under));
    }

    Vector2 SlotAt(int slot) => slot < FirstPreview ? film.SlotAt(slot) : At(win.BoxOf(BreakPart.Preview)) + At(0, (slot - FirstPreview) * BreakWindow.RowStep);

    /// <summary>What is in a shown slot now.</summary>
    BreakHit HitOf(int slot) => slot < FirstPreview ? BreakFilm.HitOf(win, slot) : new(BreakPart.Preview, win.Scroll(BreakWindow.PreviewBar).First + slot - FirstPreview);

    // ---- filling

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if ((d & BreakDirty.Texts) != 0) DrawWords();
        if ((d & BreakDirty.Items) != 0) DrawItems();
        if ((d & BreakDirty.Preview) != 0) DrawPreview();
        if ((d & (BreakDirty.Motion | BreakDirty.Sparks)) != 0) film.Step();
        if (Dismantles)
        {
            if ((d & BreakDirty.ItemBar) != 0) { DrawBar(BreakWindow.ItemBar); DrawBar(BreakWindow.ResultBar); }
            if ((d & BreakDirty.PreviewBar) != 0) DrawBar(BreakWindow.PreviewBar);
            if ((d & BreakDirty.Choices) != 0) DrawChoices();
        }
        if ((d & BreakDirty.Buttons) != 0) ShowButtons();
        if ((d & BreakDirty.Head) != 0)
        {
            Show(close, StateOf(new(BreakPart.Close)));
            Show(info, StateOf(new(BreakPart.Info)));
        }
        if ((d & (BreakDirty.Items | BreakDirty.Preview | BreakDirty.Light)) != 0) DrawGlow();
    }

    string StateOf(BreakHit hit) => !win.Enabled(hit) ? "disabled" : win.Hover != hit ? "up" : win.Down(hit) ? "down" : "over";

    /// <summary>The title, the lines that say what to do, and the heading over what is expected.</summary>
    void DrawWords()
    {
        words.Clear();
        var at = DepthsOf(win.Kind);
        foreach (var t in Still(pics, win.Kind, at.Title).Texts) DrawText(words, t, assets.Str(t.Initial), Vector2.Zero);
        DrawRich(words, BesideInfo(Named(Only(pics, dialog, "m_desc"), "m_desc")), win.Description, Vector2.Zero, middle: Dismantles, shrinks: true);
        if (Dismantles) foreach (var t in Still(pics, win.Kind, at.Heading).Texts) DrawText(words, t, assets.Str(t.Initial), Vector2.Zero);
    }

    /// <summary>The field of the lines that say what to do; as much narrower on both sides as larger letters need to stay clear of the info mark.</summary>
    PictureText BesideInfo(PictureText t)
    {
        float left = t.Rect.Position.X, wide = t.Rect.Size.X;
        float cut = left + wide - (float)win.BoxOf(BreakPart.Info).X;
        float drawn = Math.Min(wide, LayOut(t, win.Description, wide / t.Scale.X).Width * t.Scale.X);
        if (cut <= 0 || drawn <= wide - 2 * cut) return t;
        return t with { Rect = new Rect2(left + cut, t.Rect.Position.Y, wide - 2 * cut, t.Rect.Size.Y), Start = t.Start + new Vector2(cut / t.Scale.X, 0) };
    }

    // ---- the lists

    void DrawItems()
    {
        film.DrawResult();
        for (int i = 0; i < FirstPreview; i++) DrawSlot(i);
    }

    void DrawPreview()
    {
        if (!Dismantles) return;
        for (int i = 0; i < Rows; i++)
        {
            DrawSlot(FirstPreview + i);
            BreakFilm.DrawRow(this, pics, grounds[i], texts[i], win.Preview, HitOf(FirstPreview + i).Index, SlotAt(FirstPreview + i));
        }
    }

    protected override void DrawSlot(int slot)
    {
        var layer = (uint)slot < FirstPreview ? film.Slot(slot) : (uint)slot < AllSlots ? slots[slot - FirstPreview] : null;
        if (layer == null) return;
        if (win.BindingOf(HitOf(slot)) is { } binding) win.Read(binding, look); else look.Clear();
        DrawSlotLook(layer, slot, look, false);
    }
    protected override BagSlotLook ShownLook(int slot) => win.BindingOf(HitOf(slot)) is { } binding ? win.Read(binding, look) : null;

    protected override void AskNear()
    {
        if (win.BagShown) NearRow(BreakPart.Item, BreakWindow.ItemBar, BreakWindowState.Columns, BreakWindowState.ShownRows);
        else NearRow(BreakPart.Result, BreakWindow.ResultBar, 1, Rows);
        NearRow(BreakPart.Preview, BreakWindow.PreviewBar, 1, Rows);
    }
    void NearRow(BreakPart part, int bar, int columns, int rows)
    {
        int first = win.Scroll(bar).First;
        for (int i = 0; i < columns; i++) { NearSlot(new(part, (first - 1) * columns + i)); NearSlot(new(part, (first + rows) * columns + i)); }
    }
    void NearSlot(BreakHit hit) { if (win.BindingOf(hit) is { } binding) Near(win.Read(binding, look).Icon); }

    void DrawGlow()
    {
        int slot = -1;
        if (win.Hover.Part is BreakPart.Item or BreakPart.Result or BreakPart.Preview)
            for (int i = 0; i < AllSlots && slot < 0; i++) if (HitOf(i) == win.Hover) slot = i;
        GlowOn(slot, slot < 0 ? Vector2.Zero : SlotAt(slot));
    }

    // ---- the scroll bars

    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));
    void DrawPart(Part p) => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero);

    /// <summary>The thumb is as long as the shown rows' share of the track.</summary>
    void DrawThumb(Part p)
    {
        if (thumbNatural == 0) thumbNatural = pics.Get(p.Symbol, 0).Bounds.Size.Y;
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Scaled(1, win.Scroll(p.Index).ThumbHeight / thumbNatural)), Vector2.Zero);
    }

    void DrawBar(int bar)
    {
        var (up, down, thumb) = (bars[bar * 3], bars[bar * 3 + 1], bars[bar * 3 + 2]);
        if (!win.BarShown(bar)) { Hide(up); Hide(down); Hide(thumb); return; }
        var scroll = win.Scroll(bar);
        Put(up.Layer, At(scroll.X, scroll.Y));
        Put(down.Layer, At(scroll.X, scroll.Y + scroll.Arrow + scroll.Track));
        Put(thumb.Layer, At(scroll.X, scroll.ThumbY));
        if (StateOf(new(BreakPart.BarUp, bar)) is var u && up.State != u) Show(up, u);
        if (StateOf(new(BreakPart.BarDown, bar)) is var w && down.State != w) Show(down, w);
        if (scroll.Last == 0) Hide(thumb);
        else if (thumbs[bar] != scroll.ThumbHeight && thumb.State != null) { thumb.Layer.Clear(); DrawThumb(thumb); }
        thumbs[bar] = scroll.ThumbHeight;
        if (scroll.Last > 0 && (scroll.Dragging ? "down" : StateOf(new(BreakPart.BarThumb, bar))) is var t && thumb.State != t) Show(thumb, t);
    }

    // ---- the buttons and the choices

    void ShowButtons()
    {
        string key = win.ButtonLabel;
        bool renamed = buttonKey != key;
        buttonKey = key;
        if (!win.ButtonShown) Hide(button);
        else if (StateOf(new(BreakPart.Submit)) is var state && button.State != state) Show(button, state);
        else if (renamed) { button.Layer.Clear(); DrawButton(button); }
        if (many != null && StateOf(new(BreakPart.Many)) is var s && many.State != s) Show(many, s);
    }

    void DrawButton(Part p)
    {
        var at = At(win.BoxOf(BreakPart.Submit));
        var pic = pics.Get(p.Symbol, p.Frame);
        DrawPicture(p.Layer, pic, at);
        if (pic.Texts.Count > 0 && buttonKey != null) DrawTextWithin(p.Layer, pic.Texts[0], assets.Str(buttonKey), at, ButtonRoom);
    }

    void DrawMany(Part p)
    {
        var at = At(win.BoxOf(BreakPart.Many));
        DrawPicture(p.Layer, pics.Get(ManyButton, p.Frame, ManySize), at);
        var t = Named(pics.Get(ManyButton, p.Frame), TextField);
        DrawTextWithin(p.Layer, t with { Rect = new Rect2(At(4, t.Rect.Position.Y), At(ManyRoom, t.Rect.Size.Y)) }, assets.Str("$s_itembreak_bundle_register"), at, ManyRoom);
    }

    /// <summary>A choice's box; its label ends before the arrow.</summary>
    void DrawChoice(Part p)
    {
        var part = (BreakPart)p.Index;
        var box = win.BoxOf(part);
        DrawPicture(p.Layer, pics.Get(DropDown, p.Frame, ChoiceSize(box.Width)), At(box));
        var (all, chosen) = part == BreakPart.Type ? (win.Types, win.Type) : (win.Ranks, win.Rank);
        if ((uint)chosen >= (uint)all.Count) return;
        var t = Named(pics.Get(DropDown, p.Frame), TextField);
        float room = (float)box.Width - 28 - t.Rect.Position.X;
        DrawTextWithin(p.Layer, t with { Rect = new Rect2(t.Rect.Position, new Vector2(room, t.Rect.Size.Y)) }, all[chosen].Label, At(box), room - 4);
    }

    void DrawChoices()
    {
        foreach (var p in new[] { type, rank })
        {
            p.Layer.Clear();
            string state = (win.Open == (BreakPart)p.Index ? "selected_" : "") + StateOf(new((BreakPart)p.Index));
            Show(p, state);
        }
        list.Clear();
        int n = Math.Min(choices.Length, win.OpenChoices.Count);
        if (n > 0) DrawPicture(list, pics.Get(ListGround, 0, ListSize(win.ListBox.Width, n)), At(win.ListBox));
        for (int i = 0; i < choices.Length; i++)
        {
            if (i >= n) { Hide(choices[i]); continue; }
            Show(choices[i], (i == win.OpenChosen ? "selected_" : "") + StateOf(new(BreakPart.Choice, i)));
        }
    }

    void DrawListRow(Part p)
    {
        if (p.Index >= win.OpenChoices.Count) return;
        var box = win.ListBox;
        var at = At(box) + At(1, 1 + p.Index * BreakWindow.ChoiceRow);
        DrawPicture(p.Layer, pics.Get(ListRow, p.Frame, RowSize(box.Width)), at);
        var t = Named(pics.Get(ListRow, p.Frame), TextField);
        float room = (float)box.Width - 3 - t.Rect.Position.X;
        DrawTextWithin(p.Layer, t with { Rect = new Rect2(t.Rect.Position, new Vector2(room, t.Rect.Size.Y)) }, win.OpenChoices[p.Index].Label, at, room - 4);
    }
}
