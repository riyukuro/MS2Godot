using Ms2.Avm2;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>A window of a reward box drawn without its movie, as its controller sees it.</summary>
public interface IRewardWindow
{
    /// <summary>Makes the window on its host's stage and gives the clip the dialog's placing, layer and drag work on.</summary>
    AsObject Open(UiHost host);
    /// <summary>The window covers the whole stage (a phone's).</summary>
    bool CoversStage => false;
    /// <summary>The key that closes windows: true when the window has taken it.</summary>
    bool StepBack() => false;
}

/// <summary>The same with what it shows, made anew by the controller whenever something changes.</summary>
public interface IRewardWindow<in TBoard> : IRewardWindow
{
    void Show(TBoard board);
}

/// <summary>The parts of a reward box's window under the mouse. A tile is a slot that a click does something with, a slot only shows.</summary>
public enum RewardPart { None, Body, Bar, Close, Slot, Tile, Up, Down, Thumb, Track, Button, Figure }

/// <summary>A part and which one of its kind.</summary>
public readonly record struct RewardHit(RewardPart Part, int Index = 0)
{
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(RewardHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 16 ^ Index;
}

/// <summary>What of a window has to be drawn again.</summary>
[Flags]
public enum RewardDirty { None = 0, Texts = 1, Slots = 2, Light = 4, Scroll = 8, Buttons = 16, Motion = 32, All = 63 }

/// <summary>
/// What the desktop windows of all reward boxes share: a title bar to drag them by, a close button, slots with items, buttons and at most
/// one list. A window says where its parts are and what a click on one of them does; the rest of the mouse is here.
/// </summary>
public abstract class RewardWindow : IDrawnWindow
{
    public abstract double Width { get; }
    public abstract double Height { get; }

    /// <summary>Makes the clip on the host's stage.</summary>
    internal Func<UiHost, AsObject> Opening;
    public AsObject Open(UiHost host) => Opening(host);

    public Action Changed { get; set; }
    /// <summary>The mouse went from one part to another; the same part twice when what it shows changed.</summary>
    internal Action<RewardHit, RewardHit> Hovered;
    internal Action CloseAsked, WindowDrag, WindowDrop;
    /// <summary>A slot was clicked with shift held: its item goes into the chat.</summary>
    internal Action<string> SlotLinked;
    /// <summary>A slot was clicked with the other button.</summary>
    internal Action<string> SlotUsed;
    /// <summary>Adds what a slot's looks are made of; false leaves the slot empty.</summary>
    internal Func<string, List<(string, object)>, bool> SlotMembers;

    RewardHit hover, pressed;
    bool strayed, barTaken;
    string pressedSlot;
    double mouseX, mouseY = -1;
    RewardDirty dirty = RewardDirty.All;
    readonly List<(string, object)> members = new(48);

    public RewardHit Hover => hover;
    public bool Down(RewardHit h) => pressed == h && hover == h;
    public bool Pressing => pressed.Part != RewardPart.None || Grip is { Held: true };
    /// <summary>Turns the character of a window that shows one.</summary>
    protected FigureGrip Grip;
    public bool TooltipWaits => Grip is { Held: true } || pressed.Part != RewardPart.None && !strayed && hover == pressed;
    public virtual bool Counting => List is { Repeating: true };
    public virtual bool Idles => false;

    // ---- what a window says of itself

    /// <summary>The list's scroll bar; null for a window without one.</summary>
    public virtual ListScroll List => null;
    /// <summary>Where a wheel turn moves the list.</summary>
    protected virtual ScrollRect ListAt => default;
    /// <summary>The title bar the window is dragged by; its parts lie over it.</summary>
    public abstract ScrollRect BarAt { get; }
    public abstract ScrollRect BoxOf(RewardHit h);
    /// <summary>The window's picture is there; beside it the mouse is on the field.</summary>
    protected virtual bool Solid(double x, double y) => true;
    /// <summary>The slot, tile or button at a point; none for the window's picture.</summary>
    protected abstract RewardHit PartAt(double x, double y);
    /// <summary>The slot's name; null for what is no slot or an empty one.</summary>
    public abstract string BindingOf(RewardHit h);
    protected virtual bool On(RewardHit h) => true;
    /// <summary>What a click on a tile or a button does.</summary>
    protected abstract void Use(RewardHit h);

    public bool Enabled(RewardHit h) => h.Part switch
    {
        RewardPart.Up => List.First > 0,
        RewardPart.Down => List.First < List.Last,
        _ => On(h),
    };

    // ---- drawing again

    protected void Mark(RewardDirty what)
    {
        bool first = dirty == RewardDirty.None;
        dirty |= what;
        if (first && Dirty) Changed?.Invoke();
    }

    public bool Dirty => dirty != RewardDirty.None;
    public RewardDirty TakeDirty() { var was = dirty; dirty = RewardDirty.None; return was; }
    public void MarkAll() => Mark(RewardDirty.All);
    public void Wake() => Changed?.Invoke();

    /// <summary>What the window shows is another: all of it is drawn anew, and the part under the mouse says what it is now.</summary>
    protected void Showed()
    {
        MarkAll();
        if (hover.Part == RewardPart.None) return;
        var on = HitTest(mouseX, mouseY);
        if (on != hover) SetHover(on);
        else if (BindingOf(on) != null) Hovered?.Invoke(on, on);
    }

    /// <summary>The look of a slot; null gives an empty one.</summary>
    public BagSlotLook Read(string binding, BagSlotLook look)
    {
        members.Clear();
        look.Read(binding != null && SlotMembers?.Invoke(binding, members) == true ? members : null);
        return look;
    }

    // ---- the mouse

    public RewardHit HitTest(double x, double y)
    {
        if (!new ScrollRect(0, 0, Width, Height).Has(x, y)) return default;
        if (BoxOf(new(RewardPart.Close)).Has(x, y)) return new(RewardPart.Close);
        switch (List?.PartAt(x, y))
        {
            case ScrollPart.Up: return new(RewardPart.Up);
            case ScrollPart.Down: return new(RewardPart.Down);
            case ScrollPart.Thumb: return new(RewardPart.Thumb);
            case ScrollPart.Track: return new(RewardPart.Track);
        }
        if (PartAt(x, y) is { Part: not RewardPart.None } h) return h;
        return BarAt.Has(x, y) ? new(RewardPart.Bar) : Solid(x, y) ? new(RewardPart.Body) : default;
    }

    static readonly PressSounds PartSounds = PressSounds.Of(
        (RewardPart.None, "no part"), (RewardPart.Body, "the window's picture"), (RewardPart.Bar, "the title bar"),
        (RewardPart.Slot, "a slot that only shows"), (RewardPart.Figure, "the character"), (RewardPart.Track, "a scroll bar's track"));
    public PressSounds Sounds => PartSounds;
    public virtual string PressSound(double x, double y) => HitTest(x, y) is var h && Enabled(h) ? PartSounds[(int)h.Part] : null;

    static RewardDirty PartDirty(RewardHit h) => h.Part switch
    {
        RewardPart.Slot or RewardPart.Tile => RewardDirty.Light,
        RewardPart.Up or RewardPart.Down or RewardPart.Thumb => RewardDirty.Scroll,
        RewardPart.Close or RewardPart.Button => RewardDirty.Buttons,
        _ => RewardDirty.None,
    };

    void MarkParts(RewardHit a, RewardHit b)
    {
        if ((PartDirty(a) | PartDirty(b)) is not RewardDirty.None and var what) Mark(what);
    }

    void SetHover(RewardHit to)
    {
        to = Lights.Of(to, pressed, default);
        if (to == hover) return;
        var from = hover;
        hover = to;
        if (from == pressed) strayed = true;
        MarkParts(from, to);
        Hovered?.Invoke(from, to);
    }

    void SetPressed(RewardHit to)
    {
        if (to == pressed) return;
        MarkParts(pressed, to);
        (pressed, strayed) = (to, false);
    }

    /// <summary>The list moved under a resting mouse.</summary>
    protected void ListMoved()
    {
        Mark(RewardDirty.Slots | RewardDirty.Scroll | RewardDirty.Light);
        PartsMoved();
    }

    protected void PartsMoved()
    {
        if (hover.Part != RewardPart.None) SetHover(HitTest(mouseX, mouseY));
    }

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        if (Grip?.Move(x, y) == true) return;
        if (List is { Dragging: true }) List.Drag(y);       // the rest lights up under it all the same
        SetHover(HitTest(x, y));
    }

    void LetGo()
    {
        List?.Release();
        Grip?.Drop();
        SetPressed(default);
        if (!barTaken) return;
        barTaken = false;
        WindowDrop?.Invoke();
    }

    public void MouseGone()
    {
        SetHover(default);
        LetGo();
    }

    /// <summary>The window can be dragged by this part too, beside its bar.</summary>
    protected virtual bool Holds(RewardHit h) => false;

    /// <summary>A press at this place takes the window along.</summary>
    internal bool HeldAt(double x, double y) => HitTest(x, y) is var h && (h.Part == RewardPart.Bar || Holds(h));

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        SetPressed(hover);
        pressedSlot = BindingOf(hover);
        if (hover.Part == RewardPart.Bar || Holds(hover)) { barTaken = true; WindowDrag?.Invoke(); }
        if (hover.Part == RewardPart.Figure) Grip?.Take(0, x, y);
        if (List?.PartAt(x, y) is not (null or ScrollPart.None) and var part) { List.Press(part.Value, y); Wake(); }
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var (from, slot) = (pressed, pressedSlot);
        LetGo();
        MouseMove(x, y);
        if (from.Part == RewardPart.None) return;
        // another item can have come into the slot between press and release
        if (hover != from || BindingOf(from) != slot) return;
        if (shift && slot != null) SlotLinked?.Invoke(slot);
        else Click(from);
    }

    internal void Click(RewardHit h)
    {
        if (h.Part == RewardPart.Close) CloseAsked?.Invoke();
        else if (h.Part is RewardPart.Tile or RewardPart.Button && Enabled(h)) Use(h);
    }

    public void RightDown(double x, double y)
    {
        if (Pressing) return;
        MouseMove(x, y);
        if (hover.Part == RewardPart.Figure) Grip?.Take(FigureGrip.Turning, x, y);
        else if (BindingOf(hover) is { } slot) SlotUsed?.Invoke(slot);
    }
    public void RightUp(double x, double y)
    {
        if (Grip is not { Button: FigureGrip.Turning }) return;
        Grip.Drop();
        if (x < 0 && y < 0) MouseGone(); else MouseMove(x, y);
    }
    public void PressedOutside() { }

    public bool Wheel(double x, double y, int steps)
    {
        if (Grip != null && HitTest(x, y).Part == RewardPart.Figure) { Grip.Wheel(steps); return true; }
        if (List == null || !ListAt.Has(x, y)) return HitTest(x, y).Part != RewardPart.None;
        List.Wheel(steps);
        return true;
    }

    public virtual void Advance(double dt)
    {
        if (List is { Repeating: true }) List.Advance(dt);
    }

    // ---- the pad

    /// <summary>The places the focus goes to.</summary>
    internal abstract void PadPlaces(PadParts into);
    protected void Place(PadParts into, RewardHit h)
    {
        var b = BoxOf(h);
        into.Add(h.Part, h.Index, b.X, b.Y, b.Width, b.Height);
    }

    /// <summary>A part looks as under the mouse.</summary>
    internal void Light(RewardHit on, double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        SetHover(on);
    }

    internal bool ScrollBy(int rows) => List?.MoveTo(List.First + rows) == true;
}
