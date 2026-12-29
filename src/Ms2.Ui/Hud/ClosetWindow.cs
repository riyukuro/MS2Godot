using Ms2.Avm2.Flash;
using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum ClosetSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Tab, Add, Help, Layer, Key, Item, Clear, PutOn, Save, LayerRow, Rename }

/// <summary>The wardrobe for a mouse, in the places of the original's. The right button on a tab gives it another name.</summary>
public sealed class ClosetWindow : PlacedWindow
{
    public const double Wide = 669, High = 353.95, TabX = 12, TabY = 49, TabWide = 122, TabHigh = 32, TabStep = 123, AddWide = 74, HelpX = 634, HelpY = 54, HelpSize = 22, LayerX = 16.8, LayerY = 84.85, LayerWide = 153.95, LayerHigh = 30,
        KeyX = 559, KeyY = 85, KeyWide = 91.95, SlotX = 140, SlotY = 136, SlotSize = 66, StepX = 72, StepY = 73, ButtonY = 294, ButtonHigh = 42, ClearX = 16, ClearWide = 106, PutOnX = 342, SaveX = 497, ButtonWide = 156,
        RowStep = 26, MenuWide = 140, MenuY = TabY + TabHigh, LayersY = LayerY + LayerHigh + 1, CloseX = 632.85, CloseY = 10.1;
    public const int Columns = 7;

    static readonly PressSounds sounds = PressSounds.Of(
        (ClosetSpot.None, "nothing"), (ClosetSpot.Body, "the panel"), (ClosetSpot.Bar, "the title bar"), (ClosetSpot.Item, "an item's tooltip"), (ClosetSpot.Help, "a sign with a tooltip"));

    public ClosetView View { get; }
    /// <summary>The tab whose choices are open, -1 for none.</summary>
    public int Menu { get; private set; } = -1;
    public bool LayersOpen { get; private set; }

    public ClosetWindow(ClosetView view)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () =>
        {
            if (Menu >= view.Tabs.Count) Menu = -1;
            LayersOpen &= view.CanLayer;
            Relay(PlacedMarks.All & ~PlacedMarks.Own);
        };
        view.Back = Back;
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 42;
    public override PressSounds Sounds => sounds;
    public static double XOfTab(int tab) => TabX + tab * TabStep;
    public static (double X, double Y) SlotAt(int group) => (SlotX + group % Columns * StepX, SlotY + group / Columns * StepY);
    public static double RowsHigh(int rows) => rows * RowStep;

    protected override void Lay(PlaceList into)
    {
        void Put(ClosetSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, FingerHit finger = FingerHit.Target) => into.Add((int)part, index, x, y, w, h, thing, off, finger, true);
        into.Begin();
        for (int i = 0; i < View.Tabs.Count; i++) Put(ClosetSpot.Tab, i, XOfTab(i), TabY, TabWide, TabHigh);
        if (View.CanAdd) Put(ClosetSpot.Add, 0, XOfTab(View.Tabs.Count), TabY, AddWide, TabHigh);
        Put(ClosetSpot.Help, 0, HelpX, HelpY, HelpSize, HelpSize);
        Put(ClosetSpot.Layer, 0, LayerX, LayerY, LayerWide, LayerHigh, 0, !View.CanLayer);
        Put(ClosetSpot.Key, 0, KeyX, KeyY, KeyWide, LayerHigh);
        for (int g = 0; g < ClosetView.Count; g++)
            if (View[g] is { } item && SlotAt(g) is var (x, y)) Put(ClosetSpot.Item, g, x, y, SlotSize, SlotSize, item.Item.Data.Id);
        Put(ClosetSpot.Clear, 0, ClearX, ButtonY, ClearWide, ButtonHigh, 0, !View.CanClear);
        Put(ClosetSpot.PutOn, 0, PutOnX, ButtonY, ButtonWide, ButtonHigh);
        Put(ClosetSpot.Save, 0, SaveX, ButtonY, ButtonWide, ButtonHigh);
        Put(ClosetSpot.Close, 0, CloseX, CloseY, 26, 27);
        if (LayersOpen)
        {
            into.Above(false);
            for (int i = 0; i < View.Layers; i++) Put(ClosetSpot.LayerRow, i, LayerX, LayersY + i * RowStep, LayerWide, RowStep);
        }
        else if (Menu >= 0)
        {
            into.Above(false);
            Put(ClosetSpot.Rename, 0, XOfTab(Menu), MenuY, MenuWide, RowStep);
        }
    }

    // the key field takes the next key from its press until the next press on anything else
    protected override void PressBegins(PlaceHit on)
    {
        if ((ClosetSpot)on.Part == ClosetSpot.Key) View.AskKey(); else View.LeaveKey();
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((ClosetSpot)hit.Part)
        {
            case ClosetSpot.Tab: View.PickTab(hit.Index); break;
            case ClosetSpot.Add: View.Add(); break;
            case ClosetSpot.Layer: Open(-1, !LayersOpen); break;
            case ClosetSpot.LayerRow: Open(-1, false); View.PickLayer(hit.Index); break;
            case ClosetSpot.Clear: View.Clear(); break;
            case ClosetSpot.PutOn: View.PutOn(); break;
            case ClosetSpot.Save: View.Save(); break;
            case ClosetSpot.Rename: int tab = Menu; Open(-1, false); View.Rename(tab); break;
        }
    }

    public override bool HasRightClick(PlaceHit hit) => (ClosetSpot)hit.Part == ClosetSpot.Tab;
    /// <summary>The right button chooses the tab as the left one does, and what can be done with it opens under it.</summary>
    protected override void RightClick(PlaceHit hit, double x, double y)
    {
        View.PickTab(hit.Index);
        Open(hit.Index, false);
    }

    void Open(int menu, bool layers)
    {
        (Menu, LayersOpen) = (menu, layers);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    protected override bool CloseOver()
    {
        if (Menu < 0 && !LayersOpen) return false;
        Open(-1, false);
        return true;
    }

    // ---- the pad

    public override (int Part, int Index) PadFirst => LayersOpen ? ((int)ClosetSpot.LayerRow, Math.Min(View.Layer, View.Layers - 1)) : Menu >= 0 ? ((int)ClosetSpot.Rename, 0) : ((int)ClosetSpot.PutOn, 0);
    public override string PadWord(PlaceHit hit) => (ClosetSpot)hit.Part is ClosetSpot.Item or ClosetSpot.Help ? null : "ok";
    public override bool HasTabs => View.Tabs.Count > 1;
    public override bool StepTab(int by)
    {
        int next = Math.Clamp(View.Current + by, 0, View.Tabs.Count - 1);
        if (next == View.Current) return false;
        View.PickTab(next);
        return true;
    }
}

/// <summary>The wardrobe drawn by the engine, on the stage of the dialogs.</summary>
public sealed class ClosetWindowHost : PlacedWindowHost
{
    public readonly ClosetWindow Window;

    public ClosetWindowHost(UiController controller, ClosetView view, Action released) : this(controller, new ClosetWindow(view), released) { }

    ClosetWindowHost(UiController controller, ClosetWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    const int TipOverLeft = 5;
    static string HintOf(ClosetSpot part) => part switch
    {
        ClosetSpot.Help => ClosetView.HelpHint, ClosetSpot.Key => ClosetView.KeyHint, ClosetSpot.Clear => ClosetView.ClearHint, ClosetSpot.PutOn => ClosetView.PutOnHint, ClosetSpot.Save => ClosetView.SaveHint,
        _ => null,
    };
    protected override void ShowTooltip(in Place at)
    {
        var part = (ClosetSpot)at.Part;
        if (part == ClosetSpot.Item && Window.View.SlotTip(at.Index) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
        else if (part == ClosetSpot.Tab) TextTooltip(Window.View.Tabs[at.Index], at.X, at.Y, at.Width, at.Height, TipOverLeft);
        else if (HintOf(part) is { } hint) TextTooltip(Localize(hint), at.X, at.Y, at.Width, at.Height, TipOverLeft);
    }

    protected override bool PadHasLines(in PadPart p) => (ClosetSpot)p.Kind == ClosetSpot.Tab;
    protected override void PadLines(in PadPart p, PadMenu menu)
    {
        if (!PadHasLines(p)) return;
        int tab = p.Index;
        menu.Title = Window.View.Tabs[tab];
        menu.Add(Localize(ClosetView.RenameLabel), () => Window.View.Rename(tab));
    }
}
