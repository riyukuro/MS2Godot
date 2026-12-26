namespace Ms2.Ui.Hud;

public readonly record struct ScrollRect(double X, double Y, double Width, double Height)
{
    public bool Has(double x, double y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
}

/// <summary>From where a text may go on to where, when it takes more lines than the original shows of it.</summary>
public readonly record struct ScrollRoom(double Top, double High);

/// <summary>One of a window's slots: the clip of the movie it is in and where its picture stands.</summary>
public sealed record ScrollPlace(string Clip, ScrollRect Box)
{
    /// <summary>The clip's own slot, which is not a picture of the window.</summary>
    public string Child { get; init; } = "slot";
}

/// <summary>
/// Where the parts of a scroll's window are: the places of its movie, the same in both games. What is not named here the canvas takes from
/// the movie's layout as it is.
/// </summary>
/// <param name="Root">The movie's window.</param>
/// <param name="Pages">The frame of the movie each page stands at.</param>
/// <param name="Submit">The instance name of the button, whose box is <paramref name="Button"/>.</param>
/// <param name="Rooms">Fields that take more than one line, and the room they have for them.</param>
/// <param name="High">What the original centres its window by: its movie is higher than the picture of it.</param>
public sealed record ScrollPlan(ScrollKind Kind, string Movie, string Root, double Width, double Height, double High, ScrollRect Close, string Submit, ScrollRect Button,
    IReadOnlyList<ScrollPlace> Slots, IReadOnlyList<int> Pages, IReadOnlyDictionary<string, ScrollRoom> Rooms)
{
    public const double BarHeight = 43, SlotSize = 60;
    /// <summary>The names of the parts every one of the windows has.</summary>
    public const string CloseName = "m_close", BarName = "m_dragBar", TitleName = "m_title";

    /// <summary>What a layout without the movie's places says before an item is in, about the item, and about what the scroll does.</summary>
    public string EmptyField { get; init; }
    public IReadOnlyList<string> ItemFields { get; init; } = [];
    public IReadOnlyList<string> TaskFields { get; init; } = [];
    /// <summary>Which of them the original writes in red.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
    /// <summary>Two texts on a ground of their own, under each other with <see cref="Arrow"/> between them. They are as high as their text.</summary>
    public IReadOnlyList<string> Boxes { get; init; } = [];
    public string Arrow { get; init; }
    /// <summary>Texts under each other, each as high as it is; the window with <see cref="Grounds"/> and its button goes down with them.</summary>
    public List<string> Flow { get; init; } = [];
    public IReadOnlyList<string> Grounds { get; init; } = [];
    /// <summary>What is between two of those texts and under the last, and where the first ground ends.</summary>
    public const double FlowGap = 10, FlowEnd = 620;

    /// <summary>The clips that show a value of the item as it is and as it will be, one each.</summary>
    public IReadOnlyList<string> Rows { get; init; } = [];
    public const string RowName = "textField", RowBefore = "prevStat", RowAfter = "afterStat";

    static ScrollRect Slot(double x, double y) => new(x, y, SlotSize, SlotSize);
    static ScrollRect Exit(double x) => new(x, 11, 26, 27);

    /// <summary>What a merge has given an item is taken off it again.</summary>
    public static readonly ScrollPlan TakeBack = new(ScrollKind.TakeBack, "uiitemmergerevertdialog", "UIItemMergeRevertDialog", 418, 677, 710, Exit(381), "m_ok", new(116, 626, 186, 54),
        [new("m_slot", Slot(179, 130))], [0, 10], new Dictionary<string, ScrollRoom> { ["m_notify"] = new(258, 48), ["m_warning"] = new(312, 270) })
    {
        EmptyField = "m_notify", ItemFields = ["m_optionBefore"], TaskFields = ["m_warning"], Warnings = ["m_warning"], Boxes = ["m_optionBefore", "m_optionAfter"], Arrow = "m_arrow",
    };

    static readonly Dictionary<string, ScrollRoom> NoRooms = new();

    /// <summary>An item can be traded again.</summary>
    public static readonly ScrollPlan Repack = new(ScrollKind.Repack, "uiitemrepackingscrolldialog", "UIItemRePackingScrollDialog_body", 398, 677, 710, Exit(361), "m_rePacking", new(106, 626, 186, 54),
        [new("m_slot", Slot(169, 83)) { Child = "rePackingItem" }], [0], NoRooms)
    {
        EmptyField = "m_putonMsg", ItemFields = ["m_desc"], TaskFields = ["m_scrollDesc"], Flow = ["m_scrollDesc", "m_desc"], Grounds = ["m_bg", "m_bg2"],
    };

    /// <summary>An item's sockets are opened.</summary>
    public static readonly ScrollPlan Socket = new(ScrollKind.Socket, "uiitemsocketscrolldialog", "UIEnchantScrollDialog_body", 398, 677, 677, Exit(361), "m_action", new(106, 626, 186, 54),
        [new("m_slot", Slot(170, 155)) { Child = "slot" }], [0], NoRooms)
    {
        EmptyField = "m_putonMsg", ItemFields = ["m_successProb", "m_result"], TaskFields = ["m_limit2", "m_desc"],
    };

    /// <summary>An outfit with an item's look is made.</summary>
    public static readonly ScrollPlan Extract = new(ScrollKind.Extract, "uiitemextractionscrolldialog", "uiitemextractionscroll_dialog", 418, 677, 677, Exit(381), "m_ok", new(116, 626, 186, 54),
        [new("m_receipe", Slot(179, 130)), new("m_result", Slot(178.15, 487.1))], [0], NoRooms)
    {
        EmptyField = "m_tfRequire2", ItemFields = ["m_tfRequire2"], TaskFields = ["m_tfRequire"], Warnings = ["m_tfRequire"],
    };

    /// <summary>A badge with a pet's look is made.</summary>
    public static readonly ScrollPlan PetExtract = Extract with { Kind = ScrollKind.PetExtract, Movie = "uipetextractionscrolldialog", Root = "PetExtractionScrollDialog" };

    /// <summary>An item's level is raised at one go.</summary>
    public static readonly ScrollPlan Enchant = new(ScrollKind.Enchant, "uienchantscrolldialog", "UIEnchantScrollDialog_body", 398, 607, 607, Exit(361), "m_enchant", new(106, 556, 186, 54),
        [new("m_slot", Slot(169, 130)) { Child = "enchantItem" }], [0], NoRooms)
    {
        EmptyField = "m_putonMsg", ItemFields = ["m_prop", "m_resultItemName"], TaskFields = ["m_failDesc", "m_limit", "m_desc"], Rows = ["m_resultStat1", "m_resultStat2"],
    };

    public static readonly List<ScrollPlan> All = [TakeBack, Repack, Socket, Extract, PetExtract, Enchant];
}
