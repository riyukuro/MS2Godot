using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The middle of the dismantle and the donation window: the listed items or, in their place, what came of them, and the film over both: the
/// gears and the lid that shuts, or the donation's rays and its thanks. The clip is the movie's own, stepped by <see cref="BreakWindowState"/>.
/// A clip inside it has frames of its own and goes on while the film goes round.
/// </summary>
sealed class BreakFilm(NativeWindowCanvas canvas, NativePictures pics, Func<string, string> words, BreakWindowState win) : IUpgradeFilm
{
    public const int Items = BreakWindowState.Columns * BreakWindowState.ShownRows, Rows = BreakWindow.ShownRowsOfText, FirstResult = Items, Slots = FirstResult + Rows;
    const string RowText = "itembreak_label_item", ResultRow = "itembreak_renderer_resultitem", TextField = "textField";
    /// <summary>Where the lights lie over a result's row.</summary>
    static readonly Vector2 SparksAt = new(151, 0);

    /// <summary>A picture of the film, or one of a clip inside it (<paramref name="Inner"/>).</summary>
    readonly record struct Piece(NativeSweep.Part Outer, NativeSweep.Part Inner, int InnerFrames, DrawLayer Layer);

    /// <summary>Makes what lies over the lists and under the film: the desktop window's scroll bars.</summary>
    public Action<DrawLayer> Bars = static _ => { };

    readonly List<Piece> pieces = new();
    readonly List<DrawLayer> layers = new();
    readonly List<LayerTrack> tracks = new();
    readonly DrawLayer[] slots = new DrawLayer[Slots], texts = new DrawLayer[Rows], grounds = new DrawLayer[Rows];
    readonly SweepSteps[] sparks = new SweepSteps[Rows];
    DrawLayer root, ground, cut;
    Vector2[] cutBy;
    bool topAdds;
    int shown = -1, shownInner = -1;

    bool Dismantles => win.Kind == BreakKind.Dismantle;
    static Vector2 At(double x, double y) => new((float)x, (float)y);

    // ---- pictures

    public static string DialogOf(BreakKind kind) => kind == BreakKind.Donation ? "ItemBreakDonationDialog" : "itembreak_dialog_body";
    static string FilmOf(NativePictures pics, BreakKind kind) => pics.ClassOf(DialogOf(kind), "m_breakMovie");
    static string Runner(string film, NativeSweep.Part p) => $"{film}/@{p.Depth},{p.First}";
    static string SparksOf(NativePictures p) => p.ClassOf(ResultRow, "m_eff");

    static NativePicture BagGround(NativePictures p, BreakKind kind) => p.Part(DialogOf(kind), "bag", static (n, _) => n == null, 0, Transform2D.Identity, "m_itemBag");
    static NativePicture ResultGround(NativePictures p) => NativeWindowCanvas.Only(p, DialogOf(BreakKind.Dismantle), "m_resultBg");
    /// <summary>The frame around the lists, with the window's page.</summary>
    static NativePicture Page(NativePictures p, BreakKind kind)
    {
        int depth = kind == BreakKind.Donation ? 3 : 38;
        return p.Part(DialogOf(kind), "still" + depth, static (n, _) => n == null, 0, Transform2D.Identity, from: depth, to: depth);
    }
    /// <summary>The ground of a row's slot.</summary>
    public static NativePicture EmptyOf(NativePictures p) => NativeWindowCanvas.Only(p, "export_slot", "m_defaultSlotBg");

    /// <summary>Names every picture of the middle, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures pics, BreakKind kind)
    {
        BagGround(pics, kind);
        Page(pics, kind);
        foreach (string s in BagSlotLook.Symbols) pics.Get(s, 0);
        if (kind == BreakKind.Dismantle)
        {
            ResultGround(pics);
            EmptyOf(pics);
            pics.Get(RowText);
            pics.Sweep(SparksOf(pics));
        }
        string film = FilmOf(pics, kind);
        if (film == null) { pics.Fail("no film"); return; }
        foreach (var part in pics.Sweep(film, stencils: true).Parts)
        {
            string symbol = Runner(film, part);
            pics.Get(symbol);
            if (pics.Timeline(symbol).Frames > 1) pics.Sweep(symbol);
        }
    }

    // ---- layers

    public void Make(DrawLayer inside, Vector2 at)
    {
        root = canvas.NewLayer(false, inside);
        Put(root, at);
        if (!Dismantles) NativeWindowCanvas.DrawPicture(canvas.NewLayer(root), Page(pics, win.Kind), Vector2.Zero);
        ground = canvas.NewLayer(root);
        for (int i = 0; i < Items; i++) slots[i] = canvas.NewLayer(root);
        if (Dismantles)
            for (int i = 0; i < Rows; i++)
            {
                (grounds[i], slots[FirstResult + i], texts[i]) = (canvas.NewLayer(root), canvas.NewLayer(root), canvas.NewLayer(root));
                var lights = canvas.NewLayer(root);
                Put(lights, SlotAt(FirstResult + i) + SparksAt);
                sparks[i] = new SweepSteps(canvas, lights, pics.Sweep(SparksOf(pics)), false);
            }
        for (int i = 0; i < Slots; i++) if (slots[i] != null) Put(slots[i], SlotAt(i));
        Bars(root);
        MakeFilm(canvas.NewLayer(root), Dismantles ? At(49.5, 226) : At(49, 243));
        if (Dismantles) NativeWindowCanvas.DrawPicture(canvas.NewLayer(root), Page(pics, win.Kind), Vector2.Zero);
    }

    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));

    void MakeFilm(DrawLayer clip, Vector2 at)
    {
        Put(clip, at);
        string film = FilmOf(pics, win.Kind);
        foreach (var part in pics.Sweep(film, stencils: true).Parts)
        {
            string symbol = Runner(film, part);
            if (pics.Get(symbol) is { Texts: { Count: > 0 } said })
            {
                var l = canvas.NewLayer(Under(part.Stencil));
                tracks.Add(new LayerTrack(l, part));
                canvas.DrawRich(l, said[0], words(said[0].Initial), Vector2.Zero, shrinks: true);
                layers.Add(null);
            }
            else if (pics.Timeline(symbol).Frames > 1)
            {
                var inside = pics.Sweep(symbol);
                foreach (var inner in inside.Parts) pieces.Add(new(part, inner, inside.Frames, LayerFor(part.Add || inner.Add, part.Stencil)));
            }
            else pieces.Add(new(part, null, 0, LayerFor(part.Add, part.Stencil)));
        }

        // one layer for the pictures that lie on each other and mix the same way
        DrawLayer LayerFor(bool add, Vector2[] stencil)
        {
            if (layers.Count > 0 && layers[^1] is { } top && add == topAdds && stencil == cutBy) return top;
            var under = Under(stencil);
            topAdds = add;
            layers.Add(canvas.NewLayer(under, add));
            return layers[^1];
        }

        // the donation's rays and its thanks are cut by one mask of many pieces
        DrawLayer Under(Vector2[] stencil)
        {
            if (stencil == null) (cut, cutBy) = (null, null);
            else if (stencil != cutBy) NativeSweep.FillStencil(cut = canvas.NewLayer(clip), cutBy = stencil);
            return cut ?? clip;
        }
    }

    // ---- the lists

    public DrawLayer Slot(int index) => (uint)index < Slots ? slots[index] : null;

    /// <summary>What is in a shown slot now; none for the slots of the list that is not out.</summary>
    public static BreakHit HitOf(BreakWindowState win, int slot) =>
        slot < Items ? win.BagShown ? new(BreakPart.Item, win.TopRow * BreakWindowState.Columns + slot) : default
        : win.BagShown ? default : new(BreakPart.Result, win.ResultTop + slot - FirstResult);

    public static string BindingOf(BreakWindowState win, int slot)
    {
        var (part, i) = HitOf(win, slot);
        return part == BreakPart.Item && i < win.Slots.Count ? win.Slots[i] : part == BreakPart.Result && i < win.Result.Count ? win.Result[i].Binding : null;
    }

    /// <summary>Where a slot stands: the lists scroll by whole rows, so none ever moves.</summary>
    public Vector2 SlotAt(int slot)
    {
        var box = BreakWindow.BoxOf(win.Kind, slot < Items ? BreakPart.Item : BreakPart.Result);
        return At(box.X, box.Y) + (slot < Items
            ? At(slot % BreakWindowState.Columns * BreakWindow.SlotStep, slot / BreakWindowState.Columns * BreakWindow.SlotStep)
            : At(0, (slot - FirstResult) * BreakWindow.RowStep));
    }

    /// <summary>The ground of the list that is out, and the result's rows. Their slots are the canvas's to draw.</summary>
    public void DrawResult()
    {
        ground.Clear();
        NativeWindowCanvas.DrawPicture(ground, win.BagShown ? BagGround(pics, win.Kind) : ResultGround(pics), Vector2.Zero);
        if (Dismantles) for (int i = 0; i < Rows; i++) DrawRow(canvas, pics, grounds[i], texts[i], win.BagShown ? null : win.Result, win.ResultTop + i, SlotAt(FirstResult + i));
    }

    /// <summary>A row of the result or of what is expected, without its item.</summary>
    public static void DrawRow(NativeWindowCanvas canvas, NativePictures pics, DrawLayer ground, DrawLayer text, IReadOnlyList<BreakRow> rows, int row, Vector2 at)
    {
        ground.Clear();
        text.Clear();
        if (rows == null || row >= rows.Count) return;
        NativeWindowCanvas.DrawPicture(ground, EmptyOf(pics), at);
        if (pics.Get(RowText).Texts is { Count: > 0 } field) canvas.DrawRich(text, field[0], rows[row].Text ?? "", at + At(BreakWindow.TextX, 0), middle: true, shrinks: true);
        else pics.Fail("no text field " + TextField);
    }

    // ---- frames

    public void Step()
    {
        // the lights are the first rows', which may have been scrolled away
        if (Dismantles) for (int i = 0; i < Rows; i++) sparks[i].Show(win.ResultTop == 0 ? win.SparksOf(i) : -1);
        int at = win.Frame - 1;
        int run = win.Elapsed;
        if (at == shown && run == shownInner) return;
        (shown, shownInner) = (at, run);
        foreach (var l in layers) l?.Clear();
        foreach (var t in tracks) t.Show(at);
        foreach (var p in pieces)
        {
            if (at >= p.Outer.Frames.Length || p.Outer.Frames[at].Mul.A <= 0) continue;
            if (p.Inner == null) { NativeSweep.DrawPart(p.Layer, p.Outer, at, p.Outer.At(at)); continue; }
            // the one that comes in with the film counts from its start; it stops at its end
            int own = Math.Min(p.InnerFrames - 1, p.Outer.First < win.Film.Send ? run : at - p.Outer.First);
            if (own < 0 || own >= p.Inner.Frames.Length) continue;
            var (xf, mul) = p.Outer.Frames[at];
            var (innerXf, innerMul) = p.Inner.Frames[own];
            NativeSweep.DrawPart(p.Layer, new NativeSweep.Part { Mask = p.Outer.Mask, Frames = new[] { (xf * innerXf, mul * innerMul) } }, 0, p.Inner.At(own));
        }
    }
}
