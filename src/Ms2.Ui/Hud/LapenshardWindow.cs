using Ms2.Ui.Items;
using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the lapenshard window under the mouse. The parts of the second list follow those of the first in the same order.</summary>
public enum LapenPart
{
    None, Body, Bar, Close, Tab,
    Item, ItemUp, ItemDown, ItemThumb, ItemTrack,
    Second, SecondUp, SecondDown, SecondThumb, SecondTrack,
    Worn, Take, Source, Next, Line, Result, Submit,
}

/// <summary>A part and which one of its kind (the item, the tab, the slot or the material).</summary>
public readonly record struct LapenHit(LapenPart Part, int Index = 0)
{
    public static readonly LapenHit None = new(LapenPart.None);
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(LapenHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 16 ^ Index;
}

/// <summary>
/// The lapenshard window: its places, the scroll bars of its lists and what the mouse does. The places are where the original pages
/// stand at rest; between the rests the pictures move, the places do not.
/// </summary>
public sealed class LapenshardWindow : LapenshardWindowState, IDrawnWindow
{
    public const double Width = 930, Height = 648, BarHeight = 54;
    /// <summary>What the original centres its window by: its movie is higher than the picture of it.</summary>
    public const double High = 657;
    public override (double Width, double Height) CentredSize => (Width, High);
    public const double CloseX = 890, CloseY = 16, CloseWidth = 26, CloseHeight = 27;
    public const double TabX = 12, TabY = 63, TabStep = 120, TabWidth = 119, TabHeight = 31;
    public const double SlotSize = 60, SlotStep = 63;
    public const int Columns = 4;
    /// <summary>The lists: the tall one of the equip page, or the fusion page's two.</summary>
    public const double ListX = 627, TallY = 115, FirstY = 122, SecondY = 424.4, ScrollX = 880, ScrollWidth = 25, ArrowHeight = 25;
    public const int TallRows = 8, FirstRows = 4, SecondRows = 3;
    /// <summary>The first of the six slots, two under one another in each colour, and what they are made of. The blue ones' upper plate
    /// stands three units higher in the original.</summary>
    public const double WornX = 98, WornY = 166, WornStepX = 178, WornStepY = 164.1, WornWidth = 86, WornHeight = 136, WornIconX = 13, WornIconY = 20,
        TakeX = 66, TakeY = 3, TakeWidth = 22, TakeHeight = 23;
    /// <summary>The lapenshard put in stands over what it becomes; the materials are beside them in one row.</summary>
    public const double SourceX = 290.4, SourceY = 135.3, NextY = 395.1, BoardSlot = 55.8, LinesMiddle = 317.9, LineStep = 84, LinesY = 226.1;
    public const double ResultX = 289.9, ResultY = 301;
    public const double ButtonX = 234, ButtonY = 558.1, ButtonWidth = 168, ButtonHeight = 54;

    readonly ListScroll[] scrolls = { new(), new() };
    /// <summary>The mouse went from one part to another; the same part twice when what it shows changed.</summary>
    public Action<LapenHit, LapenHit> Hovered;
    /// <summary>A slot was filled again.</summary>
    public Action Filled;
    /// <summary>A lapenshard is dragged out of its slot.</summary>
    public Action<string> SlotDrag;
    public Action WindowDrag, WindowDrop, CloseAsked;
    /// <summary>The item in a slot, 0 for none.</summary>
    public Func<string, long> ItemAt = static _ => 0;
    /// <summary>Adds what a slot's looks are made of; false leaves the slot empty.</summary>
    public Func<string, List<(string, object)>, bool> SlotMembers;
    public Action Changed { get; set; }

    LapenHit hover, pressed, rightPressed;
    bool strayed, barTaken;
    double pressX, pressY, mouseX, mouseY = -1;
    long pressedItem, rightItem;
    LapenDirty dirty = LapenDirty.All;
    readonly List<(string, object)> members = new(48);
    readonly BagSlotLook dragLook = new();

    public LapenshardWindow(ILapenshardController owner) : base(owner)
    {
        for (int i = 0; i < MostLists; i++) scrolls[i].Moved = () => Mark(LapenDirty.Lists | LapenDirty.Bars);
        PlaceLists();
    }

    public ListScroll Scroll(int list) => scrolls[list];
    public LapenHit Hover => hover;
    public bool Down(LapenHit h) => pressed == h && hover == h;
    public bool Pressing => pressed.Part != LapenPart.None;
    public bool TooltipWaits => Pressing && !(strayed && hover == pressed);
    public bool Counting => Runs || scrolls[0].Repeating || scrolls[1].Repeating;

    // ---- drawing again

    protected override void Mark(LapenDirty what)
    {
        bool first = !Dirty;
        dirty |= what;
        if (first && Dirty) Changed?.Invoke();
    }

    public bool Dirty => dirty != LapenDirty.None;
    public LapenDirty TakeDirty() { var was = dirty; dirty = LapenDirty.None; return was; }
    public void MarkAll() => Mark(LapenDirty.All);
    public override void Wake() => Changed?.Invoke();

    // ---- the lists and the slots

    public double ListY(int list) => list == 1 ? SecondY : Tab == Fusion ? FirstY : TallY;
    public int ShownRows(int list) => list == 1 ? SecondRows : Tab == Fusion ? FirstRows : TallRows;
    public int ShownSlots(int list) => Columns * ShownRows(list);
    /// <summary>The scroll bars stand there with the fusion page's lists even when these are empty.</summary>
    public bool HasList(int list) => list == 0 || Tab == Fusion;

    void PlaceLists()
    {
        for (int i = 0; i < MostLists; i++) scrolls[i].Place(ScrollX, ListY(i), ScrollWidth, ArrowHeight, ShownRows(i) * SlotStep - (SlotStep - SlotSize) - 2 * ArrowHeight);
    }

    protected override void ListsRead(bool page)
    {
        if (page) MouseGone();
        PlaceLists();                                    // the equip page's list is longer
        for (int i = 0; i < MostLists; i++)
        {
            scrolls[i].SetRows(((ListShown(i) ? List(i).Count : 0) + Columns - 1) / Columns, ShownRows(i));
            if (page) scrolls[i].MoveTo(0);
        }
        Filled?.Invoke();
        if (hover.Part is LapenPart.Item or LapenPart.Second or LapenPart.Worn) Hovered?.Invoke(hover, hover);
    }

    protected override void SlotFilled(string binding)
    {
        bool bag = false;
        for (int i = 0; i < MostLists && !bag; i++) bag = List(i).Bag is { } name && binding.Length > name.Length && binding[name.Length] == '.' && binding.StartsWith(name, StringComparison.Ordinal);
        Mark(bag ? LapenDirty.Lists : Tab == Equip ? LapenDirty.Worn : LapenDirty.Info);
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

    /// <summary>The number of the item in a drawn slot, counted from the first row in view.</summary>
    public int IndexOf(int list, int shown) => scrolls[list].First * Columns + shown;
    public (double X, double Y) SlotPlace(int list, int shown) => (ListX + shown % Columns * SlotStep, ListY(list) + shown / Columns * SlotStep);

    /// <summary>The slot an item stands in, by the controller's names; null for what is no slot.</summary>
    public string BindingOf(LapenHit h) => h.Part switch
    {
        LapenPart.Item => BindingOf(List(0), h.Index),
        LapenPart.Second => BindingOf(List(1), h.Index),
        LapenPart.Worn => WornBinding(h.Index),
        LapenPart.Source => Board.Binding,
        LapenPart.Result => ResultBinding,
        LapenPart.Next => Board.NextBinding,
        LapenPart.Line => LineBinding(h.Index),
        _ => null,
    };

    /// <summary>The corner of one of the six slots' plates.</summary>
    public static (double X, double Y) WornPlace(int index) =>
        (WornX + index / 2 * WornStepX, WornY + index % 2 * WornStepY - (index == 2 ? 3 : 0));

    /// <summary>The materials stand in the middle of their row, however many there are.</summary>
    public static (double X, double Y) LinePlace(LapenshardWindowState w, int index) =>
        (LinesMiddle - SlotSize / 2 + LineStep * (index - (w.Lines - 1) / 2.0), LinesY);

    public (double X, double Y) PlaceOf(LapenHit h)
    {
        switch (h.Part)
        {
            case LapenPart.Item: return SlotPlace(0, h.Index - scrolls[0].First * Columns);
            case LapenPart.Second: return SlotPlace(1, h.Index - scrolls[1].First * Columns);
            case LapenPart.Worn: var (wx, wy) = WornPlace(h.Index); return (wx + WornIconX, wy + WornIconY);
            case LapenPart.Take: var (tx, ty) = WornPlace(h.Index); return (tx + TakeX, ty + TakeY);
            case LapenPart.Next: return (SourceX, NextY);
            case LapenPart.Line: return LinePlace(this, h.Index);
            case LapenPart.Result: return (ResultX, ResultY);
            case LapenPart.Tab: return (TabX + h.Index * TabStep, TabY);
            default: return (SourceX, SourceY);
        }
    }

    public static double SizeOf(LapenHit h) => h.Part is LapenPart.Source or LapenPart.Next ? BoardSlot : SlotSize;

    // ---- the mouse

    static bool In(double x, double y, double left, double top, double width, double height) =>
        x >= left && y >= top && x < left + width && y < top + height;

    bool Over(LapenHit slot, double x, double y) => PlaceOf(slot) is var (left, top) && In(x, y, left, top, SizeOf(slot), SizeOf(slot));
    bool InList(int list, double x, double y) => HasList(list) && In(x, y, ListX, ListY(list), ScrollX + ScrollWidth - ListX, ShownRows(list) * SlotStep);

    public LapenHit HitTest(double x, double y)
    {
        if (!In(x, y, 0, 0, Width, Height)) return LapenHit.None;
        if (In(x, y, CloseX, CloseY, CloseWidth, CloseHeight)) return new(LapenPart.Close);
        if (y < BarHeight) return new(LapenPart.Bar);
        if (y >= TabY && y < TabY + TabHeight && x >= TabX && (int)((x - TabX) / TabStep) is var t && t < Pages) return new(LapenPart.Tab, t);
        for (int i = 0; i < MostLists; i++) if (InList(i, x, y)) return InBag(i, x, y);
        if (Tab == Equip)
        {
            for (int i = 0; i < WornSlots; i++)
            {
                if (IsWorn(i) && PlaceOf(new(LapenPart.Take, i)) is var (left, top) && In(x, y, left, top, TakeWidth, TakeHeight)) return new(LapenPart.Take, i);
                if (WornPlace(i) is var (px, py) && In(x, y, px, py, WornWidth, WornHeight)) return new(LapenPart.Worn, i);
            }
            return new(LapenPart.Body);
        }
        if (ButtonShown && In(x, y, ButtonX, ButtonY, ButtonWidth, ButtonHeight)) return new(LapenPart.Submit);
        if (IsResult) return Over(new(LapenPart.Result), x, y) ? new(LapenPart.Result) : new(LapenPart.Body);
        if (Board.Moment == LapenMoment.Start) return new(LapenPart.Body);
        if (Over(new(LapenPart.Source), x, y)) return new(LapenPart.Source);
        if (NextShown && Over(new(LapenPart.Next), x, y)) return new(LapenPart.Next);
        for (int i = 0; i < Lines; i++) if (Over(new(LapenPart.Line, i), x, y)) return new(LapenPart.Line, i);
        return new(LapenPart.Body);
    }

    /// <summary>A part of a list, by the first list's name for it.</summary>
    static LapenPart PartOf(int list, LapenPart first) => first + list * (LapenPart.Second - LapenPart.Item);
    static int ListOf(LapenPart p) => p is >= LapenPart.Second and <= LapenPart.SecondTrack ? 1 : p is >= LapenPart.Item and <= LapenPart.ItemTrack ? 0 : -1;
    static LapenPart InFirst(LapenPart p) => ListOf(p) == 1 ? p - (LapenPart.Second - LapenPart.Item) : p;

    LapenHit InBag(int list, double x, double y)
    {
        switch (scrolls[list].PartAt(x, y))
        {
            case ScrollPart.Up: return new(PartOf(list, LapenPart.ItemUp));
            case ScrollPart.Down: return new(PartOf(list, LapenPart.ItemDown));
            case ScrollPart.Thumb: return new(PartOf(list, LapenPart.ItemThumb));
            case ScrollPart.Track: return new(PartOf(list, LapenPart.ItemTrack));
        }
        x -= ListX;
        y -= ListY(list);
        if (!ListShown(list) || x % SlotStep >= SlotSize || y % SlotStep >= SlotSize) return new(LapenPart.Body);
        int column = (int)(x / SlotStep), row = (int)(y / SlotStep), i = IndexOf(list, row * Columns + column);
        return column < Columns && row < ShownRows(list) && i < List(list).Count ? new(PartOf(list, LapenPart.Item), i) : new(LapenPart.Body);
    }

    public bool Enabled(LapenHit h) => InFirst(h.Part) switch
    {
        LapenPart.ItemUp => scrolls[ListOf(h.Part)].First > 0,
        LapenPart.ItemDown => scrolls[ListOf(h.Part)] is var s && s.First < s.Last,
        LapenPart.Submit => ButtonOn,
        LapenPart.Take => LooksFree,
        _ => true,
    };

    static readonly PressSounds PartSounds = PressSounds.Of(
        (LapenPart.None, "no part"), (LapenPart.Body, "the window's picture"), (LapenPart.Bar, "the title bar"),
        (LapenPart.Item, "an item slot; its item sounds by itself"), (LapenPart.Second, "an item slot; its item sounds by itself"),
        (LapenPart.ItemTrack, "a scroll bar's track"), (LapenPart.SecondTrack, "a scroll bar's track"),
        (LapenPart.Worn, "an item slot; its item sounds by itself"), (LapenPart.Source, "a slot that only shows"), (LapenPart.Next, "a slot that only shows"),
        (LapenPart.Line, "a slot that only shows"), (LapenPart.Result, "a slot that only shows"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y) is var h && Enabled(h) ? PartSounds[(int)h.Part] : null;

    protected override void Moved() { if (hover.Part != LapenPart.None) SetHover(HitTest(mouseX, mouseY)); }

    static LapenDirty PartDirty(LapenPart p) => InFirst(p) switch
    {
        LapenPart.Item or LapenPart.Source or LapenPart.Next or LapenPart.Line or LapenPart.Result => LapenDirty.Light,
        LapenPart.ItemUp or LapenPart.ItemDown or LapenPart.ItemThumb => LapenDirty.Bars,
        LapenPart.Tab or LapenPart.Close => LapenDirty.Tabs,
        LapenPart.Submit => LapenDirty.Button,
        LapenPart.Worn or LapenPart.Take => LapenDirty.Worn,
        _ => LapenDirty.None,
    };

    void SetHover(LapenHit to)
    {
        if (to == hover) return;
        var from = hover;
        hover = to;
        if (from == pressed) strayed = true;
        MarkParts(from, to);
        Hovered?.Invoke(from, to);
    }

    void SetPressed(LapenHit to)
    {
        if (to == pressed) return;
        MarkParts(pressed, to);
        (pressed, strayed) = (to, false);
    }

    void MarkParts(LapenHit a, LapenHit b)
    {
        if ((PartDirty(a.Part) | PartDirty(b.Part)) is not LapenDirty.None and var what) Mark(what);
    }

    public void MouseMove(double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        foreach (var s in scrolls) if (s.Dragging) { s.Drag(y); return; }
        if (pressedItem != 0 && Math.Max(Math.Abs(x - pressX), Math.Abs(y - pressY)) >= BagWindow.DragDistance)
        {
            string binding = BindingOf(pressed);
            long item = pressedItem;
            pressedItem = 0;
            SetPressed(LapenHit.None);
            if (binding != null && ItemAt(binding) == item && Read(binding, dragLook) is { Empty: false, NoDrag: false }) SlotDrag?.Invoke(binding);
        }
        SetHover(HitTest(x, y));
    }

    void Release() { foreach (var s in scrolls) s.Release(); }

    void DropBar() { if (!barTaken) return; barTaken = false; WindowDrop?.Invoke(); }

    public void MouseGone()
    {
        DropBar();
        Release();
        SetHover(LapenHit.None);
        SetPressed(LapenHit.None);
        rightPressed = LapenHit.None;
        pressedItem = 0;
    }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        (pressX, pressY) = (x, y);
        SetPressed(hover);
        pressedItem = BindingOf(hover) is { } binding ? ItemAt(binding) : 0;
        if (hover.Part == LapenPart.Bar) { barTaken = true; WindowDrag?.Invoke(); }
        if (ListOf(hover.Part) is >= 0 and var list && scrolls[list] is var s && s.PartAt(x, y) is not ScrollPart.None and var part)
        {
            s.Press(part, y);
            Wake();
            if (part == ScrollPart.Track) Moved();
        }
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var (from, held, item) = (pressed, hover, pressedItem);
        DropBar();
        Release();
        MouseMove(x, y);
        bool dropped = from.Part != LapenPart.None && pressed != from;
        SetPressed(LapenHit.None);
        pressedItem = 0;
        if (from.Part != LapenPart.None && hover == held && hover != from && hover.Part != LapenPart.None) Hovered?.Invoke(hover, hover);
        if (dropped || from.Part == LapenPart.None || hover != from) return;
        // another item came into the slot between press and release
        if (from.Part is LapenPart.Item or LapenPart.Second && (item == 0 || ItemAt(BindingOf(from)) != item)) return;
        Click(from);
    }

    internal void Click(LapenHit h)
    {
        if (!Enabled(h)) return;
        switch (h.Part)
        {
            case LapenPart.Item or LapenPart.Second: if (BindingOf(h) is { } binding) ChooseItem(ListOf(h.Part), ItemAt(binding)); break;
            case LapenPart.Submit: Press(); break;
            case LapenPart.Take: TakeOff(h.Index); break;
            case LapenPart.Tab: ChooseTab(h.Index); break;
            case LapenPart.Close: CloseAsked?.Invoke(); break;
        }
    }

    /// <summary>What the right mouse button does on the equip page: it puts a lapenshard of the bag on, and the skill of a worn one on a
    /// quick slot.</summary>
    internal void Use(LapenHit h)
    {
        if (Tab != Equip || BindingOf(h) is not { } binding) return;
        if (h.Part == LapenPart.Item) PutOn(ItemAt(binding)); else if (h.Part == LapenPart.Worn) UseWorn(h.Index);
    }

    public void RightDown(double x, double y)
    {
        rightPressed = HitTest(x, y);
        rightItem = BindingOf(rightPressed) is { } binding ? ItemAt(binding) : 0;
    }

    public void RightUp(double x, double y)
    {
        var (from, item) = (rightPressed, rightItem);
        (rightPressed, rightItem) = (LapenHit.None, 0);
        if (item != 0 && HitTest(x, y) == from && ItemAt(BindingOf(from)) == item) Use(from);
    }

    public void PressedOutside() { }

    public bool Wheel(double x, double y, int steps)
    {
        for (int i = 0; i < MostLists; i++)
        {
            if (!InList(i, x, y)) continue;
            scrolls[i].Wheel(steps);
            MouseMove(x, y);
            return true;
        }
        return HitTest(x, y).Part != LapenPart.None;
    }

    public void Advance(double dt)
    {
        Step(dt);
        foreach (var s in scrolls) if (s.Repeating) s.Advance(dt, hover == pressed);
    }

    // ---- the places for the pad's focus

    /// <summary>The close button and the tabs, the six slots and their crosses, the items, and the button while it is there.</summary>
    internal void PadPlaces(PadParts into)
    {
        into.Begin();
        into.Add(LapenPart.Close, 0, CloseX, CloseY, CloseWidth, CloseHeight);
        into.Begin();
        for (int i = 0; i < Pages; i++) into.Add(LapenPart.Tab, i, TabX + i * TabStep, TabY, TabWidth, TabHeight);
        for (int list = 0; list < MostLists; list++)
        {
            if (!ListShown(list)) continue;
            var scroll = scrolls[list];
            into.Begin(scroll.First > 0, scroll.First < scroll.Last);
            for (int i = 0; i < ShownSlots(list) && IndexOf(list, i) < List(list).Count; i++)
            {
                var (x, y) = SlotPlace(list, i);
                into.Add(PartOf(list, LapenPart.Item), IndexOf(list, i), x, y, SlotSize, SlotSize);
            }
        }
        into.Begin();
        if (Tab == Equip)
            for (int i = 0; i < WornSlots; i++)
                if (PlaceOf(new(LapenPart.Worn, i)) is var (x, y)) into.Add(LapenPart.Worn, i, x, y, SlotSize, SlotSize);
        into.Begin();
        if (ButtonShown) into.Add(LapenPart.Submit, 0, ButtonX, ButtonY, ButtonWidth, ButtonHeight);
    }

    /// <summary>A part looks as under the mouse.</summary>
    internal void Light(LapenHit on, double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        SetHover(on);
    }

    /// <summary>The list of the part scrolls; the pad's rows count within the area the focus is in.</summary>
    internal bool ScrollBy(LapenPart part, int rows) =>
        ListOf(part) is >= 0 and var list && scrolls[list].MoveTo(scrolls[list].First + rows);

    internal bool StepTab(int by)
    {
        ChooseTab(((Tab + by) % Pages + Pages) % Pages);
        return true;
    }
}
