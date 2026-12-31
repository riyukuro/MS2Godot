using Ms2.Ui.Hud;
using Ms2.Ui.Pad;

namespace Ms2.Ui.Shop;

public enum PlayHelpSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Button, Icon, Bait }

/// <summary>The small window beside someone who fishes or plays, for a mouse, in the places of the original's.</summary>
public sealed class SystemShopWindow : PlacedWindow
{
    public const double Wide = 260, High = 214, LowHigh = 108, FromTop = 42, ButtonX = 51, ButtonY = 64, ButtonStep = 35, ButtonWide = 158, ButtonHigh = 31, IconX = 216, IconY = 104, IconSize = 32,
        BaitX = 5, BaitY = 137, SlotX = BaitX + 174, SlotY = BaitY + 11, SlotSize = 50;

    static readonly PressSounds sounds = PressSounds.Of((PlayHelpSpot.None, "nothing"), (PlayHelpSpot.Body, "the panel"), (PlayHelpSpot.Bar, "the ground, which is dragged"),
        (PlayHelpSpot.Icon, "a sign that only explains"), (PlayHelpSpot.Bait, "an item, which is only dragged"));

    public SystemShopView View { get; }
    /// <summary>The bait leaves its place with the mouse.</summary>
    public Action BaitDrag = static () => { };
    /// <summary>What it shows was filled anew.</summary>
    public Action Filled = static () => { };

    public SystemShopWindow(SystemShopView view)
    {
        View = view;
        (view.CentredSize, view.Top) = ((Wide, High), FromTop);
        view.Moved = () => { Relay(PlacedMarks.All); Filled(); };
    }

    /// <summary>The bait is with the mouse: its place looks empty.</summary>
    public bool Dragged { get; private set; }
    public void SetDragged(bool on) { if (on == Dragged) return; Dragged = on; Mark(PlacedMarks.All); }

    public override double Width => Wide;
    public override double Height => View.HasBait ? High : LowHigh;
    public override double BarHeight => Height;
    public override PressSounds Sounds => sounds;
    /// <summary>The sign of the time that goes on stands beside the button it belongs to.</summary>
    public double SignY => IconY - (View.Fishing ? 0 : ButtonStep);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < 2; i++) if (View.HasButton(i)) into.Add((int)PlayHelpSpot.Button, i, ButtonX, ButtonY + i * ButtonStep, ButtonWide, ButtonHigh);
        if (View.Goes) into.Add((int)PlayHelpSpot.Icon, 0, IconX, SignY, IconSize, IconSize, pad: false);
        if (View.HasBait) into.Add((int)PlayHelpSpot.Bait, 0, SlotX, SlotY, SlotSize, SlotSize, View.Bait?.Item.ItemId ?? 0);
    }

    protected override void Click(PlaceHit hit, bool shift) { if ((PlayHelpSpot)hit.Part == PlayHelpSpot.Button) View.Press(hit.Index); }

    protected override bool PulledAway(PlaceHit part)
    {
        if ((PlayHelpSpot)part.Part != PlayHelpSpot.Bait || View.Bait == null) return false;
        BaitDrag();
        return true;
    }

    public override (int Part, int Index) PadFirst => ((int)PlayHelpSpot.Button, 0);
}

/// <summary>That window on the stage of the dialogs. The place of its bait has the name of the movie's, so that a bait of the bag is dropped on it the same way.</summary>
public sealed class SystemShopWindowHost : PlacedWindowHost
{
    public readonly SystemShopWindow Window;
    readonly SystemShopController controller;

    public SystemShopWindowHost(SystemShopController c, SystemShopView view, Action released) : this(c, new SystemShopWindow(view), released) { }

    SystemShopWindowHost(SystemShopController c, SystemShopWindow window, Action released) : base(c.Movie, window)
    {
        (controller, Window) = (c, window);
        window.BaitDrag = () => StartSlotDrag(controller.TypeName);
        window.Filled = CheckDragged;
        Join(window.View, released);
    }

    protected override bool Fits => true;

    protected override void ShowTooltip(in Place at)
    {
        var tip = (PlayHelpSpot)at.Part switch
        {
            PlayHelpSpot.Bait => Window.View.TipOf(Window.View.Bait),
            PlayHelpSpot.Icon => controller.GetTooltip([]),
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }

    protected override bool PadHasLines(in PadPart p) => (PlayHelpSpot)p.Kind == PlayHelpSpot.Bait && Window.View.Bait != null;
    protected override void PadLines(in PadPart p, PadMenu menu)
    {
        if (!PadHasLines(p)) return;
        menu.Title = Window.View.NameOf(Window.View.Bait);
        menu.Add(Localize(PetUseView.TakeLabel), () => Window.View.Choose(0));
    }

    protected override void Dragged(string binding) => Window.SetDragged(binding != null);
    protected override string SlotAt(double x, double y) => (PlayHelpSpot)Window.HitTest(x, y).Part == PlayHelpSpot.Bait ? controller.TypeName : null;
    protected override long ItemIn(string binding) => binding == controller.TypeName ? Window.View.Bait?.Item.ItemId ?? 0 : 0;
}
