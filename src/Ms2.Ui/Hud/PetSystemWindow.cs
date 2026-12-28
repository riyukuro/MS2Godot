using Ms2.Avm2;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum PetSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Tab, Pet, Rename, Slot, Talent, TalentIcon, Cell, Group, Kind,
    Card, Food, Put, Target, Result, Submit, Price, Lock, Choice,
}

/// <summary>
/// The pet window for a mouse, in the places of the original's. One page shows at a time; the three lists are placed again for each
/// (<see cref="PlaceLists"/>). What it shows and reports is <see cref="PetSystemView"/>'s.
/// </summary>
public sealed partial class PetSystemWindow : PlacedWindow
{
    public const double W = 930, H = 648;
    public const double TabX = 12, TabY = 63, TabStep = 121, TabWidth = 120, TabHeight = 41;
    /// <summary>A gold bar of the window: how wide it is and how high its arrows.</summary>
    public const double BarWide = 22, Arrow = 22;
    public const int ListCount = 5;

    static readonly PressSounds sounds = PressSounds.Of(
        (PetSpot.None, "nothing"), (PetSpot.Body, "the panel"), (PetSpot.Bar, "the title bar"), (PetSpot.Track, "the bar's groove"),
        (PetSpot.Pet, "the pet, which the right button turns"), (PetSpot.TalentIcon, "tells what the talent does"), (PetSpot.Slot, "an item slot"), (PetSpot.Cell, "an item slot"),
        (PetSpot.Card, "an item slot"), (PetSpot.Food, "an item slot"), (PetSpot.Put, "an item slot"), (PetSpot.Target, "an item slot"), (PetSpot.Result, "an item slot"));

    public PetSystemView View { get; }

    public PetSystemWindow(PetSystemView view) : base(ListCount)
    {
        View = view;
        view.CentredSize = (W, H + 12);
        view.Moved = Moved;
        foreach (var l in Lists) l.Bar.MinThumb = 20;
        PlaceLists();
    }

    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;
    public string Page => View.Page;

    void PlaceList(int i, double x, double y, double width, double height, double barX, double barY, double barHeight)
    {
        Lists[i].Place(x, y, width, height);
        Lists[i].Bar.Place(barX, barY, BarWide, Arrow, barHeight - 2 * Arrow);
    }

    string placed;
    /// <summary>Another page has other lists; they begin at the top.</summary>
    void PlaceLists()
    {
        if (placed == Page) return;
        placed = Page;
        foreach (var l in Lists) l.Hide();
        switch (Page)
        {
            case PetCollectPage.Frame: AlbumLists(); break;
            case PetComposePage.Frame or PetEvolutionPage.Frame: CardLists(); break;
            case PetRemakeOptionPage.Frame: RemakeLists(); break;
            default: InfoLists(); break;
        }
    }

    void Moved(PetChange what)
    {
        bool turned = placed != Page;
        PlaceLists();
        if (turned) { cooling = false; Hush(); }
        if (Page == PetCollectPage.Frame) MovedAlbum(turned);
        else if (CardPage) MovedCards(turned);
        else if (RemakePage) MovedRemake(turned);
        else if (turned || (what & (PetChange.Page | PetChange.Slots)) != 0) MovedInfo(turned);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
        Filled();
    }

    /// <summary>The slots are read again: a dragged item may be gone.</summary>
    public Action Filled = static () => { };

    void Put(PlaceList into, PetSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false) => into.Add((int)part, index, x, y, w, h, thing, off);
    static long Uid(PetCell cell) => cell?.Slot?.Item?.Uid ?? 0;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < View.Tabs.Count; i++) Put(into, PetSpot.Tab, i, TabX + i * TabStep, TabY, TabWidth, TabHeight);
        switch (Page)
        {
            case PetCollectPage.Frame: LayAlbum(into); break;
            case PetComposePage.Frame or PetEvolutionPage.Frame: LayCards(into); break;
            case PetRemakeOptionPage.Frame: LayRemake(into); break;
            default: LayInfo(into); break;
        }
        into.Begin();
        Put(into, PetSpot.Close, 0, 890, 16, 26, 27);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((PetSpot)hit.Part)
        {
            case PetSpot.Tab: View.PickTab(hit.Index); break;
            case PetSpot.Group or PetSpot.Kind: ClickAlbum(hit); break;
            case PetSpot.Card or PetSpot.Food or PetSpot.Put or PetSpot.Submit or PetSpot.Lock or PetSpot.Choice:
                if (RemakePage) ClickRemake(hit); else ClickCards(hit);
                break;
            default: ClickInfo(hit); break;
        }
    }

    // ---- the item slots of all pages

    /// <summary>The cell a slot shows, null for another part.</summary>
    public PetCell CellOf(PlaceHit hit) => RemakePage ? RemakeCell(hit) : InfoCell(hit) ?? CardCell(hit);

    /// <summary>The clock of the clicks, in milliseconds.</summary>
    public Func<long> Clock = static () => Environment.TickCount64;
    string lastSlot;
    long lastItem, lastAt;
    bool Second(PetCell cell)
    {
        long now = Clock(), item = Uid(cell);
        bool second = lastSlot == cell.Binding && lastItem == item && now - lastAt <= BagWindow.DoubleClickMs;
        (lastSlot, lastItem, lastAt) = (second ? null : cell.Binding, item, now);
        return second;
    }

    public override bool HasRightClick(PlaceHit hit) => CellOf(hit)?.Slot != null && UsesSlots;
    protected override void RightClick(PlaceHit hit, double x, double y) { if (HasRightClick(hit)) View.UseSlot(CellOf(hit), 1); }

    /// <summary>The pages with items to pick from.</summary>
    public bool PicksItems => CardPage || RemakePage;
    /// <summary>The slots of this page are used by the player: another player's pet is only looked at.</summary>
    bool UsesSlots => View.Own && !PicksItems;

    // an item is dragged out of the pet's bag, or the pet out of its slot

    public Action<string> SlotDrag = static _ => { };
    /// <summary>The slot whose item is dragged, null for none.</summary>
    public string DraggedSlot { get; private set; }
    public void SetDragged(string binding)
    {
        if (binding == DraggedSlot) return;
        DraggedSlot = binding;
        foreach (var l in Lists) l.MarkAll();
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    PlaceHit dragOf;
    double dragX, dragY;
    protected override void Dragged(PlaceHit part, double byX, double byY)
    {
        if (CellOf(part) is not { Slot: not null } cell || !UsesSlots) return;
        if (dragOf != part) (dragOf, dragX, dragY) = (part, 0, 0);
        (dragX, dragY) = (dragX + byX, dragY + byY);
        if (DraggedSlot != null || Math.Max(Math.Abs(dragX), Math.Abs(dragY)) < BagWindow.DragDistance) return;
        dragOf = default;
        SlotDrag(cell.Binding);
    }

    // ---- the pet that is drawn: the right button turns it, the wheel brings it nearer

    protected override int FigurePart => View.Avatar == null ? -1 : (int)PetSpot.Pet;
    protected override void FigureHeld(int button) => View.Grip.Take(button, 0, 0);
    protected override void FigureDragged(int button, double fromX, double fromY) => View.Grip.Move(fromX, fromY);
    protected override void FigureFreed() => View.Grip.Drop();
    protected override void FigureWheeled(int steps) => View.Grip.Wheel(steps);

    // ---- the clocks of cooling items run down here, the controller tells only their start and end

    protected override bool Runs => cooling || Saying >= 0;
    bool cooling;
    protected override void Run(double dt)
    {
        if (cooling) RunInfo((float)dt);
        RunSaying(dt);
    }

    // ---- the pad

    public override (int Part, int Index) PadFirst => Page == PetCollectPage.Frame ? ((int)PetSpot.Group, View.Group) : CardPage ? CardFirst : RemakePage ? RemakeFirst : InfoFirst;
    static readonly Dictionary<string, object> pages = new();
    public override object PadPage { get { if (!pages.TryGetValue(Page, out var p)) pages[Page] = p = new(); return p; } }
    public override bool HasTabs => View.Tabs.Count > 1;
    public override bool StepTab(int by)
    {
        if (View.Tabs.Count < 2) return false;
        View.PickTab((View.Tab + by + View.Tabs.Count) % View.Tabs.Count);
        return true;
    }
    /// <summary>The pad's press takes this item out of the pet's bag, as the right button does.</summary>
    public bool Takes(PlaceHit hit) => (PetSpot)hit.Part == PetSpot.Cell && HasRightClick(hit);
    public override string PadWord(PlaceHit hit) => (PetSpot)hit.Part switch
    {
        PetSpot.Cell => Takes(hit) ? "$s_ms2godot_pad_take" : null,
        PetSpot.Pet or PetSpot.TalentIcon or PetSpot.Slot or PetSpot.Target or PetSpot.Result => null,
        _ => "ok",
    };
}

/// <summary>The pet window drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="PetSystemDialogController"/> as the movie's callbacks do.</summary>
public sealed class PetSystemWindowHost : PlacedWindowHost
{
    public readonly PetSystemWindow Window;

    public PetSystemWindowHost(PetSystemDialogController c) : this(c, new PetSystemWindow(new PetSystemView())) { }

    PetSystemWindowHost(PetSystemDialogController c, PetSystemWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
        window.SlotDrag = StartSlotDrag;
        window.Filled = CheckDragged;
    }

    /// <summary>The button uses up what was put in.</summary>
    protected override WindowLook? Finds(double x, double y) =>
        Window.HitTest(x, y) is var h && (PetSpot)h.Part == PetSpot.Submit ? new(FingerHit.Risky, FingerSpot.Plain) : base.Finds(x, y);

    protected override bool Fits => true;
    protected override string SlotAt(double x, double y) => Window.CellOf(Window.HitTest(x, y))?.Binding;
    protected override long ItemIn(string binding) => Window.View.ItemIn(binding);
    /// <summary>The tooltip of a talent stands to the left of its line.</summary>
    const int TooltipLeft = 3;
    protected override bool HoversInDrag => true;
    protected override bool TellsNext => Window.PicksItems;
    protected override void Dragged(string binding) => Window.SetDragged(binding);

    protected override void PadPress(in PadPart place, PadMenu menu)
    {
        var hit = new PlaceHit(place.Kind, place.Index);
        if (Window.Takes(hit)) Window.View.UseSlot(Window.CellOf(hit), 1); else base.PadPress(place, menu);
    }

    protected override void ShowTooltip(in Place at)
    {
        if (Window.CellOf(at.Hit) is { } cell)
        {
            if (cell.Slot != null && Window.View.SlotTip(cell.Binding) is { Count: > 0 } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
        }
        else if ((PetSpot)at.Part == PetSpot.Kind)
        {
            if (Window.View.PetTip(at.Index) is { Count: > 0 } about) Tooltip(Host.ToAs(about), at.X, at.Y, at.Width, at.Height);
        }
        else if (Window.TextOver(at.Hit) is { Length: > 0 } text)
            TextTooltip(Localize(text), PetSystemWindow.TalentX, Window.Talents.YOf(at.Index), PetSystemWindow.TalentWidth, PetSystemWindow.TalentHigh, TooltipLeft);
    }
}
