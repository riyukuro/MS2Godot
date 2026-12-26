using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>One step of the weekly reward: the count it needs, its place along the gauge, whether the count is reached and the slot of
/// its first item (null without an item).</summary>
public readonly record struct PopupRewardStep(string Count, double X, bool ShowBg, bool Reached, string Binding);

/// <summary>What the weekly reward's detail window shows.</summary>
public sealed class PopupRewardModel : PlainModel
{
    readonly List<PopupRewardStep> steps = new();
    public string Weekly { get; private set; } = "";
    public string Daily { get; private set; } = "";
    public bool DailyVisible { get; private set; }
    /// <summary>The gauge's width in the movie's pixels: the place of the last step that is reached.</summary>
    public double Gauge { get; private set; } = 1;
    public IReadOnlyList<PopupRewardStep> Steps => steps;
    public bool ResetVisible { get; private set; }
    /// <summary>False from the reset's request until its answer.</summary>
    public bool ResetEnabled { get; private set; } = true;
    /// <summary>The reset button's press.</summary>
    public Action AskReset = () => { };

    public void Set(string weekly, string daily, bool dailyVisible, double gauge, IEnumerable<PopupRewardStep> rows)
    {
        (Weekly, Daily, DailyVisible, Gauge) = (weekly ?? "", daily ?? "", dailyVisible, gauge);
        steps.Clear();
        steps.AddRange(rows);
        Changed(PlainDirty.Content | PlainDirty.Rows);
    }

    public void SetReset(bool visible, bool enabled)
    {
        (ResetVisible, ResetEnabled) = (visible, enabled);
        Changed(PlainDirty.Look | PlainDirty.Values);
    }
}

/// <summary>Where a version's picture has the window's parts, from the picture's top left corner.</summary>
/// <param name="StepsX">The point the steps' places along the gauge count from.</param>
/// <param name="CountBlock">Whether the picture shows the block with the counts beside the steps.</param>
/// <param name="Info">The info button on that block; empty without the block.</param>
public sealed record PopupRewardPlaces(double Width, double Height, double BarHeight, ChatRect Close, ChatRect Reset, double StepsX, double StepsY, bool CountBlock, ChatRect Info = default)
{
    /// <summary>The movie sets a step's clip here on the reward panel, before the step's own place.</summary>
    public const double ClipX = 0x58, ClipY = 0x66;
    /// <summary>The slot on the step's clip.</summary>
    const double SlotX = -30, SlotY = -86;
    public ChatRect Slot(double x) => new(StepsX + ClipX + x + SlotX, StepsY + ClipY + SlotY, SlotGrid.Slot, SlotGrid.Slot);
}

public enum PopupRewardPart { None, Panel, Bar, Close, ScrollUp, ScrollDown, ScrollThumb, ScrollTrack, Reset, Info, Slot }

/// <summary>The detail window of the finder's weekly reward (uidungeonpopuprewarddialog): the counts, the gauge and the steps with their
/// items, and the button that starts the week's count again.</summary>
public sealed class PopupRewardWindow(PopupRewardPlaces places, PopupRewardModel model = null) : PlainWindow<PopupRewardModel>(model)
{
    public readonly PopupRewardPlaces At = places;
    public override (double Width, double Height) Extent => (At.Width, At.Height);
    public override (double Width, double Height) BarExtent => (At.Width, At.BarHeight);
    public ChatRect SlotBox(int i) => At.Slot(Model.Steps[i].X);

    public override PlainHit HitTest(double x, double y)
    {
        if (x < 0 || y < 0 || x >= At.Width || y >= At.Height) return default;
        if (At.Close.Has(x, y)) return new(Close);
        if (y < At.BarHeight) return new(Bar);
        if (Model.ResetVisible && At.Reset.Has(x, y)) return new((int)PopupRewardPart.Reset);
        if (At.Info.Has(x, y)) return new((int)PopupRewardPart.Info);
        for (int i = 0; i < Model.Steps.Count; i++)
            if (SlotBox(i).Has(x, y)) return new((int)PopupRewardPart.Slot, i);
        return new(Panel);
    }

    protected override bool TakesOwn(PlainHit hit) =>
        hit.Part == (int)PopupRewardPart.Reset && Model.ResetVisible && Model.ResetEnabled || hit.Part == (int)PopupRewardPart.Info;
    protected override void Click(PlainHit hit) { if (hit.Part == (int)PopupRewardPart.Reset) Model.AskReset(); }
    public override string SlotOf(PlainHit hit) =>
        hit.Part == (int)PopupRewardPart.Slot && hit.Index < Model.Steps.Count ? Model.Steps[hit.Index].Binding : null;
    protected override void Refreshed(PlainDirty what) { if ((what & (PlainDirty.Rows | PlainDirty.Values)) != 0) HoverAgain(); }

    static readonly PressSounds PartSounds = PressSounds.Of((PopupRewardPart.None, "no part"), (PopupRewardPart.Panel, "the window's picture"),
        (PopupRewardPart.Bar, "the title bar"), (PopupRewardPart.ScrollUp, "no list"), (PopupRewardPart.ScrollDown, "no list"),
        (PopupRewardPart.ScrollThumb, "no list"), (PopupRewardPart.ScrollTrack, "no list"), (PopupRewardPart.Slot, "an item that is only looked at"));
    public override PressSounds Sounds => PartSounds;

    public override void PadPlaces(PadParts into)
    {
        into.Begin();
        into.Add(PopupRewardPart.Close, 0, At.Close.X, At.Close.Y, At.Close.W, At.Close.H);
        if (Model.ResetVisible) into.Add(PopupRewardPart.Reset, 0, At.Reset.X, At.Reset.Y, At.Reset.W, At.Reset.H);
        if (At.Info.W > 0) into.Add(PopupRewardPart.Info, 0, At.Info.X, At.Info.Y, At.Info.W, At.Info.H);
        for (int i = 0; i < Model.Steps.Count; i++)
            if (SlotBox(i) is var b) into.Add(PopupRewardPart.Slot, i, b.X, b.Y, b.W, b.H);
    }
    public override PlainHit PadFirst => Model.Steps.Count > 0 ? new((int)PopupRewardPart.Slot) : new(Close);
}

public sealed class PopupRewardWindowHost(DungeonPopupRewardController controller, PopupRewardPlaces places, PopupRewardModel model = null)
    : PlainWindowHost<PopupRewardWindow, PopupRewardModel>(controller, new(places, model))
{
    protected override ChatRect SlotBox(PlainHit hit) => Window.SlotBox(hit.Index);
}
