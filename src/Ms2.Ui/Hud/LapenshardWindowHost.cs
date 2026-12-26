using Ms2.Formats.Options;
using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>
/// The lapenshard window drawn by the engine, a window of its own on the stage of the dialogs (<see cref="NativeWindowHost"/>). With the
/// pad, confirm puts a lapenshard on or into the fusion, a worn one opens the list of what can be done with it, and the fusion asks once
/// before it pays.
/// </summary>
public sealed class LapenshardWindowHost : NativeWindowHost
{
    public readonly LapenshardWindow Window;
    readonly ILapenshardController controller;

    public LapenshardWindowHost(ILapenshardController controller) : this(controller, new LapenshardWindow(controller)) { }

    LapenshardWindowHost(ILapenshardController controller, LapenshardWindow window)
        : base(controller.Movie, window, BagWindowHost.StageWidth, BagWindowHost.StageHeight)
    {
        this.controller = controller;
        Window = window;
        Window.Opening = Build;
        Window.SlotMembers = controller.SlotMembers;
        Window.ItemAt = ItemIn;
        Window.Hovered = OnHover;
        Window.Filled = CheckDragged;
        Window.SlotDrag = StartSlotDrag;
        for (int i = 0; i < LapenshardWindowState.MostLists; i++)
            Window.Scroll(i).ScrollSpeed = () => Host?.Model.EffectiveUiScrollSpeed ?? UiScrollOptions.DefaultStep;
        Window.WindowDrag = StartWindowDrag;
        Window.WindowDrop = StopWindowDrag;
        Window.CloseAsked = () => Send("onCloseDialog");
        controller.Native = Window;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes =>
        (LapenshardWindow.Width, LapenshardWindow.Height, LapenshardWindow.Width, LapenshardWindow.BarHeight);
    protected override bool BarAt(double x, double y) => Window.HitTest(x, y).Part == LapenPart.Bar;

    protected override string SlotAt(double x, double y) => Window.BindingOf(Window.HitTest(x, y));
    protected override long ItemIn(string binding) => LapenshardSystemController.KeyOf(controller.ItemAt(binding));

    protected override WindowLook? Finds(double x, double y)
    {
        var h = Window.HitTest(x, y);
        bool equip = Window.Tab == LapenshardWindowState.Equip;
        switch (h.Part)
        {
            case LapenPart.Item or LapenPart.Second:
                return new(FingerHit.Target, FingerSpot.Slot, Window.Scroll(h.Part == LapenPart.Item ? 0 : 1).Last > 0 ? LapenshardWindow.SlotStep : 0, Right: equip);
            case LapenPart.Worn: return new(FingerHit.Target, FingerSpot.Slot, Right: Window.IsWorn(h.Index));
            case LapenPart.Source or LapenPart.Next or LapenPart.Line or LapenPart.Result: return new(FingerHit.Target, FingerSpot.Slot);
            case LapenPart.Tab: return new(FingerHit.Target, FingerSpot.Plain);
            // they spend, take off or close: a finger beside them means something else
            case LapenPart.Submit or LapenPart.Take or LapenPart.Close: return new(FingerHit.Risky, FingerSpot.Plain);
            case (>= LapenPart.ItemUp and <= LapenPart.ItemTrack) or (>= LapenPart.SecondUp and <= LapenPart.SecondTrack):
                // a track with nothing to scroll does nothing, but only the arrows are disabled buttons
                var scroll = Window.Scroll(h.Part <= LapenPart.ItemTrack ? 0 : 1);
                return new(Window.Enabled(h) && scroll.Last > 0 ? FingerHit.Target : FingerHit.None, FingerSpot.Handle, Off: !Window.Enabled(h));
            default: return new(FingerHit.None, FingerSpot.Plain);
        }
    }

    void OnHover(LapenHit from, LapenHit to)
    {
        string name = Window.BindingOf(to);
        long item = name != null ? ItemIn(name) : 0;
        if (!NextTooltip(from == to, item) || item == 0 || controller.GetSlotTooltip(name) is not { } tip) return;
        var (x, y) = Window.PlaceOf(to);
        Tooltip(Host.ToAs(tip), x, y, LapenshardWindow.SizeOf(to), LapenshardWindow.SizeOf(to));
    }

    public string TabName(int tab) => TextOf(LapenshardWindowState.TabKeys[tab]);

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }

    // ---- the pad

    static LapenHit HitOf(in PadPart p) => new((LapenPart)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => ((int)LapenPart.Item, Window.IndexOf(0, 0));
    protected override long PadThing(in PadPart p) =>
        (LapenPart)p.Kind is LapenPart.Item or LapenPart.Second ? ItemIn(Window.BindingOf(HitOf(p))) : 0;
    protected override void PadLight(in PadPart p) => Window.Light(HitOf(p), p.MiddleX, p.MiddleY);
    protected override string PadWord(in PadPart p) => (LapenPart)p.Kind switch
    {
        LapenPart.Submit => Window.ButtonOn ? Localize(Window.ButtonLabel) : null,
        LapenPart.Item when Window.Tab == LapenshardWindowState.Equip => Window.LooksFree ? Own("equip") : null,
        LapenPart.Item or LapenPart.Second => Window.LooksFree ? base.PadWord(p) : null,
        LapenPart.Worn => Window.IsWorn(p.Index) ? Common("s_option_category_menu", "more") : null,
        LapenPart.Close => PadOwn("close"),
        _ => base.PadWord(p),
    };

    string Own(string name) => Localize(InventoryController.OfferKey + name);

    protected override void PadPress(in PadPart p, PadMenu menu)
    {
        var on = HitOf(p);
        switch (on.Part)
        {
            case LapenPart.Item when Window.Tab == LapenshardWindowState.Equip: Window.Use(on); break;
            case LapenPart.Worn: if (WornLines(on, menu)) menu.Show(); break;
            case LapenPart.Submit when !Window.IsResult:
                if (!Window.ButtonOn) return;
                var board = Window.Board;
                string label = Localize(Window.ButtonLabel);
                // only what was asked about is paid for
                menu.Ask($"{label}: {board.Name}", Common("s_word_no", "no"), label, () => { if (ReferenceEquals(Window.Board, board)) Window.Click(on); });
                break;
            default: Window.Click(on); break;
        }
    }

    /// <summary>What can be done with a worn lapenshard: its skill on a quick slot, where it has one, and taking it off.</summary>
    bool WornLines(LapenHit on, PadMenu menu)
    {
        if (!Window.IsWorn(on.Index)) return false;
        string slot = Window.BindingOf(on);
        long id = ItemIn(slot);
        Action For(Action act) => () => { if (Window.Tab == LapenshardWindowState.Equip && ItemIn(slot) == id) act(); };
        menu.Begin(controller.ItemAt(slot) is { } item ? Host.Model.Tables.ItemName(item.ItemId) : "");
        if (LapenshardWindowState.KindOfSlot(on.Index) == 1) menu.Add(Own("quick_slot"), For(() => Window.UseWorn(on.Index)));
        menu.Add(Own("take_off"), For(() => Window.TakeOff(on.Index)));
        return true;
    }

    protected override bool PadHasLines(in PadPart p) => false;
    protected override string PadItemSlot(in PadPart p) => null;
    protected override bool PadScroll(in PadPart p, int rows) => Window.ScrollBy((LapenPart)p.Kind, rows);
    protected override bool PadHasTabs => true;
    protected override bool PadTab(int by) => Window.StepTab(by);
}
