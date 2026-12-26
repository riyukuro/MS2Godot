using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the limit break and the transfer window under the mouse.</summary>
public enum BoardPart { None, Body, Item, ItemUp, ItemDown, ItemThumb, ItemTrack, Chosen, Result, Line, Submit }

/// <summary>A part and which one of its kind (the item, the material or the item that comes out).</summary>
public readonly record struct BoardHit(BoardPart Part, int Index = 0)
{
    public static readonly BoardHit None = new(BoardPart.None);
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(BoardHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 16 ^ Index;
}

/// <summary>
/// The limit break and the transfer window beside the talk: their places, the list's scroll bar and what the mouse does. Both have one
/// picture, one list and one board, whose slots stand where the original boards' frames bring them at rest.
/// </summary>
public sealed partial class BoardWindow : BoardWindowState, IDrawnWindow
{
    public const double Width = 1043, Height = 641;
    /// <summary>The board's corner in the window; its clip is larger and runs out over it on every side.</summary>
    public const double BoardX = 113, BoardY = 205;
    public const double ButtonX = 258, ButtonY = 550, ButtonWidth = 168, ButtonHeight = 54;
    public const int Columns = 5, ShownRows = 7, ShownSlots = Columns * ShownRows, MostMaterials = 5, MostOutputs = 2;
    public const double SlotSize = 60, SlotStep = 63, BagX = 620, BagY = 151;
    public const double ScrollX = 936, ScrollWidth = 25, ArrowHeight = 25, TrackHeight = 388;
    /// <summary>The slots on the board: the item's, the one of what it becomes before and after, and the row under it.</summary>
    public const double ChosenX = BoardX + 199.5, ChosenY = BoardY - 66, ResultY = BoardY + 223, DoneY = BoardY + 19;
    /// <summary>The middle of the material row, and how far apart five of them stand (a movie made for four has them wider).</summary>
    public const double MaterialsMiddle = BoardX + 232, MaterialY = BoardY + 100, MaterialStep = 102;
    public const double OutputsMiddle = BoardX + 229, OutputY = BoardY + 202, OutputDoneY = BoardY + 16, OutputStep = 130;
    /// <summary>What the board fills of the window when its result stands, without the button.</summary>
    public const double PanelX = 96, PanelY = 107, PanelWidth = 492, PanelHeight = 438;
    const double PanelRight = 588, BagsRight = ScrollX + ScrollWidth;

    public readonly ListScroll ItemScroll = new();
    /// <summary>The mouse went from one part to another; the same part twice when what it shows changed.</summary>
    public Action<BoardHit, BoardHit> Hovered;
    /// <summary>A slot was filled again.</summary>
    public Action Filled;
    /// <summary>A bag item is dragged out of its slot.</summary>
    public Action<string> SlotDrag;
    /// <summary>The item in a slot, 0 for none.</summary>
    public Func<string, long> ItemAt = static _ => 0;
    /// <summary>Adds what a slot's looks are made of; false leaves the slot empty.</summary>
    public Func<string, List<(string, object)>, bool> SlotMembers;
    public Action Changed { get; set; }

    BoardHit hover, pressed;
    bool strayed;
    double pressX, pressY, mouseX, mouseY = -1;
    long pressedItem;
    BoardDirty dirty = BoardDirty.All;
    readonly List<(string, object)> members = new(48);
    readonly BagSlotLook dragLook = new();

    /// <summary>How far apart the movie has the slots under the item, and for how many it does.</summary>
    public (double Step, int Holds) Row;

    public BoardWindow(BoardKind kind) : base(kind)
    {
        Row = kind == BoardKind.Transfer ? (OutputStep, MostOutputs) : (MaterialStep, MostMaterials);
        ItemScroll.Place(ScrollX, BagY, ScrollWidth, ArrowHeight, TrackHeight);
        ItemScroll.Moved = () => Mark(BoardDirty.Items | BoardDirty.ItemBar);
    }

    public BoardHit Hover => hover;
    public bool Down(BoardHit h) => pressed == h && hover == h;
    public bool Pressing => pressed.Part != BoardPart.None;
    public bool TooltipWaits => Pressing && !(strayed && hover == pressed);
    public bool Counting => Runs || ItemScroll.Repeating;

    // ---- drawing again

    protected override void Mark(BoardDirty what)
    {
        bool first = !Dirty;
        dirty |= what;
        if (first && Dirty) Changed?.Invoke();
    }

    public bool Dirty => dirty != BoardDirty.None;
    public BoardDirty TakeDirty() { var was = dirty; dirty = BoardDirty.None; return was; }
    public void MarkAll() => Mark(BoardDirty.All);
    public override void Wake() => Changed?.Invoke();

    // ---- the list and the slots

    protected override void ListsChanged()
    {
        ItemScroll.SetRows((Items.Count + Columns - 1) / Columns, ShownRows);
        Filled?.Invoke();
        if (hover.Part == BoardPart.Item) Hovered?.Invoke(hover, hover);
    }

    protected override void SlotFilled(string binding)
    {
        bool bag = false;
        for (int i = 0; i < Items.Count && !bag; i++) bag = Items[i] == binding;
        Mark(bag ? BoardDirty.Items : BoardDirty.Values);
        Filled?.Invoke();
        if (BindingOf(hover) == binding) Hovered?.Invoke(hover, hover);
    }

    /// <summary>The look of a slot; null gives an empty one.</summary>
    public BagSlotLook Read(string binding, BagSlotLook look)
    {
        members.Clear();
        look.Read(binding != null && SlotMembers?.Invoke(binding, members) == true ? members : null);
        return look;
    }

    /// <summary>The bag item in a drawn slot, counted from the first row in view.</summary>
    public string ItemBinding(int shown) => At(ItemScroll.First * Columns + shown);
    string At(int i) => i >= 0 && i < Items.Count ? Items[i] : null;
    public static (double X, double Y) SlotPlace(int shown) => (BagX + shown % Columns * SlotStep, BagY + shown / Columns * SlotStep);

    /// <summary>How many slots stand in the row under the item.</summary>
    public int Lines => Shown == null ? 0 : Math.Min(Kind == BoardKind.Transfer ? MostOutputs : MostMaterials, Shown.Lines.Count);

    /// <summary>The limit break has no button until an item is chosen; the transfer shows it greyed.</summary>
    public bool ButtonShown => Kind == BoardKind.Transfer || Phase != BoardPhase.Empty;

    /// <summary>How far apart <paramref name="lines"/> slots stand; more than the movie has holders for move closer together.</summary>
    public static double StepOf((double Step, int Holds) row, int lines) => lines > row.Holds ? Math.Min(row.Step, MaterialStep) : row.Step;

    /// <summary>The slots under the item stand in the middle of their row, however many there are.</summary>
    public static double LineX(BoardKind kind, (double Step, int Holds) row, int lines, int index) =>
        (kind == BoardKind.Transfer ? OutputsMiddle : MaterialsMiddle) - SlotSize / 2 + StepOf(row, lines) * (index - (lines - 1) / 2.0);

    /// <summary>The slot an item stands in, by the controller's names; null for what is no slot or an empty one.</summary>
    public string BindingOf(BoardHit h) => h.Part switch
    {
        BoardPart.Item => At(h.Index),
        BoardPart.Chosen => Shown?.Binding,
        BoardPart.Result => Shown?.ResultBinding,
        BoardPart.Line => Shown is { } s && h.Index < s.Lines.Count ? s.Lines[h.Index].Binding : null,
        _ => null,
    };

    public (double X, double Y) PlaceOf(BoardHit h) => h.Part switch
    {
        BoardPart.Item => SlotPlace(h.Index - ItemScroll.First * Columns),
        BoardPart.Line when Kind == BoardKind.Transfer => (LineX(Kind, Row, Lines, h.Index), Phase == BoardPhase.Done ? OutputDoneY : OutputY),
        BoardPart.Line => (LineX(Kind, Row, Lines, h.Index), MaterialY),
        BoardPart.Result => (ChosenX, Phase == BoardPhase.Done ? DoneY : ResultY),
        _ => (ChosenX, ChosenY),
    };

    // ---- the mouse

    static bool In(double x, double y, double left, double top, double width, double height) =>
        x >= left && y >= top && x < left + width && y < top + height;

    bool Over(BoardHit slot, double x, double y) => PlaceOf(slot) is var (left, top) && In(x, y, left, top, SlotSize, SlotSize);

    public BoardHit HitTest(double x, double y)
    {
        if (In(x, y, BagX, BagY, BagsRight - BagX, ShownRows * SlotStep)) return InBag(x, y);
        if (ButtonShown && In(x, y, ButtonX, ButtonY, ButtonWidth, ButtonHeight)) return new(BoardPart.Submit);
        if (Phase == BoardPhase.Chosen && Over(new(BoardPart.Chosen), x, y)) return new(BoardPart.Chosen);
        if (Phase != BoardPhase.Empty)
        {
            if (Kind == BoardKind.LimitBreak && Over(new(BoardPart.Result), x, y)) return new(BoardPart.Result);
            // the materials of a limit break are gone once it is done, the items of a transfer stay
            if (Kind == BoardKind.Transfer || Phase == BoardPhase.Chosen)
                for (int i = 0; i < Lines; i++)
                    if (Over(new(BoardPart.Line, i), x, y)) return new(BoardPart.Line, i);
        }
        // the corners of the picture let the mouse through
        return In(x, y, 60, 60, PanelRight - 60, Height - 60) || In(x, y, PanelRight, 85, BagsRight + 20 - PanelRight, 530) ? new(BoardPart.Body) : BoardHit.None;
    }

    BoardHit InBag(double x, double y)
    {
        switch (ItemScroll.PartAt(x, y))
        {
            case ScrollPart.Up: return new(BoardPart.ItemUp);
            case ScrollPart.Down: return new(BoardPart.ItemDown);
            case ScrollPart.Thumb: return new(BoardPart.ItemThumb);
            case ScrollPart.Track: return new(BoardPart.ItemTrack);
        }
        x -= BagX;
        y -= BagY;
        if (x % SlotStep >= SlotSize || y % SlotStep >= SlotSize) return new(BoardPart.Body);
        int column = (int)(x / SlotStep), row = (int)(y / SlotStep), i = (ItemScroll.First + row) * Columns + column;
        return column < Columns && row < ShownRows && i < Items.Count ? new(BoardPart.Item, i) : new(BoardPart.Body);
    }

    public bool Enabled(BoardHit h) => h.Part switch
    {
        BoardPart.ItemUp => ItemScroll.First > 0,
        BoardPart.ItemDown => ItemScroll.First < ItemScroll.Last,
        BoardPart.Submit => ButtonOn,
        _ => true,
    };

    static readonly PressSounds PartSounds = PressSounds.Of(
        (BoardPart.None, "no part"), (BoardPart.Body, "the window's picture"), (BoardPart.Item, "an item slot; its item sounds by itself"),
        (BoardPart.ItemTrack, "a scroll bar's track"), (BoardPart.Chosen, "a slot that only shows"), (BoardPart.Result, "a slot that only shows"),
        (BoardPart.Line, "a slot that only shows"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y) is var h && Enabled(h) ? PartSounds[(int)h.Part] : null;

    protected override void Moved() { if (hover.Part != BoardPart.None) SetHover(HitTest(mouseX, mouseY)); }

    static BoardDirty PartDirty(BoardPart p) => p switch
    {
        BoardPart.Item or BoardPart.Chosen or BoardPart.Result or BoardPart.Line => BoardDirty.Light,
        BoardPart.ItemUp or BoardPart.ItemDown or BoardPart.ItemThumb => BoardDirty.ItemBar,
        BoardPart.Submit => BoardDirty.Button,
        _ => BoardDirty.None,
    };

    void SetHover(BoardHit to)
    {
        if (to == hover) return;
        var from = hover;
        hover = to;
        if (from == pressed) strayed = true;
        MarkParts(from, to);
        Hovered?.Invoke(from, to);
    }

    void SetPressed(BoardHit to)
    {
        if (to == pressed) return;
        MarkParts(pressed, to);
        (pressed, strayed) = (to, false);
    }

    void MarkParts(BoardHit a, BoardHit b)
    {
        if ((PartDirty(a.Part) | PartDirty(b.Part)) is not BoardDirty.None and var what) Mark(what);
    }

    public void MouseMove(double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        if (ItemScroll.Dragging) { ItemScroll.Drag(y); return; }
        if (pressedItem != 0 && Math.Max(Math.Abs(x - pressX), Math.Abs(y - pressY)) >= BagWindow.DragDistance)
        {
            string binding = BindingOf(pressed);
            long item = pressedItem;
            pressedItem = 0;
            SetPressed(BoardHit.None);
            if (binding != null && ItemAt(binding) == item && Read(binding, dragLook) is { Empty: false, NoDrag: false }) SlotDrag?.Invoke(binding);
        }
        SetHover(HitTest(x, y));
    }

    public void MouseGone()
    {
        ItemScroll.Release();
        SetHover(BoardHit.None);
        SetPressed(BoardHit.None);
        pressedItem = 0;
    }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        (pressX, pressY) = (x, y);
        SetPressed(hover);
        pressedItem = BindingOf(hover) is { } binding ? ItemAt(binding) : 0;
        if (ItemScroll.PartAt(x, y) is not ScrollPart.None and var part)
        {
            ItemScroll.Press(part, y);
            Wake();
            if (part == ScrollPart.Track) Moved();
        }
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var (from, held, item) = (pressed, hover, pressedItem);
        ItemScroll.Release();
        MouseMove(x, y);
        bool dropped = from.Part != BoardPart.None && pressed != from;
        SetPressed(BoardHit.None);
        pressedItem = 0;
        if (from.Part != BoardPart.None && hover == held && hover != from && hover.Part != BoardPart.None) Hovered?.Invoke(hover, hover);
        if (dropped || from.Part == BoardPart.None || hover != from) return;
        // another item came into the slot between press and release
        if (from.Part == BoardPart.Item && (item == 0 || ItemAt(BindingOf(from)) != item)) return;
        Click(from);
    }

    internal void Click(BoardHit h)
    {
        switch (h.Part)
        {
            case BoardPart.Item: if (BindingOf(h) is { } binding) ChooseItem(ItemAt(binding)); break;
            case BoardPart.Submit: Press(); break;
        }
    }

    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }
    public void PressedOutside() { }

    public bool Wheel(double x, double y, int steps)
    {
        if (!In(x, y, BagX, BagY, BagsRight - BagX, ShownRows * SlotStep)) return HitTest(x, y).Part != BoardPart.None;
        ItemScroll.Wheel(steps);
        MouseMove(x, y);
        return true;
    }

    public void Advance(double dt)
    {
        Step(dt);
        if (ItemScroll.Repeating) ItemScroll.Advance(dt, hover == pressed);
    }
}
