using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the dismantle window under the mouse. The parts of a scroll bar carry which one it is.</summary>
public enum BreakPart { None, Body, DragBar, Close, Info, Type, Rank, Choice, Many, Item, Result, Preview, BarUp, BarDown, BarThumb, BarTrack, Submit }

/// <summary>A part and which one of its kind.</summary>
public readonly record struct BreakHit(BreakPart Part, int Index = 0)
{
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(BreakHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 16 ^ Index;
}

/// <summary>
/// The dismantle and the donation window with a mouse: their places, which are the movies', the scroll bars, the two choices' open list and
/// what the mouse does. The donation has the same list and button, without choices, expectations or a bar.
/// </summary>
public sealed partial class BreakWindow : BreakWindowState, IDrawnWindow
{
    public readonly record struct Rect(double X, double Y, double Width, double Height)
    {
        public bool Has(double x, double y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
        public double Right => X + Width;
        public double Bottom => Y + Height;
    }

    public const double Width = 455.2, DismantleHeight = 864, DonationHeight = 578, BarHeight = 53;
    public const double SlotSize = 60, SlotStep = 68, RowStep = 62, TextX = 64, TextWidth = 240, TextHeight = 66;
    public const int ShownRowsOfText = 3;
    public const double ChoiceRow = 22;
    /// <summary>What a layout without the rest of the window shows of its film: the frame around the listed items, down to the button's place.</summary>
    public static Rect FilmBox(BreakKind kind) => kind == BreakKind.Donation ? new(10, 212, 435, 348) : new(12, 184, 432, 378);
    const double FitMargin = 4;

    static readonly Rect CloseBox = new(415, 16, 26, 27), TypeBox = new(19, 146, 128, 30), RankBox = new(152, 146, 160, 30), ManyBox = new(317.9, 146, 120, 29);
    public double Height => Kind == BreakKind.Donation ? DonationHeight : DismantleHeight;
    public Rect BoxOf(BreakPart part) => BoxOf(Kind, part);
    public static Rect BoxOf(BreakKind kind, BreakPart part) => part switch
    {
        BreakPart.Close => CloseBox,
        BreakPart.Info => kind == BreakKind.Donation ? new(400, 86, 22, 22) : new(416, 66, 22, 22),
        BreakPart.Type => TypeBox,
        BreakPart.Rank => RankBox,
        BreakPart.Many => ManyBox,
        BreakPart.Submit => kind == BreakKind.Donation ? new(139, 503, 176, 54) : new(140, 475, 176, 54),
        BreakPart.Item => kind == BreakKind.Donation ? new(61, 257, 332, 196) : new(54.5, 238.5, 332, 196),
        BreakPart.Result => new(66, 245, 304, 184),
        BreakPart.Preview => new(51, 627.4, 324, 184),
        _ => default,
    };

    /// <summary>The scroll bars: the listed items', the result's, the expected rows'.</summary>
    public const int ItemBar = 0, ResultBar = 1, PreviewBar = 2, Bars = 3;
    readonly ListScroll[] scrolls = [new(), new(), new()];
    public ListScroll Scroll(int bar) => scrolls[bar];

    /// <summary>The mouse went from one part to another; the same part twice when what it shows changed.</summary>
    public Action<BreakHit, BreakHit> Hovered;
    /// <summary>A slot was filled again.</summary>
    public Action Filled;
    /// <summary>A listed item is dragged out of its slot.</summary>
    public Action<string> SlotDrag;
    /// <summary>A click with the right button, or one with Shift held, on a slot of the list.</summary>
    public Action<string> SlotUsed, SlotLinked;
    public Action CloseAsked, WindowDrag, WindowDrop;
    /// <summary>The item in a slot, 0 for none.</summary>
    public Func<string, long> ItemAt = static _ => 0;
    /// <summary>Adds what a slot's looks are made of; false leaves the slot empty.</summary>
    public Func<string, List<(string, object)>, bool> SlotMembers;
    public Action Changed { get; set; }

    BreakHit hover, pressed, rightPressed;
    bool strayed, barTaken;
    double pressX, pressY, mouseX, mouseY = -1;
    long pressedItem;
    BreakDirty dirty = BreakDirty.All;
    readonly List<(string, object)> members = new(48);
    readonly BagSlotLook dragLook = new();

    public BreakWindow(BreakKind kind) : base(kind)
    {
        scrolls[ItemBar].Place(385, 237, 24, 25, 152);
        scrolls[ResultBar].Place(366, 244, 24, 25, 134);
        scrolls[PreviewBar].Place(385, 634.5, 24, 25, 124);
        scrolls[ItemBar].Moved = () => { Mark(BreakDirty.Items | BreakDirty.ItemBar); Moved(); };
        scrolls[ResultBar].Moved = () => { Mark(BreakDirty.Items | BreakDirty.ItemBar | BreakDirty.Sparks); Moved(); };
        scrolls[PreviewBar].Moved = () => { Mark(BreakDirty.Preview | BreakDirty.PreviewBar); Moved(); };
    }

    /// <summary>The list has as many slots as this.</summary>
    public override void SetSlots(IReadOnlyList<string> slots)
    {
        base.SetSlots(slots);
        scrolls[ItemBar].SetRows((slots.Count + Columns - 1) / Columns, ShownRows);
    }

    public BreakHit Hover => hover;
    public bool Down(BreakHit h) => pressed == h && hover == h;
    public bool Pressing => pressed.Part != BreakPart.None;
    public bool TooltipWaits => Pressing && !(strayed && hover == pressed);
    public bool Counting => Runs || Array.Exists(scrolls, static s => s.Repeating);

    // ---- its size on a small stage

    /// <summary>What the original centres the window by: a little higher than the middle.</summary>
    public override (double Width, double Height) CentredSize => (Width, Kind == BreakKind.Donation ? 631 : 877);
    /// <summary>Ours: the original's window is higher than a small stage, which hides what is expected and its button. It is drawn smaller there.</summary>
    public double Fit { get; private set; } = 1;
    public Action Fitted;

    public void FitTo(double stageW, double stageH)
    {
        double now = stageW > 0 && stageH > 0 ? Math.Min(1, Math.Min(stageW / (Width + 2 * FitMargin), stageH / (Height + 2 * FitMargin))) : 1;
        if (now == Fit) return;
        Fit = now;
        Fitted?.Invoke();
    }

    // ---- drawing again

    protected override void Mark(BreakDirty what)
    {
        bool first = !Dirty;
        dirty |= what;
        if (first && Dirty) Changed?.Invoke();
    }

    public bool Dirty => dirty != BreakDirty.None;
    public BreakDirty TakeDirty() { var was = dirty; dirty = BreakDirty.None; return was; }
    public void MarkAll() => Mark(BreakDirty.All);
    public override void Wake() => Changed?.Invoke();

    // ---- the list, the rows and their slots

    public override int TopRow => scrolls[ItemBar].First;
    public override int ResultTop => scrolls[ResultBar].First;
    public override void ScrollTo(int row) => scrolls[ItemBar].MoveTo(row);
    protected override void ResultChanged()
    {
        scrolls[ResultBar].SetRows(Phase == BreakPhase.Result ? Result.Count : 0, ShownRowsOfText);
        scrolls[ResultBar].MoveTo(0);
        if (!CanChange) OpenList(BreakPart.None);
    }
    protected override void PreviewChanged() => scrolls[PreviewBar].SetRows(Preview.Count, ShownRowsOfText);

    protected override void SlotFilled(string binding)
    {
        Mark(BreakDirty.Items);
        Filled?.Invoke();
        if (hover.Part == BreakPart.Item && (binding == null || BindingOf(hover) == binding)) Hovered?.Invoke(hover, hover);
    }

    /// <summary>The look of a slot; null gives an empty one.</summary>
    public BagSlotLook Read(string binding, BagSlotLook look)
    {
        members.Clear();
        look.Read(binding != null && SlotMembers?.Invoke(binding, members) == true ? members : null);
        return look;
    }

    /// <summary>A donation's listed items have no bar in the original, but the wheel moves them.</summary>
    public bool BarShown(int bar) => bar switch
    {
        ItemBar => Kind == BreakKind.Dismantle && BagShown,
        ResultBar => Kind == BreakKind.Dismantle && !BagShown,
        _ => Kind == BreakKind.Dismantle,
    };

    /// <summary>The slot an item stands in, by the controller's names; null for what is no slot or an empty row.</summary>
    public string BindingOf(BreakHit h) => h.Part switch
    {
        BreakPart.Item => (uint)h.Index < (uint)Slots.Count ? Slots[h.Index] : null,
        BreakPart.Result => (uint)h.Index < (uint)Result.Count ? Result[h.Index].Binding : null,
        BreakPart.Preview => (uint)h.Index < (uint)Preview.Count ? Preview[h.Index].Binding : null,
        _ => null,
    };

    /// <summary>The slot's corner.</summary>
    public (double X, double Y) PlaceOf(BreakHit h)
    {
        var box = BoxOf(h.Part);
        return h.Part switch
        {
            BreakPart.Item => (box.X + h.Index % Columns * SlotStep, box.Y + (h.Index / Columns - scrolls[ItemBar].First) * SlotStep),
            BreakPart.Result => (box.X, box.Y + (h.Index - scrolls[ResultBar].First) * RowStep),
            BreakPart.Preview => (box.X, box.Y + (h.Index - scrolls[PreviewBar].First) * RowStep),
            _ => (box.X, box.Y),
        };
    }

    // ---- the two choices

    /// <summary>The choice whose list is open.</summary>
    public BreakPart Open { get; private set; }
    public IReadOnlyList<BreakChoice> OpenChoices => Open == BreakPart.Type ? Types : Open == BreakPart.Rank ? Ranks : [];
    public int OpenChosen => Open == BreakPart.Type ? Type : Rank;
    public Rect ListBox => BoxOf(Open) is var b ? new(b.X, b.Bottom, b.Width, OpenChoices.Count * ChoiceRow + 2) : default;

    void OpenList(BreakPart of)
    {
        if (of == Open) return;
        Open = of;
        Mark(BreakDirty.Choices);
        Moved();
    }

    public bool StepBack()
    {
        if (Open == BreakPart.None) return false;
        OpenList(BreakPart.None);
        return true;
    }

    // ---- the mouse

    public BreakHit HitTest(double x, double y)
    {
        if (Open != BreakPart.None && ListBox is var list && list.Has(x, y)) return new(BreakPart.Choice, Math.Clamp((int)((y - list.Y - 1) / ChoiceRow), 0, OpenChoices.Count - 1));
        if (!new Rect(0, 0, Width, Height).Has(x, y)) return default;
        if (CloseBox.Has(x, y)) return new(BreakPart.Close);
        if (y < BarHeight) return new(BreakPart.DragBar);
        if (BoxOf(BreakPart.Info).Has(x, y)) return new(BreakPart.Info);
        if (ButtonShown && BoxOf(BreakPart.Submit).Has(x, y)) return new(BreakPart.Submit);
        for (int i = 0; i < Bars; i++)
        {
            if (!BarShown(i)) continue;
            switch (scrolls[i].PartAt(x, y))
            {
                case ScrollPart.Up: return new(BreakPart.BarUp, i);
                case ScrollPart.Down: return new(BreakPart.BarDown, i);
                case ScrollPart.Thumb: return new(BreakPart.BarThumb, i);
                case ScrollPart.Track: return new(BreakPart.BarTrack, i);
            }
        }
        if (BoxOf(BreakPart.Item) is var bag && bag.Has(x, y))
        {
            if (!BagShown) return RowAt(BreakPart.Result, x, y);
            x -= bag.X;
            y -= bag.Y;
            if (x % SlotStep >= SlotSize || y % SlotStep >= SlotSize) return new(BreakPart.Body);
            int i = (scrolls[ItemBar].First + (int)(y / SlotStep)) * Columns + (int)(x / SlotStep);
            return i < Slots.Count ? new(BreakPart.Item, i) : new(BreakPart.Body);
        }
        if (Kind == BreakKind.Donation) return new(BreakPart.Body);
        if (TypeBox.Has(x, y)) return new(BreakPart.Type);
        if (RankBox.Has(x, y)) return new(BreakPart.Rank);
        if (ManyBox.Has(x, y)) return new(BreakPart.Many);
        return RowAt(BreakPart.Preview, x, y);
    }

    /// <summary>Only a row's slot is a place; its text is the ground.</summary>
    BreakHit RowAt(BreakPart part, double x, double y)
    {
        var box = BoxOf(part);
        if (!(box with { Width = SlotSize }).Has(x, y) || (y - box.Y) % RowStep >= SlotSize) return new(BreakPart.Body);
        int i = scrolls[part == BreakPart.Result ? ResultBar : PreviewBar].First + (int)((y - box.Y) / RowStep);
        return i < (part == BreakPart.Result ? Result : Preview).Count ? new(part, i) : new(BreakPart.Body);
    }

    public bool Enabled(BreakHit h) => h.Part switch
    {
        BreakPart.BarUp => scrolls[h.Index].First > 0,
        BreakPart.BarDown => scrolls[h.Index].First < scrolls[h.Index].Last,
        BreakPart.Submit => ButtonOn,
        BreakPart.Many => CanChange,
        _ => true,
    };

    static readonly PressSounds PartSounds = PressSounds.Of(
        (BreakPart.None, "no part"), (BreakPart.Body, "the window's picture"), (BreakPart.DragBar, "the title bar"), (BreakPart.Info, "a mark that only explains"),
        (BreakPart.Item, "an item slot; its item sounds by itself"), (BreakPart.Result, "a slot that only shows"), (BreakPart.Preview, "a slot that only shows"),
        (BreakPart.BarTrack, "a scroll bar's track"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y) is var h && Enabled(h) ? PartSounds[(int)h.Part] : null;

    protected override void Moved() { if (hover.Part != BreakPart.None) SetHover(HitTest(mouseX, mouseY)); }

    static BreakDirty PartDirty(BreakHit h) => h.Part switch
    {
        BreakPart.Item or BreakPart.Result or BreakPart.Preview => BreakDirty.Light,
        BreakPart.BarUp or BreakPart.BarDown or BreakPart.BarThumb => h.Index == PreviewBar ? BreakDirty.PreviewBar : BreakDirty.ItemBar,
        BreakPart.Submit or BreakPart.Many => BreakDirty.Buttons,
        BreakPart.Type or BreakPart.Rank or BreakPart.Choice => BreakDirty.Choices,
        BreakPart.Close or BreakPart.Info => BreakDirty.Head,
        _ => BreakDirty.None,
    };

    void SetHover(BreakHit to)
    {
        if (to == hover) return;
        var from = hover;
        hover = to;
        if (from == pressed) strayed = true;
        MarkParts(from, to);
        Hovered?.Invoke(from, to);
    }

    void SetPressed(BreakHit to)
    {
        if (to == pressed) return;
        MarkParts(pressed, to);
        (pressed, strayed) = (to, false);
    }

    void MarkParts(BreakHit a, BreakHit b)
    {
        if ((PartDirty(a) | PartDirty(b)) is not BreakDirty.None and var what) Mark(what);
    }

    ListScroll Dragged => Array.Find(scrolls, static s => s.Dragging);

    public void MouseMove(double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        if (Dragged is { } scroll) { scroll.Drag(y); return; }
        if (pressedItem != 0 && Math.Max(Math.Abs(x - pressX), Math.Abs(y - pressY)) >= BagWindow.DragDistance)
        {
            string binding = BindingOf(pressed);
            long item = pressedItem;
            pressedItem = 0;
            SetPressed(default);
            if (binding != null && CanChange && ItemAt(binding) == item && Read(binding, dragLook) is { Empty: false, NoDrag: false }) SlotDrag?.Invoke(binding);
        }
        SetHover(HitTest(x, y));
    }

    void LetGo()
    {
        foreach (var s in scrolls) s.Release();
        SetPressed(default);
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

    public void PressedOutside() => OpenList(BreakPart.None);

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        (pressX, pressY) = (x, y);
        if (Open != BreakPart.None && hover.Part != BreakPart.Choice && hover.Part != Open)
        {
            // the press beside an open list only closes it; the title bar still moves the window
            var beside = hover.Part;
            OpenList(BreakPart.None);
            if (beside is not (BreakPart.DragBar or BreakPart.Type or BreakPart.Rank)) return;
        }
        SetPressed(hover);
        pressedItem = hover.Part == BreakPart.Item ? ItemAt(BindingOf(hover)) : 0;
        switch (hover.Part)
        {
            case BreakPart.DragBar: barTaken = true; WindowDrag?.Invoke(); break;
            case BreakPart.BarUp or BreakPart.BarDown or BreakPart.BarThumb or BreakPart.BarTrack:
                var scroll = scrolls[hover.Index];
                scroll.Press(scroll.PartAt(x, y), y);
                Wake();
                break;
        }
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var (from, held, item) = (pressed, hover, pressedItem);
        LetGo();
        MouseMove(x, y);
        if (from.Part != BreakPart.None && hover == held && hover != from && hover.Part != BreakPart.None) Hovered?.Invoke(hover, hover);
        if (from.Part == BreakPart.None || hover != from || !Enabled(from)) return;
        if (from.Part == BreakPart.Item)
        {
            // another item came into the slot between press and release
            if (shift && item != 0 && ItemAt(BindingOf(from)) == item) SlotLinked?.Invoke(BindingOf(from));
            return;
        }
        Click(from);
    }

    internal void Click(BreakHit h)
    {
        switch (h.Part)
        {
            case BreakPart.Close: CloseAsked?.Invoke(); break;
            case BreakPart.Type or BreakPart.Rank: OpenList(Open == h.Part ? BreakPart.None : h.Part); break;
            case BreakPart.Choice:
                bool type = Open == BreakPart.Type;
                OpenList(BreakPart.None);
                if (type) PickType(h.Index); else PickRank(h.Index);
                break;
            case BreakPart.Many: PressMany(); break;
            case BreakPart.Submit: Press(); break;
        }
    }

    public void RightDown(double x, double y)
    {
        MouseMove(x, y);
        rightPressed = hover;
        pressedRight = hover.Part == BreakPart.Item ? ItemAt(BindingOf(hover)) : 0;
    }
    long pressedRight;

    /// <summary>The right button takes a listed item out.</summary>
    public void RightUp(double x, double y)
    {
        var from = rightPressed;
        rightPressed = default;
        if (from.Part != BreakPart.Item || HitTest(x, y) != from || !CanChange) return;
        string binding = BindingOf(from);
        if (pressedRight != 0 && ItemAt(binding) == pressedRight) SlotUsed?.Invoke(binding);
    }

    public bool Wheel(double x, double y, int steps)
    {
        if (Open != BreakPart.None) return true;
        int bar = BoxOf(BreakPart.Item) is var bag && (bag with { Width = 354 }).Has(x, y) ? BagShown ? ItemBar : ResultBar
            : Kind == BreakKind.Dismantle && (BoxOf(BreakPart.Preview) with { Width = 358 }).Has(x, y) ? PreviewBar : -1;
        if (bar < 0) return HitTest(x, y).Part != BreakPart.None;
        scrolls[bar].Wheel(steps);
        MouseMove(x, y);
        return true;
    }

    public void Advance(double dt)
    {
        Step(dt);
        foreach (var s in scrolls) if (s.Repeating) s.Advance(dt, hover == pressed);
    }
}
