using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>What the item preview shows beside the figure.</summary>
public sealed record PreviewBoard
{
    public static readonly PreviewBoard Empty = new();
    public const string Title = "$s_itempreview_title";
    public const int PoseCount = 3;
    /// <summary>The item's slot and its name in the colour of its rank.</summary>
    public string Slot { get; init; }
    public string Name { get; init; } = "";
    /// <summary>What is said about the item under the figure.</summary>
    public string Message { get; init; } = "";
    /// <summary>There is a character, a pet, a mount or a piece of furniture to turn.</summary>
    public bool Figure { get; init; }
    public bool Poses { get; init; }
    public int Pose { get; init; }
    public IReadOnlyList<ItemPreviewController.SkinChoice> Skins { get; init; } = [];
    public int Skin { get; init; }
}

/// <summary>The desktop's window of the item preview (uiitempreviewdialog): the figure, the item at its shoulder, and under it the skin
/// colours and the poses.</summary>
public sealed class PreviewWindow : RewardWindow, IRewardWindow<PreviewBoard>
{
    /// <summary><see cref="High"/> counts the picture that stands out over the window's top, as the place of the window does.</summary>
    public const double Wide = 474, High = 712, Body = 701;
    public const double FigureX = 19, FigureY = 70, FigureWide = 436, FigureHigh = 610, SkinStep = 40, PoseStep = 42;
    static readonly ScrollRect CloseBox = new(434, 16, 26, 27), TitleBar = new(0, 0, 470, 50), ItemBox = new(393, 72, 60, 60),
        FigureBox = new(FigureX, FigureY, FigureWide, FigureHigh), FirstSkin = new(28, 638, 38, 36), FirstPose = new(175, 630, 40, 44);
    /// <summary>The two pictures of a mouse, which say how the figure is turned and brought nearer.</summary>
    public static readonly ScrollRect TurnHint = new(32, 87, 58, 63), WheelHint = new(32, 158, 58, 52);

    public PreviewBoard Board { get; private set; } = PreviewBoard.Empty;
    internal Action<int> PickPose, PickSkin;

    public PreviewWindow(Action<string, object[]> say) => Grip = new FigureGrip(say);

    public override double Width => Wide;
    public override double Height => Body;
    public override ScrollRect BarAt => TitleBar;

    public void Show(PreviewBoard board)
    {
        Board = board;
        Showed();
    }

    public override ScrollRect BoxOf(RewardHit h) => h.Part switch
    {
        RewardPart.Close => CloseBox,
        RewardPart.Slot => ItemBox,
        RewardPart.Tile => FirstSkin with { X = FirstSkin.X + h.Index * SkinStep },
        RewardPart.Button => FirstPose with { X = FirstPose.X + h.Index * PoseStep },
        RewardPart.Figure => FigureBox,
        _ => default,
    };

    int Poses => Board.Poses ? PreviewBoard.PoseCount : 0;

    protected override RewardHit PartAt(double x, double y)
    {
        if (ItemBox.Has(x, y) && Board.Slot != null) return new(RewardPart.Slot);
        for (int i = 0; i < Poses; i++) if (BoxOf(new(RewardPart.Button, i)).Has(x, y)) return new(RewardPart.Button, i);
        for (int i = 0; i < Board.Skins.Count; i++) if (BoxOf(new(RewardPart.Tile, i)).Has(x, y)) return new(RewardPart.Tile, i);
        return Board.Figure && FigureBox.Has(x, y) ? new(RewardPart.Figure) : default;
    }

    public override string BindingOf(RewardHit h) => h.Part == RewardPart.Slot ? Board.Slot : null;

    protected override void Use(RewardHit h)
    {
        if (h.Part == RewardPart.Tile) PickSkin(h.Index);
        else PickPose(h.Index);
    }

    public override string PressSound(double x, double y) =>
        HitTest(x, y).Part == RewardPart.Figure && (TurnHint.Has(x, y) || WheelHint.Has(x, y)) ? UiSound.ButtonClick : base.PressSound(x, y);

    internal override void PadPlaces(PadParts into)
    {
        into.Begin();
        Place(into, new(RewardPart.Slot));
        into.Begin();
        for (int i = 0; i < Board.Skins.Count; i++) Place(into, new(RewardPart.Tile, i));
        into.Begin();
        for (int i = 0; i < Poses; i++) Place(into, new(RewardPart.Button, i));
    }
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class PreviewWindowHost : RewardWindowHost
{
    public readonly PreviewWindow Window;
    readonly ItemPreviewController controller;

    public PreviewWindowHost(ItemPreviewController controller) : this(controller, new PreviewWindow((name, args) => controller.OnCallback(name, args))) { }

    PreviewWindowHost(ItemPreviewController controller, PreviewWindow window) : base(controller, window)
    {
        (this.controller, Window) = (controller, window);
        (window.PickPose, window.PickSkin) = (controller.PickPose, controller.PickSkin);
        controller.Native = window;
    }

    protected override (int Kind, int Index) PadFirst => ((int)RewardPart.Slot, 0);
    protected override string WordOf(RewardHit h) => PadOwn("choose");
    protected override bool Spends(RewardHit h) => false;

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }
}
