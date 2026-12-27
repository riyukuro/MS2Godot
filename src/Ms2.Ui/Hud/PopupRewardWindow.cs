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

public enum PopupRewardPart { None, Body, Bar, Close, Up, Down, Thumb, Track, Reset, Info, Slot }

/// <summary>The detail window of the finder's weekly reward (uidungeonpopuprewarddialog): the counts, the gauge and the steps with their
/// items, and the button that starts the week's count again.</summary>
public sealed class PopupRewardWindow : PlainWindow<PopupRewardModel>
{
    public readonly PopupRewardPlaces At;

    public PopupRewardWindow(PopupRewardPlaces places, PopupRewardModel model = null) : base(model)
    {
        At = places;
        Model.CentredSize = (Width, Height);
    }

    public override double Width => At?.Width ?? 0;
    public override double Height => At?.Height ?? 0;
    public override double BarHeight => At.BarHeight;
    public ChatRect SlotBox(int i) => At.Slot(Model.Steps[i].X);

    protected override void Lay(PlaceList into)
    {
        for (int i = 0; i < Model.Steps.Count; i++) Put(into, (int)PopupRewardPart.Slot, i, SlotBox(i));
        if (At.Info.W > 0) Put(into, (int)PopupRewardPart.Info, 0, At.Info, pad: false);
        if (Model.ResetVisible) Put(into, (int)PopupRewardPart.Reset, 0, At.Reset, !Model.ResetEnabled);
        Put(into, (int)PopupRewardPart.Close, 0, At.Close);
    }

    protected override void Click(PlaceHit hit, bool shift) { if (hit.Part == (int)PopupRewardPart.Reset) Model.AskReset(); }
    public override string SlotOf(PlaceHit hit) =>
        hit.Part == (int)PopupRewardPart.Slot && hit.Index < Model.Steps.Count ? Model.Steps[hit.Index].Binding : null;

    static readonly PressSounds sounds = PressSounds.Of((PopupRewardPart.None, "no part"), (PopupRewardPart.Body, "the window's picture"),
        (PopupRewardPart.Bar, "the title bar"), (PopupRewardPart.Up, "no list"), (PopupRewardPart.Down, "no list"),
        (PopupRewardPart.Thumb, "no list"), (PopupRewardPart.Track, "no list"), (PopupRewardPart.Slot, "an item that is only looked at"));
    public override PressSounds Sounds => sounds;

    public override (int Part, int Index) PadFirst => (Model.Steps.Count > 0 ? (int)PopupRewardPart.Slot : WindowPart.Close, 0);
}

public sealed class PopupRewardWindowHost(DungeonPopupRewardController controller, PopupRewardPlaces places, PopupRewardModel model = null)
    : PlainWindowHost<PopupRewardWindow, PopupRewardModel>(controller, new(places, model));
