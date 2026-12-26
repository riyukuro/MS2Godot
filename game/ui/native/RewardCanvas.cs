using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// What the desktop windows of all reward boxes draw the same way: slots with items and the light of the one under the mouse, buttons and
/// a list's scroll bar in their states. A window says which picture a part has and what stands in its slots.
/// </summary>
abstract partial class RewardCanvas(string movie, RewardWindowHost host, RewardWindow window, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
    : NativeWindowCanvas(movie, host, window, assets, art, image, missing)
{
    protected const string Bar = "export_scroll_dark", BarUp = Bar + "/upArrow", BarDown = Bar + "/downArrow", BarThumb = Bar + "/thumb";

    protected static Vector2 At(double x, double y) => new((float)x, (float)y);
    protected static Vector2 At(ScrollRect box) => At(box.X, box.Y);

    readonly RewardWindow win = window;
    protected readonly BagSlotLook look = new();
    readonly List<(DrawLayer Layer, RewardHit Hit, double Size)> slots = new();
    readonly List<(Part Part, RewardHit Hit, Func<string> Label)> buttons = new();
    readonly List<string> labels = new();
    Part[] bar;
    double thumbHigh, thumbNatural;

    protected static void AskCommon(NativePictures pics, bool scrolls = false)
    {
        foreach (var s in BagSlotLook.Symbols) pics.Get(s, 0);
        pics.Get(Clock, 1);
        if (scrolls) foreach (var s in new[] { BarUp, BarDown, BarThumb }) Rests(pics, s);
    }

    /// <summary>The empty slot under every item, also under a tile without one.</summary>
    protected static NativePicture EmptyOf(NativePictures pics) => Only(pics, "export_slot", "m_defaultSlotBg");

    // ---- making the parts, from the back to the front

    /// <summary>A slot where the window has it, <paramref name="size"/> times as large as a slot is. They are counted in the order they are made.</summary>
    protected void NewSlot(RewardHit hit, double size = 1)
    {
        var l = NewLayer();
        var box = win.BoxOf(hit);
        Put(l, new Transform2D(new Vector2((float)size, 0), new Vector2(0, (float)size), At(box)));
        slots.Add((l, hit, size));
    }

    /// <summary>A slot whose layer is already there, in a clip.</summary>
    protected void NewSlot(DrawLayer layer, RewardHit hit) => slots.Add((layer, hit, 1));

    /// <summary>A button of the window with the words the client puts on it.</summary>
    protected void NewButton(string symbol, RewardHit hit, Func<string> label = null)
    {
        int i = buttons.Count;
        buttons.Add((NewPart(symbol, i, DrawButton), hit, label));
        labels.Add(null);
    }

    protected void NewBar() =>
        bar = [NewPart(BarUp, 0, DrawPart), NewPart(BarDown, 0, DrawPart), NewPart(BarThumb, 0, DrawThumb)];

    // ---- drawing them

    /// <summary>Which slot of the window stands at a drawn place: a list's moves with its scroll.</summary>
    protected virtual RewardHit SlotHit(int shown) => slots[shown].Hit;

    protected override void DrawSlot(int shown)
    {
        win.Read(win.BindingOf(SlotHit(shown)), look);
        DrawSlotLook(slots[shown].Layer, shown, look, false);
    }

    protected override BagSlotLook ShownLook(int shown) => shown < slots.Count && win.BindingOf(SlotHit(shown)) is { } binding ? win.Read(binding, look) : null;

    protected string StateOf(RewardHit hit) => !win.Enabled(hit) ? "disabled" : win.Hover != hit ? "up" : win.Down(hit) ? "down" : "over";

    protected void DrawSlots() { for (int i = 0; i < slots.Count; i++) DrawSlot(i); }

    /// <summary>The window has the button now.</summary>
    protected virtual bool There(RewardHit button) => true;

    protected void DrawButtons()
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            var (part, hit, label) = buttons[i];
            if (!There(hit)) { if (part.State != null) Hide(part); continue; }
            string state = StateOf(hit), says = label?.Invoke();
            bool renamed = labels[i] != says;
            labels[i] = says;
            if (part.State != state) Show(part, state);
            else if (renamed) { part.Layer.Clear(); DrawButton(part); }
        }
    }

    void DrawButton(Part p)
    {
        var box = win.BoxOf(buttons[p.Index].Hit);
        var pic = pics.Get(p.Symbol, p.Frame);
        DrawPicture(p.Layer, pic, At(box));
        if (pic.Texts.Count > 0 && labels[p.Index] is { Length: > 0 } says) DrawTextWithin(p.Layer, pic.Texts[0], says, At(box), (float)box.Width - 28);
    }

    void DrawPart(Part p) => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero);

    /// <summary>The thumb is as long as the shown rows' share of the track.</summary>
    void DrawThumb(Part p)
    {
        if (thumbNatural == 0) thumbNatural = pics.Get(p.Symbol, 0).Bounds.Size.Y;
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Transform2D.Identity.Scaled(new Vector2(1, (float)(win.List.ThumbHeight / thumbNatural)))), Vector2.Zero);
    }

    protected void DrawBar()
    {
        var scroll = win.List;
        Put(bar[0].Layer, At(scroll.X, scroll.Y));
        Put(bar[1].Layer, At(scroll.X, scroll.Y + scroll.Arrow + scroll.Track));
        Put(bar[2].Layer, At(scroll.X, scroll.ThumbY));
        if (StateOf(new(RewardPart.Up)) is var up && bar[0].State != up) Show(bar[0], up);
        if (StateOf(new(RewardPart.Down)) is var down && bar[1].State != down) Show(bar[1], down);
        if (scroll.Last == 0) Hide(bar[2]);
        else if (thumbHigh != scroll.ThumbHeight && bar[2].State != null) { bar[2].Layer.Clear(); DrawThumb(bar[2]); }
        thumbHigh = scroll.ThumbHeight;
        if (scroll.Last > 0 && (scroll.Dragging ? "down" : StateOf(new(RewardPart.Thumb))) is var thumb && bar[2].State != thumb) Show(bar[2], thumb);
    }

    protected static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));

    /// <summary>The light on the slot under the mouse; a list's tiles have their own.</summary>
    protected void DrawGlow()
    {
        for (int i = 0; i < slots.Count; i++)
            if (win.Hover.Part == RewardPart.Slot && SlotHit(i) == win.Hover)
            {
                var (under, at) = GlowPlace(i);
                GlowUnder(under);
                GlowOn(i, at, (float)slots[i].Size);
                return;
            }
        GlowOn(-1, Vector2.Zero);
    }

    /// <summary>Where the light of a slot under the mouse goes: on the window, or on the layer the slot moves with.</summary>
    protected virtual (DrawLayer Under, Vector2 At) GlowPlace(int shown) => (null, At(win.BoxOf(win.Hover)));

    /// <summary>The place a field has for its text, without the margins of its format.</summary>
    protected PictureText Field(NativePicture p, string name = null)
    {
        foreach (var t in p.Texts) if (name == null || t.Name == name) return t.Inside;
        pics.Fail("no text field " + name);
        return new PictureText(name ?? "", new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
    }
}
