using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the socket window under the mouse. The parts of the second list follow those of the first in the same order.</summary>
public enum SocketPart
{
    None, Body, Bar, Close, Tab, Info,
    Item, ItemUp, ItemDown, ItemThumb, ItemTrack,
    Second, SecondUp, SecondDown, SecondThumb, SecondTrack,
    Chosen, Other, Equip, Line, Hole, Take, Submit,
}

/// <summary>A part and which one of its kind (the item, the tab, the material or the socket).</summary>
public readonly record struct SocketHit(SocketPart Part, int Index = 0)
{
    public static readonly SocketHit None = new(SocketPart.None);
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(SocketHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 16 ^ Index;
}

/// <summary>
/// The socket window: its places, the scroll bars of its lists and what the mouse does. The places are where the original pages stand
/// at rest; between the rests the pictures move, the places do not.
/// </summary>
public sealed partial class SocketWindow : SocketWindowState, IDrawnWindow
{
    /// <summary>The original centres by the reach of all its parts: the gem swap page, which only a client with that page has, reaches
    /// 69 units past the panel.</summary>
    public override (double Width, double Height) CentredSize =>
        (Width + (Owner.Swaps ? 69 : 0), Height);
    public const double Width = 702, Height = 673, BarHeight = 44;
    public const double CloseX = 665, CloseY = 10, CloseWidth = 26, CloseHeight = 27;
    public const double TabX = 10, TabY = 49, TabStep = 120, TabWidth = 119, TabHeight = 31;
    /// <summary>What a tab's tooltip stands beside: the original's tab reaches down behind the page.</summary>
    public const double TabTipWidth = 120, TabTipHeight = 41;
    public const double PageX = 14, PageY = 84;
    public const double ButtonX = 122, ButtonY = 597, ButtonWidth = 168, ButtonHeight = 54;
    public const double SlotSize = 60, SlotStep = 63;
    public const int Columns = 4;
    /// <summary>The lists: a tall one alone, or two of four rows, each with a title and an info button over it.</summary>
    public const double ListX = 408, TallY = 89, FirstY = 119, SecondY = 404, ScrollX = 660, ScrollWidth = 25, ArrowHeight = 25;
    public const int TallRows = 9, ShortRows = 4;
    public const double TitleX = 411, TitleUp = 23, TitleWidth = 244, TitleHeight = 28, InfoX = 662, InfoUp = 26, InfoSize = 22;
    /// <summary>The item in the middle of its half: while something is chosen for it, on the swap page, and alone.</summary>
    public const double ChosenX = 177, ChosenY = 127, SwapY = 133, AloneY = 184, SwapOtherY = 403, TransferOtherY = 464.9;
    /// <summary>The materials stand around this middle.</summary>
    public const double LinesMiddle = 206, LineStep = 84, LinesY = 248, UnlockLinesY = 363.9, TransferLineY = 245.9;
    public const double EquipX = 111, EquipY = 362.9, BesideEquipX = 227.1;
    /// <summary>The sockets of the equip page stand under one another, those of the swap page beside one another.</summary>
    public const double HoleX = 46, HoleY = 259, HoleStep = 74, SwapHoleX = 46.9, SwapHoleY = 246, SwapOtherHoleY = 516, SwapHoleStep = 90;
    /// <summary>The take-out button on a socket, from the socket's slot.</summary>
    public const double TakeX = 49, TakeY = -7, TakeWidth = 22, TakeHeight = 23;

    readonly ListScroll[] scrolls = { new(), new() };
    /// <summary>The mouse went from one part to another; the same part twice when what it shows changed.</summary>
    public Action<SocketHit, SocketHit> Hovered;
    /// <summary>A slot was filled again.</summary>
    public Action Filled;
    /// <summary>A bag item is dragged out of its slot.</summary>
    public Action<string> SlotDrag;
    public Action WindowDrag, WindowDrop, CloseAsked;
    /// <summary>The item in a slot, 0 for none.</summary>
    public Func<string, long> ItemAt = static _ => 0;
    /// <summary>Adds what a slot's looks are made of; false leaves the slot empty.</summary>
    public Func<string, List<(string, object)>, bool> SlotMembers;
    public Action Changed { get; set; }
    /// <summary>Where the movie has the slot of the next tier.</summary>
    public double UpgradeOtherY = 459;

    SocketHit hover, pressed;
    bool strayed, barTaken;
    double pressX, pressY, mouseX, mouseY = -1;
    long pressedItem;
    SocketDirty dirty = SocketDirty.All;
    readonly List<(string, object)> members = new(48);
    readonly BagSlotLook dragLook = new();

    public SocketWindow(ISocketController owner) : base(owner)
    {
        for (int i = 0; i < MostLists; i++) scrolls[i].Moved = () => Mark(SocketDirty.Lists | SocketDirty.Bars);
        PlaceLists();
    }

    public ListScroll Scroll(int list) => scrolls[list];
    public SocketHit Hover => hover;
    public bool Down(SocketHit h) => !strayed && pressed == h && hover == h;
    public bool Pressing => pressed.Part != SocketPart.None;
    public bool TooltipWaits => Pressing && !strayed && hover == pressed;
    public bool Counting => Runs || scrolls[0].Repeating || scrolls[1].Repeating;

    // ---- drawing again

    protected override void Mark(SocketDirty what)
    {
        bool first = !Dirty;
        dirty |= what;
        if (first && Dirty) Changed?.Invoke();
    }

    public bool Dirty => dirty != SocketDirty.None;
    public SocketDirty TakeDirty() { var was = dirty; dirty = SocketDirty.None; return was; }
    public void MarkAll() => Mark(SocketDirty.All);
    public override void Wake() => Changed?.Invoke();

    // ---- the lists and the slots

    public double ListY(int list) => list == 1 ? SecondY : ListCount == 1 ? TallY : FirstY;
    public int ShownRows => ListCount == 1 ? TallRows : ShortRows;
    public int ShownSlots => Columns * ShownRows;

    void PlaceLists()
    {
        double height = ShownRows == TallRows ? 565 : 250;
        for (int i = 0; i < MostLists; i++) scrolls[i].Place(ScrollX, ListY(i), ScrollWidth, ArrowHeight, height - 2 * ArrowHeight);
    }

    protected override void ListsRead(bool page)
    {
        if (page) MouseGone();
        PlaceLists();                                    // a page can have fewer lists than the one before, and so longer ones
        for (int i = 0; i < MostLists; i++)
        {
            scrolls[i].SetRows((List(i).Count + Columns - 1) / Columns, ShownRows);
            if (page) scrolls[i].MoveTo(0);
        }
        Filled?.Invoke();
        if (hover.Part is SocketPart.Item or SocketPart.Second) Hovered?.Invoke(hover, hover);
    }

    protected override void SlotFilled(string binding)
    {
        bool bag = false;
        for (int i = 0; i < MostLists && !bag; i++) bag = List(i).Bag is { } name && binding.Length > name.Length && binding[name.Length] == '.' && binding.StartsWith(name, StringComparison.Ordinal);
        Mark(bag ? SocketDirty.Lists : SocketDirty.Info);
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

    // ---- what stands under the item

    /// <summary>The materials stand in the middle of their row, however many there are.</summary>
    public static (double X, double Y) LinePlace(SocketWindowState w, int index) => w.EquipShown ? (BesideEquipX, UnlockLinesY)
        : (LinesMiddle - SlotSize / 2 + LineStep * (index - (w.Lines - 1) / 2.0), w.Tab switch { Unlock => UnlockLinesY, Transfer => TransferLineY, _ => LinesY });

    /// <summary>The slot an item stands in, by the controller's names; null for what is no slot or an empty one.</summary>
    public string BindingOf(SocketHit h) => h.Part switch
    {
        SocketPart.Item => BindingOf(List(0), h.Index),
        SocketPart.Second => BindingOf(List(1), h.Index),
        SocketPart.Chosen => ChosenBinding,
        SocketPart.Other => OtherBinding,
        SocketPart.Equip => EquipBinding,
        SocketPart.Line => LineBinding(h.Index),
        SocketPart.Hole => HoleBinding(h.Index),
        _ => null,
    };

    /// <summary>The gemstones of an item stand in the middle under it, however many sockets it has.</summary>
    public static (double X, double Y) SwapHolePlace(SocketWindowState win, int index)
    {
        bool first = index < MostHoles;
        int count = Math.Min(MostHoles, (first ? win.Board.Source : win.Board.Dest)?.Holes.Count ?? MostHoles);
        return (SwapHoleX + ((MostHoles - count) / 2.0 + index % MostHoles) * SwapHoleStep, first ? SwapHoleY : SwapOtherHoleY);
    }

    public (double X, double Y) PlaceOf(SocketHit h) => h.Part switch
    {
        SocketPart.Item => SlotPlace(0, h.Index - scrolls[0].First * Columns),
        SocketPart.Second => SlotPlace(1, h.Index - scrolls[1].First * Columns),
        SocketPart.Other => (ChosenX, Tab switch { Swap => SwapOtherY, Transfer => TransferOtherY, _ => UpgradeOtherY }),
        SocketPart.Equip => (EquipX, EquipY),
        SocketPart.Line => LinePlace(this, h.Index),
        SocketPart.Hole when Tab == Swap => SwapHolePlace(this, h.Index),
        SocketPart.Hole => (HoleX, HoleY + h.Index * HoleStep),
        SocketPart.Take => (HoleX + TakeX, HoleY + h.Index * HoleStep + TakeY),
        SocketPart.Info => (InfoX, ListY(h.Index) - InfoUp),
        SocketPart.Tab => (TabX + h.Index * TabStep, TabY),
        _ => (ChosenX, Tab == Swap && Board.Moment != SocketMoment.Start ? SwapY : Choosing ? ChosenY : AloneY),
    };

    // ---- the mouse

    static bool In(double x, double y, double left, double top, double width, double height) =>
        x >= left && y >= top && x < left + width && y < top + height;

    bool Over(SocketHit slot, double x, double y) => PlaceOf(slot) is var (left, top) && In(x, y, left, top, SlotSize, SlotSize);
    bool InList(int list, double x, double y) => ListShown(list) && In(x, y, ListX, ListY(list), ScrollX + ScrollWidth - ListX, ShownRows * SlotStep);

    public SocketHit HitTest(double x, double y)
    {
        if (!In(x, y, 0, 0, Width, Height)) return SocketHit.None;
        if (In(x, y, CloseX, CloseY, CloseWidth, CloseHeight)) return new(SocketPart.Close);
        if (y < BarHeight) return new(SocketPart.Bar);
        if (y >= TabY && y < TabY + TabHeight && x >= TabX && (int)((x - TabX) / TabStep) is var t && t < Tabs.Count) return new(SocketPart.Tab, t);
        for (int i = 0; i < MostLists; i++)
        {
            if (InList(i, x, y)) return InBag(i, x, y);
            if (InfoKey(i) != null && In(x, y, InfoX, ListY(i) - InfoUp, InfoSize, InfoSize)) return new(SocketPart.Info, i);
        }
        if (ButtonShown && In(x, y, ButtonX, ButtonY, ButtonWidth, ButtonHeight)) return new(SocketPart.Submit);
        if (Board.Moment != SocketMoment.Start && Over(new(SocketPart.Chosen), x, y)) return new(SocketPart.Chosen);
        if (OtherShown && Over(new(SocketPart.Other), x, y)) return new(SocketPart.Other);
        if (EquipShown && Over(new(SocketPart.Equip), x, y)) return new(SocketPart.Equip);
        for (int i = 0; i < Lines; i++) if (Over(new(SocketPart.Line, i), x, y)) return new(SocketPart.Line, i);
        for (int i = 0; i < HoleSlots; i++)
        {
            if (HoleAt(i) == null) continue;
            if (CanTakeOut(i) && PlaceOf(new(SocketPart.Take, i)) is var (left, top) && In(x, y, left, top, TakeWidth, TakeHeight)) return new(SocketPart.Take, i);
            if (Over(new(SocketPart.Hole, i), x, y)) return new(SocketPart.Hole, i);
        }
        return new(SocketPart.Body);
    }

    /// <summary>A part of a list, by the first list's name for it.</summary>
    static SocketPart PartOf(int list, SocketPart first) => first + list * (SocketPart.Second - SocketPart.Item);
    static int ListOf(SocketPart p) => p is >= SocketPart.Second and <= SocketPart.SecondTrack ? 1 : p is >= SocketPart.Item and <= SocketPart.ItemTrack ? 0 : -1;
    static SocketPart InFirst(SocketPart p) => ListOf(p) == 1 ? p - (SocketPart.Second - SocketPart.Item) : p;

    SocketHit InBag(int list, double x, double y)
    {
        switch (scrolls[list].PartAt(x, y))
        {
            case ScrollPart.Up: return new(PartOf(list, SocketPart.ItemUp));
            case ScrollPart.Down: return new(PartOf(list, SocketPart.ItemDown));
            case ScrollPart.Thumb: return new(PartOf(list, SocketPart.ItemThumb));
            case ScrollPart.Track: return new(PartOf(list, SocketPart.ItemTrack));
        }
        x -= ListX;
        y -= ListY(list);
        if (x % SlotStep >= SlotSize || y % SlotStep >= SlotSize) return new(SocketPart.Body);
        int column = (int)(x / SlotStep), row = (int)(y / SlotStep), i = IndexOf(list, row * Columns + column);
        return column < Columns && row < ShownRows && i < List(list).Count ? new(PartOf(list, SocketPart.Item), i) : new(SocketPart.Body);
    }

    public bool Enabled(SocketHit h) => InFirst(h.Part) switch
    {
        SocketPart.ItemUp => scrolls[ListOf(h.Part)].First > 0,
        SocketPart.ItemDown => scrolls[ListOf(h.Part)] is var s && s.First < s.Last,
        SocketPart.Submit => ButtonOn,
        SocketPart.Take => CanChoose,
        _ => true,
    };

    static readonly PressSounds PartSounds = PressSounds.Of(
        (SocketPart.None, "no part"), (SocketPart.Body, "the window's picture"), (SocketPart.Bar, "the title bar"),
        (SocketPart.Item, "an item slot; its item sounds by itself"), (SocketPart.Second, "an item slot; its item sounds by itself"),
        (SocketPart.ItemTrack, "a scroll bar's track"), (SocketPart.SecondTrack, "a scroll bar's track"),
        (SocketPart.Chosen, "a slot that only shows"), (SocketPart.Other, "a slot that only shows"), (SocketPart.Equip, "a slot that only shows"),
        (SocketPart.Line, "a slot that only shows"), (SocketPart.Hole, "a slot that only shows"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y) is var h && Enabled(h) ? PartSounds[(int)h.Part] : null;

    protected override void Moved() { if (hover.Part != SocketPart.None) SetHover(HitTest(mouseX, mouseY)); }

    static SocketDirty PartDirty(SocketPart p) => InFirst(p) switch
    {
        SocketPart.Item or SocketPart.Chosen or SocketPart.Other or SocketPart.Equip or SocketPart.Line or SocketPart.Hole => SocketDirty.Light,
        SocketPart.ItemUp or SocketPart.ItemDown or SocketPart.ItemThumb => SocketDirty.Bars,
        SocketPart.Tab or SocketPart.Close or SocketPart.Info => SocketDirty.Tabs,
        SocketPart.Submit or SocketPart.Take => SocketDirty.Button,
        _ => SocketDirty.None,
    };

    void SetHover(SocketHit to)
    {
        to = Lights.Of(to, pressed, default);
        if (to == hover) return;
        var from = hover;
        hover = to;
        if (from == pressed) strayed = true;
        MarkParts(from, to);
        Hovered?.Invoke(from, to);
    }

    void SetPressed(SocketHit to)
    {
        if (to == pressed) return;
        MarkParts(pressed, to);
        (pressed, strayed) = (to, false);
    }

    void MarkParts(SocketHit a, SocketHit b)
    {
        if ((PartDirty(a.Part) | PartDirty(b.Part)) is not SocketDirty.None and var what) Mark(what);
    }

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        foreach (var s in scrolls) if (s.Dragging) s.Drag(y);       // the rest lights up under it all the same
        if (pressedItem != 0 && Math.Max(Math.Abs(x - pressX), Math.Abs(y - pressY)) >= BagWindow.DragDistance)
        {
            string binding = BindingOf(pressed);
            long item = pressedItem;
            pressedItem = 0;
            SetPressed(SocketHit.None);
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
        SetHover(SocketHit.None);
        SetPressed(SocketHit.None);
        pressedItem = 0;
    }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        (pressX, pressY) = (x, y);
        SetPressed(hover);
        pressedItem = BindingOf(hover) is { } binding ? ItemAt(binding) : 0;
        if (hover.Part == SocketPart.Bar) { barTaken = true; WindowDrag?.Invoke(); }
        if (ListOf(hover.Part) is >= 0 and var list && scrolls[list] is var s && s.PartAt(x, y) is not ScrollPart.None and var part)
        {
            s.Press(part, y);
            Wake();
            if (part == ScrollPart.Track) Moved();
        }
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var (from, item) = (pressed, pressedItem);
        DropBar();
        Release();
        MouseMove(x, y);
        bool dropped = from.Part != SocketPart.None && pressed != from;
        SetPressed(SocketHit.None);
        pressedItem = 0;
        if (dropped || from.Part == SocketPart.None || hover != from) return;
        // another item came into the slot between press and release
        if (from.Part is SocketPart.Item or SocketPart.Second && (item == 0 || ItemAt(BindingOf(from)) != item)) return;
        Click(from);
    }

    internal void Click(SocketHit h)
    {
        if (!Enabled(h)) return;
        switch (h.Part)
        {
            case SocketPart.Item or SocketPart.Second: if (BindingOf(h) is { } binding) ChooseItem(ListOf(h.Part), ItemAt(binding)); break;
            case SocketPart.Submit: Press(); break;
            case SocketPart.Take: TakeOut(h.Index); break;
            case SocketPart.Tab: if (h.Index < Tabs.Count) ChooseTab(Tabs[h.Index]); break;
            case SocketPart.Close: CloseAsked?.Invoke(); break;
        }
    }

    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }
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
        return HitTest(x, y).Part != SocketPart.None;
    }

    public void Advance(double dt)
    {
        Step(dt);
        foreach (var s in scrolls) if (s.Repeating) s.Advance(dt);
    }
}
