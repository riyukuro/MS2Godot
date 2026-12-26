using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The parts of a scroll's window under the mouse.</summary>
public enum ItemScrollPart { None, Body, Bar, Close, Slot, Submit, Count, CountStep, Values, Keep, Set }

/// <summary>A part and which one of its kind.</summary>
public readonly record struct ScrollHit(ItemScrollPart Part, int Index = 0)
{
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(ScrollHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 16 ^ Index;
}

/// <summary>A scroll's window with a mouse: the places of its movie (<see cref="ScrollPlan"/>) and what the mouse does there.</summary>
public sealed partial class ScrollWindow(ScrollPlan plan) : ScrollWindowState, IDrawnWindow
{
    public ScrollPlan Plan { get; } = plan;

    /// <summary>The mouse went from one part to another; the same part twice when what it shows changed.</summary>
    public Action<ScrollHit, ScrollHit> Hovered;
    /// <summary>The slot's item is dragged out; a click with the right button, or one with Shift held, on it.</summary>
    public Action<string> SlotDrag, SlotUsed, SlotLinked;
    public Action WindowDrag, WindowDrop, CloseAsked;
    /// <summary>The item in a slot, 0 for none.</summary>
    public Func<string, long> ItemAt = static _ => 0;
    /// <summary>Adds what a slot's looks are made of; false leaves the slot empty.</summary>
    public Func<string, List<(string, object)>, bool> SlotMembers;
    public Action Changed { get; set; }

    ScrollHit hover, pressed, rightPressed;
    bool strayed, barTaken;
    double mouseX, mouseY = -1, pressX, pressY;
    long pressedItem, pressedRight;
    ScrollDirty dirty = ScrollDirty.All;
    readonly List<(string, object)> members = new(48);
    readonly BagSlotLook dragLook = new();

    public ScrollHit Hover => hover;
    public bool Down(ScrollHit h) => pressed == h && hover == h;
    public bool Pressing => pressed.Part != ItemScrollPart.None;
    public bool TooltipWaits => Pressing && !(strayed && hover == pressed);
    public bool Counting => Runs;
    public void Advance(double dt) => Step(dt);

    protected override void Mark(ScrollDirty what)
    {
        bool first = !Dirty;
        dirty |= what;
        if (first && Dirty) Changed?.Invoke();
    }

    public bool Dirty => dirty != ScrollDirty.None;
    public ScrollDirty TakeDirty() { var was = dirty; dirty = ScrollDirty.None; return was; }
    public void MarkAll() => Mark(ScrollDirty.All);
    public override void Wake() => Changed?.Invoke();

    /// <summary>The slots were filled again.</summary>
    public Action Filled;
    protected override void Showed()
    {
        if (!CanCount) EndTyping();
        WriteCount();
        Filled?.Invoke();
        if (hover.Part == ItemScrollPart.None) return;
        var on = HitTest(mouseX, mouseY);
        if (on != hover) SetHover(on);
        else if (on.Part == ItemScrollPart.Slot) Hovered?.Invoke(on, on);
    }

    /// <summary>The look of a slot; null gives an empty one.</summary>
    public BagSlotLook Read(string binding, BagSlotLook look)
    {
        members.Clear();
        look.Read(binding != null && SlotMembers?.Invoke(binding, members) == true ? members : null);
        return look;
    }

    /// <summary>The slot at a part, by the controller's names; also an empty one, which an item can be dropped on.</summary>
    public string BindingOf(ScrollHit h) => h.Part == ItemScrollPart.Slot && (uint)h.Index < (uint)Board.Slots.Count ? Board.Slots[h.Index].Binding : null;

    public ScrollRect BoxOf(ScrollHit h) => h.Part switch
    {
        ItemScrollPart.Slot => SlotAt(h.Index),
        ItemScrollPart.Values => ValuesAt,
        ItemScrollPart.Set => Plan.Values with { Y = Plan.Values.Y + h.Index * Plan.SetStep },
        ItemScrollPart.Keep => LockAt(h.Index),
        ItemScrollPart.Count => Plan.CountField,
        ItemScrollPart.CountStep => Plan.CountStepAt(h.Index),
        ItemScrollPart.Submit => Plan.Button with { Y = Plan.Button.Y + Taller },
        ItemScrollPart.Close => Plan.Close,
        _ => default,
    };

    ScrollRect SlotAt(int slot)
    {
        var box = Plan.SlotAt(slot, Board.Slots.Count);
        return slot < Plan.Slots.Count && Plan.MovedBy(Board.Page, Plan.Slots[slot].Clip) is not 0 and var by ? box with { Y = box.Y + by } : box;
    }

    // ---- the values

    public ScrollRect ValuesAt => Plan.Values with { Y = Plan.Values.Y + Plan.MovedBy(Board.Page, Plan.ValuesClip) };

    /// <summary>Where the item's values were drawn, from the box's top: the middle of the first one, and the way from one to the next. The
    /// original's locks stand further apart than its lines; here each stands beside its own.</summary>
    public void RowsDrawn(double first, double step) { if (step > 0) (firstRow, rowStep) = (first, step); }
    double firstRow = 44, rowStep = 20;
    ScrollRect LockAt(int row) => new(Plan.Values.X + ScrollPlan.LockX - 1, ValuesAt.Y + firstRow + row * rowStep - ScrollPlan.LockSize / 2, ScrollPlan.LockSize, Math.Min(ScrollPlan.LockSize, rowStep));

    /// <summary>The original centres the text over the box's left part, whose right end the values seldom reach.</summary>
    const double TipWidth = 258;
    /// <summary>The whole text of a box.</summary>
    public string TextIn(ScrollHit h) => h.Part switch
    {
        ItemScrollPart.Values => Board.Values?.Text,
        ItemScrollPart.Set => h.Index == 0 ? Board.Choice?.Before : Board.Choice?.After,
        _ => null,
    };
    public ScrollRect TextBox(ScrollHit h) => BoxOf(h) with { Width = TipWidth };

    /// <summary>How much further down the window goes than the original's empty one, for its texts.</summary>
    public double Taller { get; private set; }
    /// <summary>The window has to go on to <paramref name="end"/>.</summary>
    public void Grow(double end) => GrowBy(end - ScrollPlan.FlowEnd);
    public void GrowBy(double more)
    {
        more = Math.Clamp(more, 0, Room);
        if (more == Taller) return;
        Taller = more;
        Grown?.Invoke();
    }
    /// <summary>By how much it can: its button has to stay on the stage. Texts that need more are made smaller.</summary>
    public double Room => StageHigh == null ? double.PositiveInfinity : Math.Max(0, Math.Floor(StageHigh() - Plan.Height));
    public Func<double> StageHigh;
    /// <summary>The window has another height: what takes the mouse follows.</summary>
    public Action Grown;

    public ScrollHit HitTest(double x, double y)
    {
        if (!new ScrollRect(0, 0, Plan.Width, Plan.Height + Taller).Has(x, y)) return default;
        if (Plan.Close.Has(x, y)) return new(ItemScrollPart.Close);
        if (y < ScrollPlan.BarHeight) return new(ItemScrollPart.Bar);
        if (BoxOf(new(ItemScrollPart.Submit)).Has(x, y)) return new(ItemScrollPart.Submit);
        for (int i = 0; i < Board.Slots.Count; i++) if (BoxOf(new(ItemScrollPart.Slot, i)).Has(x, y)) return new(ItemScrollPart.Slot, i);
        if (Board.Count is { Open: true })
        {
            if (Plan.CountField.Has(x, y)) return new(ItemScrollPart.Count);
            for (int i = 0; i < ScrollPlan.CountSteps.Length; i++) if (Plan.CountStepAt(i).Has(x, y)) return new(ItemScrollPart.CountStep, i);
        }
        // the second one lies over the end of the first
        if (Board.Choice != null) for (int i = 1; i >= 0; i--) if (BoxOf(new(ItemScrollPart.Set, i)).Has(x, y)) return new(ItemScrollPart.Set, i);
        if (Board.Values is { } values)
        {
            if (values.Open) for (int i = 0; i < values.Count; i++) if (BoxOf(new(ItemScrollPart.Keep, i)).Has(x, y)) return new(ItemScrollPart.Keep, i);
            if (ValuesAt.Has(x, y)) return new(ItemScrollPart.Values);
        }
        return new(ItemScrollPart.Body);
    }

    public bool Enabled(ScrollHit h) => h.Part switch
    {
        ItemScrollPart.Submit => ButtonOn,
        ItemScrollPart.Count or ItemScrollPart.CountStep or ItemScrollPart.Keep or ItemScrollPart.Set => CanChange,
        _ => true,
    };

    static readonly PressSounds PartSounds = PressSounds.Of(
        (ItemScrollPart.None, "no part"), (ItemScrollPart.Body, "the window's picture"), (ItemScrollPart.Bar, "the title bar"),
        (ItemScrollPart.Slot, "an item slot; its item sounds by itself"), (ItemScrollPart.Count, "a text field"),
        (ItemScrollPart.Values, "a box that only shows"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y) is var h && Enabled(h) ? PartSounds[(int)h.Part] : null;

    static ScrollDirty PartDirty(ScrollHit h) => h.Part switch
    {
        ItemScrollPart.Slot => ScrollDirty.Light,
        ItemScrollPart.Submit => ScrollDirty.Button,
        ItemScrollPart.Close => ScrollDirty.Close,
        ItemScrollPart.Count or ItemScrollPart.CountStep => ScrollDirty.Count,
        ItemScrollPart.Keep or ItemScrollPart.Set => ScrollDirty.Values,
        _ => ScrollDirty.None,
    };

    void MarkParts(ScrollHit a, ScrollHit b)
    {
        if ((PartDirty(a) | PartDirty(b)) is not ScrollDirty.None and var what) Mark(what);
    }

    void SetHover(ScrollHit to)
    {
        if (to == hover) return;
        var from = hover;
        hover = to;
        if (from == pressed) strayed = true;
        MarkParts(from, to);
        Hovered?.Invoke(from, to);
    }

    void SetPressed(ScrollHit to)
    {
        if (to == pressed) return;
        MarkParts(pressed, to);
        (pressed, strayed) = (to, false);
    }

    long ItemOf(ScrollHit h) => BindingOf(h) is { } name ? ItemAt(name) : 0;

    public void MouseMove(double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        if (pressedItem != 0 && Math.Max(Math.Abs(x - pressX), Math.Abs(y - pressY)) >= BagWindow.DragDistance)
        {
            var (from, item) = (pressed, pressedItem);
            pressedItem = 0;
            SetPressed(default);
            if (CanChange && ItemOf(from) == item && Read(BindingOf(from), dragLook) is { Empty: false, NoDrag: false }) SlotDrag?.Invoke(BindingOf(from));
        }
        if (pressed.Part == ItemScrollPart.Count) CountText?.Drag(InCount(x));
        SetHover(HitTest(x, y));
    }

    void LetGo()
    {
        SetPressed(default);
        CountText?.Release();
        pressedItem = 0;
        if (!barTaken) return;
        barTaken = false;
        WindowDrop?.Invoke();
    }

    public void MouseGone()
    {
        SetHover(default);
        LetGo();
        rightPressed = default;
    }

    public void PressedOutside() { }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        (pressX, pressY) = (x, y);
        SetPressed(hover);
        pressedItem = ItemOf(hover);
        if (hover.Part == ItemScrollPart.Bar) { barTaken = true; WindowDrag?.Invoke(); }
        if (hover.Part == ItemScrollPart.Count && CanCount) CountText?.Press(InCount(x), ShiftDown(), unchecked((uint)Environment.TickCount64));
        else EndTyping();
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var (from, held, item) = (pressed, hover, pressedItem);
        LetGo();
        MouseMove(x, y);
        if (from.Part != ItemScrollPart.None && hover == held && hover != from && hover.Part != ItemScrollPart.None) Hovered?.Invoke(hover, hover);
        if (from.Part == ItemScrollPart.None || hover != from) return;
        // another item can have come into the slot between press and release
        if (from.Part == ItemScrollPart.Slot) { if (shift && item != 0 && ItemOf(from) == item) SlotLinked?.Invoke(BindingOf(from)); }
        else Click(from);
    }

    internal void Click(ScrollHit h)
    {
        if (h.Part == ItemScrollPart.Close) CloseAsked?.Invoke();
        else if (h.Part == ItemScrollPart.Submit) Press();
        else if (h.Part == ItemScrollPart.CountStep) { EndTyping(); StepCount(h.Index); }
        else if (h.Part == ItemScrollPart.Keep) Keep(h.Index);
        else if (h.Part == ItemScrollPart.Set) Choose(h.Index);
    }

    /// <summary>The slot's item goes back into the bag.</summary>
    internal void TakeOut(ScrollHit h) { if (CanChange && !Asked() && ItemOf(h) != 0) SlotUsed?.Invoke(BindingOf(h)); }

    public void RightDown(double x, double y)
    {
        MouseMove(x, y);
        rightPressed = hover;
        pressedRight = ItemOf(hover);
    }

    public void RightUp(double x, double y)
    {
        var from = rightPressed;
        rightPressed = default;
        if (from.Part == ItemScrollPart.Slot && HitTest(x, y) == from && pressedRight != 0 && ItemOf(from) == pressedRight) TakeOut(from);
    }

    public bool Wheel(double x, double y, int steps) => HitTest(x, y).Part != ItemScrollPart.None;
}
