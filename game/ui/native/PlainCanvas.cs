using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the drawings of the <see cref="PlainWindow"/>s share: the close button, the scroll bar and the item slots with the
/// light under the mouse.</summary>
public abstract partial class PlainCanvas : GuildCanvasBase
{
    static readonly BarSet Scroller = new("export_scroll", 22);
    protected const string SlotGround = "export_slot", Exit = "export_btn_exit";
    readonly PlainWindow win;
    Part close;
    Part[] bar;
    /// <summary>The bar belongs to the window's second list.</summary>
    bool second;
    DrawLayer[] slots = Array.Empty<DrawLayer>();
    BagSlotLook[] looks = Array.Empty<BagSlotLook>();
    string[] bound = Array.Empty<string>();
    readonly List<(string Name, object Value)> members = new();

    protected PlainCanvas(string movie, NativeWindowHost host, PlainWindow window, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(movie, host, window, assets, art, image, missing) => win = window;

    protected static void AskClose(NativePictures p) => Rests(p, Exit);
    protected static void AskBar(NativePictures p)
    {
        foreach (string s in new[] { Scroller.Up, Scroller.Down, Scroller.Thumb }) Rests(p, s);
        p.Get(Scroller.Track);
    }
    protected static NativePicture EmptySlot(NativePictures p) => Only(p, SlotGround, "m_defaultSlotBg");
    protected static void AskSlots(NativePictures p)
    {
        EmptySlot(p);
        foreach (string s in BagSlotLook.Symbols) p.Get(s);
        for (int f = p.Timeline(SlotOver).Frames - 1; f >= 0; f--) p.Get(SlotOver, f);
    }

    // ---- the close button and the bar

    protected void MakeClose(double x, double y) => close = NewPart(Exit, 0, p => DrawPicture(p.Layer, pics.Get(Exit, p.Frame), At(x, y)));
    protected void MakeBar(bool ofSecond = false)
    {
        second = ofSecond;
        bar = new[]
        {
            NewPart(Scroller.Track, PlainWindow.ScrollTrack, DrawBar), NewPart(Scroller.Up, PlainWindow.ScrollUp, DrawBar),
            NewPart(Scroller.Down, PlainWindow.ScrollDown, DrawBar), NewPart(Scroller.Thumb, PlainWindow.ScrollThumb, DrawBar),
        };
    }
    PlainHit BarHit(Part p) => new(p.Index, second ? 1 : 0);

    protected void ShowClose() => Show(close, win.StateOf(new(PlainWindow.Close)));
    protected void ShowBar(bool rowsDirty)
    {
        foreach (var p in bar)
            if (p.Index == PlainWindow.ScrollThumb && win.ScrollOf(BarHit(p)).Last == 0) Hide(p);
            else ShowAgain(p, win.StateOf(BarHit(p)), rowsDirty);
    }
    /// <summary>A part in its state, drawn again also in the same state when what it shows changed.</summary>
    protected void ShowAgain(Part p, string state, bool again) { if (again || p.State != state) Show(p, state); }

    void DrawBar(Part p)
    {
        var s = win.ScrollOf(BarHit(p));
        double y = p.Index switch { PlainWindow.ScrollUp => s.Y, PlainWindow.ScrollDown => s.Y + s.Arrow + s.Track, PlainWindow.ScrollThumb => s.ThumbY, _ => s.Y + s.Arrow };
        double tall = p.Index switch { PlainWindow.ScrollThumb => s.ThumbHeight, PlainWindow.ScrollTrack => s.Track, _ => s.Arrow };
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Scaled(1, tall / s.Arrow)), At(s.X, y));
    }

    // ---- the item slots

    /// <summary>What a slot's item shows, by the slot's name.</summary>
    protected abstract bool Members(string binding, List<(string Name, object Value)> members);
    /// <summary>The slot the mouse is on and its place, -1 for none.</summary>
    protected virtual (int Slot, ChatRect Box) Lit => (-1, default);

    protected void MakeSlots(int count, DrawLayer inside = null)
    {
        (slots, looks, bound) = (new DrawLayer[count], new BagSlotLook[count], new string[count]);
        for (int i = 0; i < count; i++) (slots[i], looks[i]) = (NewLayer(false, inside), new BagSlotLook());
        MakeGlow(inside);
    }

    /// <summary>A slot's item at its place; without a name nothing is there.</summary>
    protected void SetSlot(int i, string binding, ChatRect at)
    {
        bound[i] = binding;
        RenderingServer.CanvasItemSetTransform(slots[i].Id, new Transform2D(0, At(at.X, at.Y)));
        members.Clear();
        looks[i].Read(binding != null && Members(binding, members) ? members : null);
        DrawSlot(i);
    }

    protected void LightSlot()
    {
        var (slot, box) = Lit;
        GlowOn(slot, slot < 0 ? Vector2.Zero : At(box.X, box.Y));
    }

    protected override void DrawSlot(int shown) => DrawSlotLook(slots[shown], shown, looks[shown], false);
    protected override BagSlotLook ShownLook(int shown) => shown < looks.Length ? looks[shown] : null;
}
