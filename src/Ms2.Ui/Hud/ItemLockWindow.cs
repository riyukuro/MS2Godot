using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum LockSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Tab, Slot, Submit,
}

/// <summary>The item lock window for a mouse, in the places of the original's. What it shows and reports is <see cref="ItemLockView"/>'s.</summary>
public sealed class ItemLockWindow : PlacedWindow
{
    public const double W = 405, H = 368;
    public const double TabX = 10, TabY = 49, TabStep = 121.5, TabWidth = 119.75, TabHeight = 32;
    public const int InRow = 6;
    public const double SlotX = 15, SlotY = 126, SlotStep = 63, SlotSize = 60;

    static readonly PressSounds sounds = PressSounds.Of(
        (LockSpot.None, "nothing"), (LockSpot.Body, "the panel"), (LockSpot.Bar, "the title bar"), (LockSpot.Slot, "an item slot"));

    public ItemLockView View { get; }

    public ItemLockWindow(ItemLockView view) : base(0)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = () => { Relay(PlacedMarks.All & ~PlacedMarks.Own); Filled(); };
    }

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 46;
    public override PressSounds Sounds => sounds;

    /// <summary>The slots are read again: a dragged item may be gone.</summary>
    public Action Filled = static () => { };

    public static (double X, double Y) SlotAt(int i) => (SlotX + i % InRow * SlotStep, SlotY + i / InRow * SlotStep);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < 2; i++) into.Add((int)LockSpot.Tab, i, TabX + i * TabStep, TabY, TabWidth, TabHeight);
        for (int i = 0; i < ItemLockBook.Slots; i++)
        {
            var (x, y) = SlotAt(i);
            into.Add((int)LockSpot.Slot, i, x, y, SlotSize, SlotSize, View.Slots[i]?.Item?.Uid ?? 0, false);
        }
        into.Add((int)LockSpot.Submit, 0, 109, 323, 186, 37, 0, !View.Ready);
        into.Add((int)LockSpot.Close, 0, 368, 10, 26, 27, 0, false);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((LockSpot)hit.Part)
        {
            case LockSpot.Tab: View.PickTab(hit.Index); break;
            case LockSpot.Submit: View.Press(); break;
            case LockSpot.Slot when shift: View.Link(hit.Index); break;
        }
    }

    public ItemInfoSlot SlotOf(PlaceHit hit) => (LockSpot)hit.Part == LockSpot.Slot ? View.Slots[hit.Index] : null;

    public override bool HasRightClick(PlaceHit hit) => SlotOf(hit) != null;
    protected override void RightClick(PlaceHit hit, double x, double y) { if (HasRightClick(hit)) View.TakeOut(hit.Index); }

    // an item is dragged out

    public Action<string> SlotDrag = static _ => { };
    /// <summary>The slot whose item is dragged, null for none.</summary>
    public string DraggedSlot { get; private set; }
    public void SetDragged(string binding)
    {
        if (binding == DraggedSlot) return;
        DraggedSlot = binding;
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    PlaceHit dragOf;
    double dragX, dragY;
    protected override void Dragged(PlaceHit part, double byX, double byY)
    {
        if (SlotOf(part) is not { } slot) return;
        if (dragOf != part) (dragOf, dragX, dragY) = (part, 0, 0);
        (dragX, dragY) = (dragX + byX, dragY + byY);
        if (DraggedSlot != null || Math.Max(Math.Abs(dragX), Math.Abs(dragY)) < BagWindow.DragDistance) return;
        dragOf = default;
        SlotDrag(slot.Name);
    }

    // ---- the pad

    public override (int Part, int Index) PadFirst => View.Ready ? ((int)LockSpot.Submit, 0) : ((int)LockSpot.Tab, View.Tab);
    public override bool HasTabs => true;
    public override bool StepTab(int by) { View.PickTab(1 - View.Tab); return true; }
    /// <summary>A pad has no right button: its press on a slot takes the item out, as the word says.</summary>
    public override string PadWord(PlaceHit hit) => (LockSpot)hit.Part == LockSpot.Slot ? SlotOf(hit) != null ? "$s_ms2godot_pad_take" : null : "ok";
}

/// <summary>The item lock window drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="ItemLockDialogController"/> as the movie's callbacks do.</summary>
public sealed class ItemLockWindowHost : PlacedWindowHost
{
    public readonly ItemLockWindow Window;

    public ItemLockWindowHost(ItemLockDialogController c) : this(c, new ItemLockWindow(new ItemLockView())) { }

    ItemLockWindowHost(ItemLockDialogController c, ItemLockWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
        window.SlotDrag = StartSlotDrag;
        window.Filled = CheckDragged;
    }

    protected override bool Fits => true;
    protected override string SlotAt(double x, double y) =>
        Window.HitTest(x, y) is var h && (LockSpot)h.Part == LockSpot.Slot ? ItemLockDialogController.SlotName(h.Index) : null;
    protected override long ItemIn(string binding) => Window.View.ItemIn(binding);
    protected override bool HoversInDrag => true;

    protected override void PadPress(in PadPart place, PadMenu menu)
    {
        if ((LockSpot)place.Kind == LockSpot.Slot) Window.View.TakeOut(place.Index); else base.PadPress(place, menu);
    }
    protected override void Dragged(string binding) => Window.SetDragged(binding);

    protected override void ShowTooltip(in Place at)
    {
        if (Window.SlotOf(at.Hit) is { } slot && Window.View.SlotTip(slot.Name) is { Count: > 0 } tip)
            Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
