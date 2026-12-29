using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>What the window that opens a stack of boxes shows.</summary>
public sealed record MultiOpenBoard(string Binding, string Count)
{
    public static readonly MultiOpenBoard Empty = new(null, "");
    public const string Message = "$s_ItemBox_MultiOpen_progress";
}

/// <summary>The desktop's window that opens a stack of boxes (uiitemmultiopenboxdialog): the box, how many are open, and the button that stops it.</summary>
public sealed class MultiOpenWindow : RewardWindow, IRewardWindow<MultiOpenBoard>
{
    public const double Wide = 358, High = 254;
    public const double SlotScale = 1.4;
    static readonly ScrollRect Slot = new(141, 26, 60 * SlotScale, 60 * SlotScale), Button = new(126, 203, 105, 41);

    public MultiOpenBoard Board { get; private set; } = MultiOpenBoard.Empty;
    internal Action Cancel;

    public override double Width => Wide;
    public override double Height => High;
    /// <summary>The movie's title bar is the whole window.</summary>
    public override ScrollRect BarAt => new(0, 0, Width, Height);

    public void Show(MultiOpenBoard board)
    {
        Board = board;
        Showed();
    }

    public override ScrollRect BoxOf(RewardHit h) => h.Part switch { RewardPart.Slot => Slot, RewardPart.Button => Button, _ => default };
    protected override RewardHit PartAt(double x, double y) => Button.Has(x, y) ? new(RewardPart.Button) : Slot.Has(x, y) ? new(RewardPart.Slot) : default;
    public override string BindingOf(RewardHit h) => h.Part == RewardPart.Slot ? Board.Binding : null;
    protected override void Use(RewardHit h) => Cancel();
    /// <summary>The box lies in the movie's title bar and lets the mouse through to it.</summary>
    protected override bool Holds(RewardHit h) => h.Part == RewardPart.Slot;

    internal override void PadPlaces(PadParts into)
    {
        into.Begin();
        if (Board.Binding != null) Place(into, new(RewardPart.Slot));
        into.Begin();
        Place(into, new(RewardPart.Button));
    }
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class MultiOpenWindowHost : RewardWindowHost
{
    public readonly MultiOpenWindow Window;
    readonly ItemMultiOpenBoxController controller;

    public MultiOpenWindowHost(ItemMultiOpenBoxController controller) : this(controller, new MultiOpenWindow()) { }

    MultiOpenWindowHost(ItemMultiOpenBoxController controller, MultiOpenWindow window) : base(controller, window)
    {
        (this.controller, Window) = (controller, window);
        window.Cancel = () => Send("OnCancel");
        controller.Native = window;
    }

    protected override bool Spends(RewardHit h) => false;
    protected override (int Kind, int Index) PadFirst => ((int)RewardPart.Button, 0);
    protected override string WordOf(RewardHit h) => Localize("$s_common_cancel");

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }
}
