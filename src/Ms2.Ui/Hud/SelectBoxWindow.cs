using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>What the window of a box to pick from shows.</summary>
public sealed record SelectBoxBoard
{
    public static readonly SelectBoxBoard Empty = new();
    public const string Title = "$s_selectItemBox_title";
    /// <summary>The slots of the rewards, in the order the server counts them.</summary>
    public IReadOnlyList<string> Rewards { get; init; } = [];
    /// <summary>The rewards' names in the colours of their ranks, for a layout that has room for them.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];
    /// <summary>The picked rewards by their place in <see cref="Rewards"/>.</summary>
    public IReadOnlyList<int> Picked { get; init; } = [];
    /// <summary>How many are to be picked.</summary>
    public int Most { get; init; }
    /// <summary>How many are picked, or what is to be done while none is.</summary>
    public string Text { get; init; } = "";
    public string Label { get; init; } = "";
    /// <summary>The button takes a press: as many are picked as have to be, and the box is still there.</summary>
    public bool On { get; init; }

    public bool Has(int row)
    {
        foreach (int p in Picked) if (p == row) return true;
        return false;
    }
}

/// <summary>The desktop's window of a box to pick from (uiselectitemboxdialog): the rewards in rows of six, the picked ones under them.</summary>
public sealed class SelectBoxWindow : RewardWindow, IRewardWindow<SelectBoxBoard>
{
    public const double Wide = 421, High = 393;
    public const int Columns = 6, ShownRows = 3, ShownTiles = Columns * ShownRows;
    public const double SlotSize = 60, SlotStep = 63, ListX = 9, ListY = 48, PickedY = 274;
    const double BarX = 387, BarWide = 24, Arrow = 25, Track = 136;
    static readonly ScrollRect CloseBox = new(385, 11, 25, 25), Button = new(118, 342, 186, 41), TitleBar = new(3, 0, 380, 43);

    readonly ListScroll list = new();
    public SelectBoxBoard Board { get; private set; } = SelectBoxBoard.Empty;
    /// <summary>A reward is picked, or no longer; the button was pressed.</summary>
    internal Action<int> Pick;
    internal Action Submit;

    public SelectBoxWindow()
    {
        list.Place(BarX, ListY, BarWide, Arrow, Track);
        list.Moved = ListMoved;
    }

    public override double Width => Wide;
    public override double Height => High;
    public override ListScroll List => list;
    protected override ScrollRect ListAt => new(ListX, ListY, BarX + BarWide - ListX, ShownRows * SlotStep);
    public override ScrollRect BarAt => TitleBar;

    public void Show(SelectBoxBoard board)
    {
        Board = board;
        list.SetRows((board.Rewards.Count + Columns - 1) / Columns, ShownRows);
        Showed();
    }

    /// <summary>The reward in a drawn tile, counted from the first row in view; -1 for an empty one.</summary>
    public int RowAt(int shown) => list.First * Columns + shown is var row && row < Board.Rewards.Count ? row : -1;

    public override ScrollRect BoxOf(RewardHit h) => h.Part switch
    {
        RewardPart.Tile => new(ListX + h.Index % Columns * SlotStep, ListY + (h.Index / Columns - list.First) * SlotStep, SlotSize, SlotSize),
        RewardPart.Slot => new(ListX + h.Index * SlotStep, PickedY, SlotSize, SlotSize),
        RewardPart.Button => Button,
        RewardPart.Close => CloseBox,
        _ => default,
    };

    protected override RewardHit PartAt(double x, double y)
    {
        if (Button.Has(x, y)) return new(RewardPart.Button);
        double left = x - ListX, down = y - ListY;
        if (left < 0 || left >= Columns * SlotStep || left % SlotStep >= SlotSize) return default;
        int column = (int)(left / SlotStep);
        if (down >= 0 && down < ShownRows * SlotStep && down % SlotStep < SlotSize)
            return RowAt((int)(down / SlotStep) * Columns + column) is >= 0 and var row ? new(RewardPart.Tile, row) : default;
        return y >= PickedY && y < PickedY + SlotSize && column < Shown ? new(RewardPart.Slot, column) : default;
    }

    /// <summary>How many of the picked ones have a slot under the list.</summary>
    public int Shown => Math.Min(Board.Picked.Count, SelectItemBoxState.SlotCount);

    public override string BindingOf(RewardHit h) => h.Part switch
    {
        RewardPart.Tile when h.Index < Board.Rewards.Count => Board.Rewards[h.Index],
        RewardPart.Slot when h.Index < Shown => Board.Rewards[Board.Picked[h.Index]],
        _ => null,
    };

    protected override bool On(RewardHit h) => h.Part != RewardPart.Button || Board.On;

    protected override void Use(RewardHit h)
    {
        if (h.Part == RewardPart.Tile) Pick(h.Index);
        else Submit();
    }

    internal override void PadPlaces(PadParts into)
    {
        into.Begin(list.First > 0, list.First < list.Last);
        for (int i = 0; i < ShownTiles && RowAt(i) is >= 0 and var row; i++) Place(into, new(RewardPart.Tile, row));
        into.Begin();
        for (int i = 0; i < Shown; i++) Place(into, new(RewardPart.Slot, i));
        into.Begin();
        Place(into, new(RewardPart.Button));
    }
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class SelectBoxWindowHost : RewardWindowHost
{
    public readonly SelectBoxWindow Window;
    readonly SelectItemBoxController controller;

    public SelectBoxWindowHost(SelectItemBoxController controller) : this(controller, new SelectBoxWindow()) { }

    SelectBoxWindowHost(SelectItemBoxController controller, SelectBoxWindow window) : base(controller, window)
    {
        (this.controller, Window) = (controller, window);
        (window.Pick, window.Submit) = (controller.Pick, controller.OnOk);
        controller.Native = window;
    }

    protected override (int Kind, int Index) PadFirst => ((int)RewardPart.Tile, Window.List.First * SelectBoxWindow.Columns);
    protected override string WordOf(RewardHit h) => h.Part == RewardPart.Button ? Window.Board.Label : PadOwn(Window.Board.Has(h.Index) ? "take" : "choose");
    protected override string QuestionOf(RewardHit h) => h.Part == RewardPart.Button ? $"{Window.Board.Label}: {string.Join(", ", Window.Board.Picked.Select(i => PadMenu.Plain(Window.Board.Names[i])))}" : null;
    protected override object AskedOf(RewardHit h) => string.Join(',', Window.Board.Picked);

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }
}
