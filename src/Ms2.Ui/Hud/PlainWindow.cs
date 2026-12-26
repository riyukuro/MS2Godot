using Ms2.Ui.Items;
using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What of a plain window has to be drawn again.</summary>
[Flags]
public enum PlainDirty { None = 0, Look = 1, Content = 2, Rows = 4, Values = 8, All = 15 }

/// <summary>What the mouse is on in a <see cref="PlainWindow"/>: a part, by its number in the window's own list of parts, and which one.</summary>
public readonly record struct PlainHit(int Part, int Index = 0)
{
    // written out: the one the compiler makes goes through the default comparers
    public bool Equals(PlainHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => Part << 16 ^ Index;
}

/// <summary>Item slots in rows: the first one's place, from one to the next both ways, how many stand in a row and how many there are.</summary>
public readonly record struct SlotGrid(double X, double Y, double Step, int Columns, int Count)
{
    public const double Slot = 60;
    public ChatRect Box(int i) => new(X + i % Columns * Step, Y + i / Columns * Step, Slot, Slot);

    /// <summary>Which of the first <paramref name="shown"/> slots is at a place, -1 for none.</summary>
    public int At(double x, double y, int shown)
    {
        (x, y) = (x - X, y - Y);
        if (x < 0 || y < 0 || x >= Columns * Step || x % Step >= Slot || y % Step >= Slot) return -1;
        int i = (int)(y / Step) * Columns + (int)(x / Step);
        return i < Math.Min(shown, Count) ? i : -1;
    }
}

/// <summary>What a plain window shows, for the desktop's and the phone's window alike. Its controller fills it in the movie's place.</summary>
public abstract class PlainModel
{
    public Func<UiHost, AsObject> Opening;
    /// <summary>The size the window is put in the middle by.</summary>
    public Func<(double Width, double Height)> Size = static () => (0, 0);
    /// <summary>What stands out over the window's upper edge; the window is placed with it.</summary>
    public double Above;
    /// <summary>A phone's page that fills the screen.</summary>
    public bool CoversStage { get; set; }
    /// <summary>Ours: on a stage smaller than the window (a small screen, a large interface) the original's hides its title or its last
    /// rows. This one is drawn as much smaller as it has to be.</summary>
    public double Fit { get; private set; } = 1;
    /// <summary><see cref="Fit"/> is another one.</summary>
    public Action Fitted;
    const double FitMargin = 4;

    /// <summary>Takes the size for a stage; whether it is another one than before.</summary>
    public bool FitTo(double stageW, double stageH)
    {
        var (w, h) = Size();
        double now = CoversStage || stageW <= 0 || stageH <= 0 || w <= 0 || h <= 0 ? 1
            : Math.Min(1, Math.Min(stageW / (w + 2 * FitMargin), stageH / (h + Above + 2 * Math.Max(Above, FitMargin))));
        if (now == Fit) return false;
        Fit = now;
        Fitted?.Invoke();
        return true;
    }
    public Action<PlainDirty> Changed = static _ => { };
    /// <summary>The back key's step inside the window; false when only the window itself is left to close.</summary>
    public Func<bool> StepBack = static () => false;
}

/// <summary>A controller whose window is drawn by the engine while <see cref="Native"/> is set, else by its movie.</summary>
public abstract class PlainController<TModel> : UiController where TModel : PlainModel
{
    /// <summary>What the drawn window shows; null while the movie is the window.</summary>
    public TModel Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Opening(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true } || base.CoversStage;
    /// <summary>The back key first undoes the last step inside a phone's page.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native == null) return base.AlignEntity(stageW, stageH);
        if (Native.CoversStage) { SetPositionInt(0, 0); return true; }
        var (w, h) = Native.Size();
        SetPlace((stageW - w * Native.Fit) / 2, (stageH - (h + Native.Above) * Native.Fit) / 2);
        return true;
    }

    /// <summary>A window that is drawn smaller to fit the stage stays whole on it, also where the player left it.</summary>
    public override void Layout(double stageW, double stageH)
    {
        bool other = Native?.FitTo(stageW, stageH) == true;
        base.Layout(stageW, stageH);
        if (Native is not { CoversStage: false } n || Host?.Entity == null || n.Fit == 1 && !other) return;
        var (w, h) = n.Size();
        var (x, y) = Position();
        double top = n.Above * n.Fit;
        var (nx, ny) = (Math.Clamp(x, 0, Math.Max(0, stageW - w * n.Fit)), Math.Clamp(y, top, Math.Max(top, stageH - h * n.Fit)));
        if (nx != x || ny != y) SetPlace(nx, ny);
    }

    /// <summary>A slot's picture, for the drawn window.</summary>
    public virtual bool SlotMembers(string binding, List<(string Name, object Value)> members) =>
        Model != null && Model.ItemSlots.TryGetValue(binding, out var slot) && slot is ItemInfoSlot { Item: { } item } info &&
        ItemSlot.Build(members, item, Model.HasLocalPlayer, info.IconType, Model, Model.ItemSlotSources);

    protected void SetPlace(double x, double y)
    {
        Host.Set(Host.Entity, "x", x);
        Host.Set(Host.Entity, "y", y);
    }
}

/// <summary>
/// A dialog of a few parts: a title bar to drag it by, a close button, and perhaps one list with a scroll bar. What the mouse is on,
/// what is held and what a click means is the same for all of them; a window adds its own parts, where they are and what they do.
/// The parts of every such window begin with <see cref="None"/> to <see cref="ScrollTrack"/> in this order.
/// </summary>
public abstract class PlainWindow : IDrawnWindow
{
    public const int None = 0, Panel = 1, Bar = 2, Close = 3, ScrollUp = 4, ScrollDown = 5, ScrollThumb = 6, ScrollTrack = 7, Own = 8;

    /// <summary>The window's list, null when it has none.</summary>
    public readonly ListScroll Scroll;
    /// <summary>A second list beside it. Its bar has the same parts with the index 1.</summary>
    public readonly ListScroll Second;
    ListScroll turning;
    public Action CloseAsked, WindowDrag, WindowDrop;
    /// <summary>The mouse came from one part to another, or what is under it changed.</summary>
    public Action<PlainHit, PlainHit> Hovered;
    public PlainHit Hover { get; private set; }
    public PlainHit Pressed { get; private set; }
    bool barTaken;
    object pressedFor;

    protected PlainWindow(ListScroll scroll = null, ListScroll second = null)
    {
        (Scroll, Second) = (scroll, second);
        foreach (var s in new[] { scroll, second })
            if (s != null) s.Moved = () => { ScrollMoved(); Mark(PlainDirty.Rows); };
    }

    /// <summary>The list a part of a scroll bar belongs to.</summary>
    public ListScroll ScrollOf(PlainHit hit) => hit.Index == 1 ? Second : Scroll;

    /// <summary>The model without its own type.</summary>
    public abstract PlainModel Shown { get; }
    public abstract (double Width, double Height) Extent { get; }
    public abstract (double Width, double Height) BarExtent { get; }
    /// <summary>What is at a place of the window.</summary>
    public abstract PlainHit HitTest(double x, double y);
    /// <summary>Whether a part of the window's own answers a press now.</summary>
    protected abstract bool TakesOwn(PlainHit hit);
    protected abstract void Click(PlainHit hit);
    /// <summary>What a press on a part is meant for: a click does nothing when that changed while the button was down.</summary>
    protected virtual object For(PlainHit hit) => null;
    protected virtual bool Chosen(PlainHit hit) => false;
    protected virtual void ScrollMoved() { }

    public bool Takes(PlainHit hit) => hit.Part switch
    {
        None or Panel => false,
        Bar or Close => true,
        ScrollUp => ScrollOf(hit) is { First: > 0 },
        ScrollDown => ScrollOf(hit) is { } s && s.First < s.Last,
        ScrollThumb or ScrollTrack => ScrollOf(hit) is { Last: > 0 },
        _ => TakesOwn(hit),
    };

    // ---- drawing

    PlainDirty dirty = PlainDirty.All;
    public Action Changed { get; set; }
    public bool Dirty => dirty != PlainDirty.None;
    public void Mark(PlainDirty what) { dirty |= what; Changed?.Invoke(); }
    public void MarkAll() => Mark(PlainDirty.All);
    public PlainDirty TakeDirty() { var d = dirty; dirty = PlainDirty.None; return d; }
    public void Wake() => MarkAll();

    public string StateOf(PlainHit hit)
    {
        if (!Takes(hit)) return "disabled";
        bool over = Hover == hit, down = Pressed == hit && (over || hit.Part == ScrollThumb);
        if (Chosen(hit)) return down ? "selected_down" : over ? "selected_over" : "selected_up";
        return down ? "down" : over ? "over" : "up";
    }

    // ---- the mouse

    public bool Pressing => Pressed.Part != None;
    public bool Counting => turning is { Repeating: true };
    public virtual void Advance(double dt) => turning?.Advance(dt, Hover == Pressed);

    protected void Look(PlainHit hover, PlainHit pressed)
    {
        if (hover == Hover && pressed == Pressed) return;
        var (from, let) = (Hover, Pressed.Part != None && pressed.Part == None);
        (Hover, Pressed) = (hover, pressed);
        Mark(PlainDirty.Look);
        if (from != hover || let) Hovered?.Invoke(from, hover);
    }

    /// <summary>What is under the mouse is another thing now: its tooltip comes anew.</summary>
    protected void HoverAgain() { if (Hover.Part >= Own) Hovered?.Invoke(Hover, Hover); }

    public void MouseMove(double x, double y)
    {
        if (turning is { Dragging: true }) { turning.Drag(y); return; }
        Look(HitTest(x, y), Pressed);
    }

    public void MouseGone() { LetGo(); Look(default, default); }
    public virtual void PressedOutside() => LetGo();

    void LetGo()
    {
        turning?.Release();
        turning = null;
        if (barTaken) { barTaken = false; WindowDrop?.Invoke(); }
        Look(Hover, default);
    }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        if (!Takes(Hover)) return;
        Look(Hover, Hover);
        pressedFor = For(Hover);
        if (Hover.Part == Bar) { barTaken = true; WindowDrag?.Invoke(); }
        else if (PartOfBar(Hover.Part) is { } part) (turning = ScrollOf(Hover)).Press(part, y);
    }

    static ScrollPart? PartOfBar(int part) => part switch
    {
        ScrollUp => ScrollPart.Up, ScrollDown => ScrollPart.Down, ScrollThumb => ScrollPart.Thumb, ScrollTrack => ScrollPart.Track, _ => null,
    };

    public void MouseUp(double x, double y, bool shift = false)
    {
        var from = Pressed;
        LetGo();
        MouseMove(x, y);
        if (from.Part == None || Hover != from || !Equals(For(from), pressedFor)) return;
        Press(from);
    }

    /// <summary>A part was pressed, by the mouse, a finger or the pad.</summary>
    public void Press(PlainHit hit)
    {
        if (!Takes(hit)) return;
        if (hit.Part == Close) CloseAsked?.Invoke();
        else if (hit.Part >= Own) Click(hit);
    }

    public virtual void RightDown(double x, double y) { }
    public virtual void RightUp(double x, double y) { }

    /// <summary>Whether the wheel turns the list at a place.</summary>
    protected virtual bool OnRows(double x, double y) => false;
    /// <summary>The height of a row of the list.</summary>
    protected virtual double RowStep => 0;
    /// <summary>The list a wheel turns at a place and the height of its row.</summary>
    protected virtual (ListScroll Scroll, double Row) RowsAt(double x, double y) => OnRows(x, y) ? (Scroll, RowStep) : default;
    public double WheelRow(double x, double y) => RowsAt(x, y) is ({ Last: > 0 }, var row) ? row : 0;

    public bool Wheel(double x, double y, int steps)
    {
        if (RowsAt(x, y).Scroll is not { } list) return false;
        list.Wheel(steps);
        MouseMove(x, y);
        return true;
    }

    /// <summary>The part of the list's scroll bar at a place.</summary>
    protected int BarPartAt(double x, double y) => BarPartAt(Scroll, x, y);
    protected static int BarPartAt(ListScroll scroll, double x, double y) => scroll?.PartAt(x, y) switch
    {
        ScrollPart.Up => ScrollUp, ScrollPart.Down => ScrollDown, ScrollPart.Thumb => ScrollThumb, ScrollPart.Track => ScrollTrack, _ => None,
    };

    // ---- the sounds

    public abstract PressSounds Sounds { get; }
    public string PressSound(double x, double y) => HitTest(x, y) is var hit && Takes(hit) ? Sounds[hit.Part] : null;

    // ---- the pad

    /// <summary>The places the pad's focus can stand on.</summary>
    public abstract void PadPlaces(Pad.PadParts into);
    public abstract PlainHit PadFirst { get; }
    /// <summary>The pad's button does something at a part.</summary>
    public virtual bool PadTakes(PlainHit hit) => Takes(hit);
    /// <summary>A part that is looked at and has a tooltip, but that nothing is pressed on.</summary>
    public virtual string SlotOf(PlainHit hit) => null;
    public void Light(PlainHit hit) => Look(hit, default);
}

/// <summary>A plain window over its model.</summary>
public abstract class PlainWindow<TModel> : PlainWindow where TModel : PlainModel, new()
{
    public readonly TModel Model;

    protected PlainWindow(TModel model = null, ListScroll scroll = null, ListScroll second = null) : base(scroll, second)
    {
        Model = model ?? new();
        Model.Changed = what => { Refreshed(what); Mark(what); };
        Model.Size = () => Extent;
    }

    public sealed override PlainModel Shown => Model;
    /// <summary>The model holds something else now.</summary>
    protected virtual void Refreshed(PlainDirty what) { }
}
