using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the item merge window under the mouse. The parts of a scroll bar carry which one it is, the two values 0 for the
/// old one and 1 for the new one.</summary>
public enum MergePart { None, Body, Item, Crystal, Picked, Need, Info, Value, BarUp, BarDown, BarThumb, BarTrack, Submit }

/// <summary>A part and which one of its kind.</summary>
public readonly record struct MergeHit(MergePart Part, int Index = 0)
{
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(MergeHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => (int)Part << 16 ^ Index;
}

/// <summary>
/// The item merge window with a mouse: its places, which are the movie's, the scroll bars and what the mouse does. Like the original it
/// has no title bar to move it by and no button that closes it: it stands beside the talk it belongs to and goes with it.
/// </summary>
public sealed partial class MergeWindow : MergeWindowState, IDrawnWindow
{
    public readonly record struct Rect(double X, double Y, double Width, double Height)
    {
        public bool Has(double x, double y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
        public double Right => X + Width;
        public double Bottom => Y + Height;
    }

    /// <summary>The window's picture.</summary>
    public const double Width = 891, Height = 748;
    public const double SlotSize = 60, SlotStep = 63, NeedStep = 160, IconSize = 72;
    const double FitMargin = 4;
    /// <summary>The scene with the moulds: what a layout without the rest of the window shows of the film.</summary>
    public static readonly Rect Scene = new(55, 56, 516, 636);
    /// <summary>Where the values under the new item begin.</summary>
    public const double ResultY = 424;
    static readonly Rect ItemBox = new(597, 85, 4 * SlotStep, 3 * SlotStep), CrystalBox = new(597, 304.4, 4 * SlotStep, 3 * SlotStep),
        PreviewBox = new(81.5, 525, 464, 144), PickedBox = new(279, 244.6, IconSize, IconSize), SubmitBox = new(620, 610, 186, 54);

    /// <summary>The corner of what a mould under the item's holds; one or two stand in the middle.</summary>
    public static (double X, double Y) NeedPlace(int index, int count) => (119 + NeedStep * index + (MostNeeds - Math.Clamp(count, 1, MostNeeds)) * NeedStep / 2, 400.6);
    public static Rect ValueBox(int index) => new(93, 396 + index * 126, 440, 128);
    static readonly Rect[] InfoBoxes = { new(851, 60, 22, 22), new(851, 278.4, 22, 22) };

    /// <summary>The scroll bars: the items', the crystals', the values'.</summary>
    public const int ItemBar = 0, CrystalBar = 1, PreviewBar = 2, Bars = 3;
    readonly ListScroll[] scrolls = [new(), new(), new()];
    public ListScroll Scroll(int bar) => scrolls[bar];

    /// <summary>The mouse went from one part to another; the same part twice when what it shows changed.</summary>
    public Action<MergeHit, MergeHit> Hovered;
    /// <summary>A click with Shift held on an item of the lists.</summary>
    public Action<string> SlotLinked;
    /// <summary>The mouse pulls the item out of this slot.</summary>
    public Action<string> SlotDrag;
    /// <summary>The slots were filled again.</summary>
    public Action Filled;
    /// <summary>The item in a slot, 0 for none.</summary>
    public Func<string, long> ItemAt = static _ => 0;
    /// <summary>The item in a slot of the list has a merged value already: the original gives it an orange rim.</summary>
    public Func<string, bool> MergedAt = static _ => false;
    /// <summary>Adds what a slot's looks are made of; false leaves the slot empty.</summary>
    public Func<string, List<(string, object)>, bool> SlotMembers;
    /// <summary>The name of the picked item's slot.</summary>
    public string PickedSlot;
    public Action Changed { get; set; }
    public Action Fitted;

    MergeHit hover, pressed;
    bool strayed;
    double pressX, pressY, mouseX, mouseY = -1;
    long pressedItem;
    MergeDirty dirty = MergeDirty.All;
    readonly List<(string, object)> members = new(48);
    readonly BagSlotLook dragLook = new();

    public MergeWindow()
    {
        scrolls[ItemBar].Place(849, 85, 25, 25, 136);
        scrolls[CrystalBar].Place(849, 304.4, 25, 25, 136);
        scrolls[PreviewBar].Place(531.5, 528, 10, 0, 126);
        for (int i = 0; i < Bars; i++)
        {
            var what = i switch { ItemBar => MergeDirty.Items | MergeDirty.ItemBar, CrystalBar => MergeDirty.Crystals | MergeDirty.CrystalBar, _ => MergeDirty.Preview | MergeDirty.PreviewBar };
            scrolls[i].Moved = () => { Mark(what); Moved(); };
        }
    }

    public MergeHit Hover => hover;
    public bool Down(MergeHit h) => !strayed && pressed == h && hover == h;
    public bool Pressing => pressed.Part != MergePart.None;
    public bool TooltipWaits => Pressing && !strayed && hover == pressed;
    public bool Counting => Runs || Array.Exists(scrolls, static s => s.Repeating);

    // ---- its size on a small stage

    /// <summary>What the original places the window by: its movie is wider and higher than its picture.</summary>
    public override (double Width, double Height) Size => (978, 760);
    /// <summary>Ours: the window is higher than a small stage; it is drawn smaller there.</summary>
    public double Fit { get; private set; } = 1;

    public void FitTo(double stageW, double stageH)
    {
        double now = stageW > 0 && stageH > 0 ? Math.Min(1, Math.Min(stageW / (Width + 2 * FitMargin), stageH / (Height + FitMargin))) : 1;
        if (now == Fit) return;
        Fit = now;
        Fitted?.Invoke();
    }

    // ---- drawing again

    protected override void Mark(MergeDirty what)
    {
        bool first = !Dirty;
        dirty |= what;
        if (first && Dirty) Changed?.Invoke();
    }

    public bool Dirty => dirty != MergeDirty.None;
    public MergeDirty TakeDirty() { var was = dirty; dirty = MergeDirty.None; return was; }
    public void MarkAll() => Mark(MergeDirty.All);
    public override void Wake() => Changed?.Invoke();

    // ---- the lists and their slots

    public IReadOnlyList<string> SlotsOf(MergePart part) => part == MergePart.Crystal ? Board.Crystals : Board.Items;
    public int TopRow(MergePart part) => scrolls[part == MergePart.Crystal ? CrystalBar : ItemBar].First;
    /// <summary>The crystals are out; before an item is picked a text stands in their place.</summary>
    public bool CrystalsShown => Board.Item != 0;

    protected override void Listed()
    {
        scrolls[ItemBar].SetRows((Board.Items.Count + Columns - 1) / Columns, ShownRows);
        scrolls[CrystalBar].SetRows(CrystalsShown ? (Board.Crystals.Count + Columns - 1) / Columns : 0, ShownRows);
        if (hover.Part is MergePart.Item or MergePart.Crystal) Hovered?.Invoke(hover, hover);
        Filled?.Invoke();
    }

    protected override void PreviewChanged() => scrolls[PreviewBar].MoveTo(0);

    /// <summary>The canvas has laid out the values: how many lines they take and how many of them have room.</summary>
    public void PreviewLaid(int lines, int shown) => scrolls[PreviewBar].SetRows(lines, shown);
    public bool PreviewShown => PreviewFrame is >= 0 and < 15;

    /// <summary>The look of a slot; null gives an empty one.</summary>
    public BagSlotLook Read(string binding, BagSlotLook look)
    {
        members.Clear();
        look.Read(binding != null && SlotMembers?.Invoke(binding, members) == true ? members : null);
        return look;
    }

    /// <summary>The slot an item stands in, by the controller's names; null for what is no slot or an empty one.</summary>
    public string BindingOf(MergeHit h) => h.Part switch
    {
        MergePart.Item or MergePart.Crystal => SlotsOf(h.Part) is var s && (uint)h.Index < (uint)s.Count ? s[h.Index] : null,
        MergePart.Picked => ShownItem != 0 && ShownItem == Board.Item ? PickedSlot : null,
        MergePart.Need => (uint)h.Index < (uint)ShownNeeds.Count ? ShownNeeds[h.Index].Binding : null,
        _ => null,
    };

    /// <summary>Where a part stands and how large it is.</summary>
    public Rect BoxOf(MergeHit h)
    {
        switch (h.Part)
        {
            case MergePart.Item or MergePart.Crystal:
                var box = h.Part == MergePart.Crystal ? CrystalBox : ItemBox;
                return new(box.X + h.Index % Columns * SlotStep, box.Y + (h.Index / Columns - TopRow(h.Part)) * SlotStep, SlotSize, SlotSize);
            case MergePart.Picked: return PickedBox;
            case MergePart.Need:
                var (x, y) = NeedPlace(h.Index, ShownNeeds.Count);
                return new(x, y, IconSize, IconSize);
            case MergePart.Info: return InfoBoxes[h.Index];
            case MergePart.Value: return ValueBox(h.Index);
            case MergePart.Submit: return SubmitBox;
            default: return default;
        }
    }

    public bool BarShown(int bar) => bar switch { ItemBar => true, CrystalBar => CrystalsShown, _ => !Merging && PreviewShown };

    /// <summary>The item or the crystal of a slot is the picked one.</summary>
    public bool Marked(MergeHit h) => BindingOf(h) is { } name && ItemAt(name) is not 0 and var uid && uid == (h.Part == MergePart.Crystal ? Board.Crystal : Board.Item);

    // ---- the mouse

    public MergeHit HitTest(double x, double y)
    {
        if (!new Rect(0, 0, Width, Height).Has(x, y)) return default;
        if (SubmitBox.Has(x, y)) return new(MergePart.Submit);
        for (int i = 0; i < InfoBoxes.Length; i++) if (InfoBoxes[i].Has(x, y)) return new(MergePart.Info, i);
        for (int i = 0; i < Bars; i++)
        {
            if (!BarShown(i)) continue;
            switch (scrolls[i].PartAt(x, y))
            {
                case ScrollPart.Up: return new(MergePart.BarUp, i);
                case ScrollPart.Down: return new(MergePart.BarDown, i);
                case ScrollPart.Thumb: return new(MergePart.BarThumb, i);
                case ScrollPart.Track: return new(MergePart.BarTrack, i);
            }
        }
        if (ItemBox.Has(x, y)) return SlotIn(MergePart.Item, x - ItemBox.X, y - ItemBox.Y);
        if (CrystalBox.Has(x, y) && CrystalsShown) return SlotIn(MergePart.Crystal, x - CrystalBox.X, y - CrystalBox.Y);
        if (Merging)
        {
            if (Phase == MergePhase.Outcome && Outcome.Choice)
                for (int i = 0; i < 2; i++) if (ValueBox(i).Has(x, y)) return new(MergePart.Value, i);
            return new(MergePart.Body);
        }
        if (PickedBox.Has(x, y) && ShownItem != 0) return new(MergePart.Picked);
        for (int i = 0; i < ShownNeeds.Count; i++) if (BoxOf(new(MergePart.Need, i)).Has(x, y)) return new(MergePart.Need, i);
        return new(MergePart.Body);
    }

    MergeHit SlotIn(MergePart part, double x, double y)
    {
        if (x % SlotStep >= SlotSize || y % SlotStep >= SlotSize) return new(MergePart.Body);
        int i = (TopRow(part) + (int)(y / SlotStep)) * Columns + (int)(x / SlotStep);
        return i < SlotsOf(part).Count ? new(part, i) : new(MergePart.Body);
    }

    public bool Enabled(MergeHit h) => h.Part switch
    {
        MergePart.BarUp => scrolls[h.Index].First > 0,
        MergePart.BarDown => scrolls[h.Index].First < scrolls[h.Index].Last,
        MergePart.Submit => ButtonOn,
        MergePart.Value => CanDecide,
        MergePart.Item or MergePart.Crystal => !Merging && !Board.Waiting,
        _ => true,
    };

    static readonly PressSounds PartSounds = PressSounds.Of(
        (MergePart.None, "no part"), (MergePart.Body, "the window's picture"), (MergePart.Info, "a mark that only explains"),
        (MergePart.Item, "an item slot; its item sounds by itself"), (MergePart.Crystal, "an item slot; its item sounds by itself"),
        (MergePart.Picked, "a slot that only shows"), (MergePart.Need, "a slot that only shows"), (MergePart.BarTrack, "a scroll bar's track"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => HitTest(x, y) is var h && Enabled(h) ? PartSounds[(int)h.Part] : null;

    protected override void Moved() { if (hover.Part != MergePart.None) SetHover(HitTest(mouseX, mouseY)); }

    static MergeDirty PartDirty(MergeHit h) => h.Part switch
    {
        MergePart.Item or MergePart.Crystal => MergeDirty.Light,
        MergePart.BarUp or MergePart.BarDown or MergePart.BarThumb => h.Index switch { ItemBar => MergeDirty.ItemBar, CrystalBar => MergeDirty.CrystalBar, _ => MergeDirty.PreviewBar },
        MergePart.Submit => MergeDirty.Button,
        MergePart.Value => MergeDirty.Outcome,
        MergePart.Info => MergeDirty.Head,
        _ => MergeDirty.None,
    };

    void SetHover(MergeHit to)
    {
        to = Lights.Of(to, pressed, default);
        if (to == hover) return;
        var from = hover;
        hover = to;
        if (from == pressed) strayed = true;
        MarkParts(from, to);
        Hovered?.Invoke(from, to);
    }

    void SetPressed(MergeHit to)
    {
        if (to == pressed) return;
        MarkParts(pressed, to);
        (pressed, strayed) = (to, false);
    }

    void MarkParts(MergeHit a, MergeHit b)
    {
        if ((PartDirty(a) | PartDirty(b)) is not MergeDirty.None and var what) Mark(what);
    }

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        if (Array.Find(scrolls, static s => s.Dragging) is { } scroll) scroll.Drag(y);       // the rest lights up under it all the same
        if (pressedItem != 0 && Math.Max(Math.Abs(x - pressX), Math.Abs(y - pressY)) >= BagWindow.DragDistance)
        {
            var (binding, item) = (BindingOf(pressed), pressedItem);
            pressedItem = 0;
            SetPressed(default);
            if (binding != null && ItemAt(binding) == item && Read(binding, dragLook) is { Empty: false, NoDrag: false }) SlotDrag?.Invoke(binding);
        }
        SetHover(HitTest(x, y));
    }

    void LetGo()
    {
        foreach (var s in scrolls) s.Release();
        SetPressed(default);
        pressedItem = 0;
    }

    public void MouseGone()
    {
        SetHover(default);
        LetGo();
    }

    public void PressedOutside() { }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        (pressX, pressY) = (x, y);
        SetPressed(hover);
        pressedItem = BindingOf(hover) is { } slot ? ItemAt(slot) : 0;
        if (hover.Part is not (MergePart.BarUp or MergePart.BarDown or MergePart.BarThumb or MergePart.BarTrack)) return;
        var scroll = scrolls[hover.Index];
        scroll.Press(scroll.PartAt(x, y), y);
        Wake();
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var (from, item) = (pressed, pressedItem);
        LetGo();
        MouseMove(x, y);
        if (from.Part == MergePart.None || hover != from) return;
        if (from.Part is MergePart.Item or MergePart.Crystal)
        {
            // another item came into the slot between press and release
            if (item == 0 || BindingOf(from) is not { } name || ItemAt(name) != item) return;
            if (shift) { SlotLinked?.Invoke(name); return; }
        }
        Click(from);
    }

    internal void Click(MergeHit h)
    {
        if (!Enabled(h)) return;
        switch (h.Part)
        {
            case MergePart.Item: if (BindingOf(h) is { } item) ItemPicked?.Invoke(ItemAt(item)); break;
            case MergePart.Crystal: if (BindingOf(h) is { } crystal) CrystalPicked?.Invoke(ItemAt(crystal)); break;
            case MergePart.Value: PickValue(h.Index == 1); break;
            case MergePart.Submit: Press(); break;
        }
    }

    public void RightDown(double x, double y) => MouseMove(x, y);
    public void RightUp(double x, double y) => MouseMove(x, y);

    public bool Wheel(double x, double y, int steps)
    {
        int bar = (ItemBox with { Width = 277 }).Has(x, y) ? ItemBar : (CrystalBox with { Width = 277 }).Has(x, y) ? CrystalBar : BarShown(PreviewBar) && PreviewBox.Has(x, y) ? PreviewBar : -1;
        if (bar < 0) return HitTest(x, y).Part != MergePart.None;
        scrolls[bar].Wheel(steps);
        MouseMove(x, y);
        return true;
    }

    public void Advance(double dt)
    {
        Step(dt);
        foreach (var s in scrolls) if (s.Repeating) s.Advance(dt);
    }
}
