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

    /// <summary>The room for the title in its field: as far as the close button, and as much shorter on the other side. A long title is
    /// made smaller there and does not go on under the button; the middle, and with it a short title, stays where it is.</summary>
    public (double Left, double Width) TitleRoom(double left, double width)
    {
        double over = Math.Max(0, left + width - (Close.X - TitleGap));
        return (left + over, width - 2 * over);
    }
    public const double TitleGap = 2;
    /// <summary>Whether a field of the window's own clip is its title: some of the movies do not name it, and it begins beside the close button.</summary>
    public bool IsTitle(string name, double top) => name == TitleName || name == null && top < Close.Y + Close.Height;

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
    /// <summary>A text that takes the height it needs, and the one under it, which goes down with it and with <see cref="Grounds"/> and the button.</summary>
    public string Grows { get; init; }
    public string Sinks { get; init; }
    /// <summary>What is between them once the first has more lines than the layout has room for.</summary>
    public const double GrowGap = 15;

    /// <summary>The clips that show a value of the item as it is and as it will be, one each.</summary>
    public IReadOnlyList<string> Rows { get; init; } = [];
    public const string RowName = "textField", RowBefore = "prevStat", RowAfter = "afterStat";

    // ---- a window whose parts are in a clip of its own on the root, and what the scroll takes besides itself

    /// <summary>The movie's clip with the slots and most of the texts, at the root's corner, and the frame each page stands at in it.</summary>
    public string Inner { get; init; }
    public IReadOnlyList<int> InnerPages { get; init; } = [];
    /// <summary>Where that clip stands on the root.</summary>
    public (double X, double Y) InnerAt { get; init; }
    /// <summary>The clip of <see cref="Inner"/> with the gauge that shows how full the item would be (<see cref="ScrollGauge"/>).</summary>
    public string Gauge { get; init; }
    /// <summary>The clips of light that run over the window, the page they run on, and which of them plays once when that page comes.</summary>
    public IReadOnlyList<(string Clip, int Page, bool Once)> Shines { get; init; } = [];
    /// <summary>The clip the slots are in.</summary>
    public string SlotRoot => Inner ?? Root;
    /// <summary>The materials stand in a row in the middle, after the window's own slots: their upper edge, 0 without materials.</summary>
    public double NeedsY { get; init; }
    public const int MostNeeds = 5;
    const double NeedStep = 80;
    /// <summary>The first of the clips for a material: its slot stands <see cref="NeedInset"/> into it.</summary>
    public const string NeedClip = "m_require1";
    public const double NeedInset = 10;
    /// <summary>How many: the field and the row of steps under it; empty where one is used at a time.</summary>
    public ScrollRect CountField { get; init; }
    public ScrollRect CountStep { get; init; }
    public bool Counts => CountField.Width > 0;
    public const double CountPitch = 40;
    public const string CountName = "m_inputCount", CountButtons = "m_btnCounts", CountButton = "m_min";
    /// <summary>What is added to the count by the buttons between the first, which sets the least, and the last, which sets the most.</summary>
    public static readonly int[] CountSteps = [0, 1, 10, 100, 0];
    /// <summary>The words on these buttons, as the movie labels them.</summary>
    public static readonly string[] StepWords = ["$s_msgbox_min", "$s_msgbox_addsome1", "$s_msgbox_addsome2", "$s_msgbox_addsome3", "$s_msgbox_max"];

    /// <summary>What the window draws at places of its own, or only where it is asked for.</summary>
    static readonly HashSet<string> Placed = ["m_require1", "m_require2", "m_require3", "m_require4", "m_require5", CountName, CountButtons, "m_debugAddMax", "m_debugAdd10"];
    public bool Places(string name) => name != null && Inner != null && Placed.Contains(name);

    /// <summary>Where the slot stands of all the window has now.</summary>
    public ScrollRect SlotAt(int slot, int slots)
    {
        if (slot < Slots.Count) return Slots[slot].Box;
        int needs = slots - Slots.Count;
        return new(Width / 2 - NeedStep * needs / 2 + NeedStep * (slot - Slots.Count) + NeedInset, NeedsY, SlotSize, SlotSize);
    }

    public ScrollRect CountStepAt(int i) => CountStep with { X = CountStep.X + i * CountPitch };

    // ---- a window that shows the item's values, and two sets of them to choose from

    /// <summary>What the pages of the movie have in them and don't show.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Hidden { get; init; } = [];
    public bool Hides(int page, string name) => name != null && page < Hidden.Count && Hidden[page].Contains(name);
    /// <summary>The page on which some of the parts stand further down than the movie has them, and by how much.</summary>
    public int MovedPage { get; init; } = -1;
    public IReadOnlyDictionary<string, double> Moved { get; init; } = new Dictionary<string, double>();
    /// <summary>The last of the pages they are moved on, when there are more.</summary>
    public int MovedTo { get; init; } = -1;
    public double MovedBy(int page, string name) =>
        MovedPage >= 0 && page >= MovedPage && page <= Math.Max(MovedPage, MovedTo) && name != null ? Moved.GetValueOrDefault(name) : 0;

    /// <summary>The box with the values, its clip, the symbol of a set and of a lock; the second set stands <see cref="SetStep"/> under the first.</summary>
    public ScrollRect Values { get; init; }
    public bool ShowsValues => Values.Width > 0;
    public string ValuesClip { get; init; }
    public string SetSymbol { get; init; }
    public string LockSymbol { get; init; }
    public double SetStep { get; init; }
    /// <summary>The clips the window draws by itself.</summary>
    public IReadOnlyList<string> OwnClips { get; init; } = [];
    /// <summary>A lock stands before its value; its picture is a pixel larger on the left and at the top.</summary>
    public const double LockSize = 24, LockX = 16.35, LockHigh = 22;
    /// <summary>The second slot is for something that goes in with the item, not for what comes of it.</summary>
    public bool Beside { get; init; }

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
        Grows = "m_limit", Sinks = "m_desc", Grounds = ["m_bg", "m_bg2"],
    };

    /// <summary>Items are made of others, as many as the player says.</summary>
    public static readonly ScrollPlan Exchange = new(ScrollKind.Exchange, "uiitemexchangescrolldialog", "UIItemExchangeScrollDialog", 418, 697, 697, Exit(381), "m_ok", new(96, 646, 226, 50),
        [new("m_receipe", Slot(179, 95)), new("m_exchange", Slot(180, 500))], [0], NoRooms)
    {
        Inner = "UIItemExchangeScrollDialog_scroll_exchange", InnerPages = [0], NeedsY = 216, CountField = new(110, 348, 200, 30), CountStep = new(110, 382, 39, 28),
        TaskFields = ["m_event"],
    };
    /// <summary>The same of a scroll that takes nothing but itself.</summary>
    public static readonly ScrollPlan Alone = Exchange with
    {
        Height = 557, Button = Exchange.Button with { Y = 506 }, Slots = [new("m_receipe", Slot(179, 95)), new("m_exchange", Slot(178.2, 368))], Pages = [10], InnerPages = [10], NeedsY = 0,
        CountField = new(110, 216, 200, 30), CountStep = new(110, 250, 39, 28),
    };
    /// <summary>An item becomes another one.</summary>
    public static readonly ScrollPlan Upgrade = Exchange with
    {
        Kind = ScrollKind.Upgrade, Slots = [new("m_recipe", Slot(181, 115)), new("m_exchange", Slot(180, 487.1))], Pages = [0, 0], CountField = default, CountStep = default,
        Inner = "UIItemExchangeScrollDialog_scroll_upgrade", InnerPages = [0, 10], NeedsY = 300, EmptyField = "m_notify", TaskFields = ["m_warning", "m_event"], Warnings = ["m_warning"],
    };

    const string Keeper = "m_ingredientSlot";
    /// <summary>An item's attributes are rolled anew, and the player chooses between the old and the new ones. The last page is that of a pet,
    /// which has a slot for what keeps some of them.</summary>
    public static readonly ScrollPlan Remake = new(ScrollKind.Remake, "uiitemremakescrolldialog", "UIItemRemakeScrollDialog", 398, 677, 677, Exit(361), "m_confirm", new(106, 626, 186, 54),
        [new("m_slot", Slot(169, 130)), new(Keeper, Slot(170, 258))], [0, 5, 10, 15, 5], NoRooms)
    {
        Hidden =
        [
            ["m_itemName", "m_topNotice", Keeper], ["m_noticePuton", "m_limit", Keeper], ["m_noticePuton", "m_limit", "m_desc", Keeper], ["m_noticePuton", "m_limit", "m_desc", Keeper],
            ["m_noticePuton", "m_limit"],
        ],
        MovedPage = PetPage, Moved = new Dictionary<string, double> { ["m_slot"] = -30, ["m_itemName"] = -30, ["m_topNotice"] = -25, ["m_option"] = 52 },
        Values = new(8, 282, 382, 148), SetStep = 142, ValuesClip = "m_option", OwnClips = ["m_option", "__id1_", "__id2_"], Beside = true,
        SetSymbol = "UIItemRemakeScrollDialog_btn_itemoption_scroll", LockSymbol = "UIItemRemakeScrollDialog_btn_unlock",
        EmptyField = "m_noticePuton", TaskFields = ["m_topNotice", "m_limit", "m_desc", "m_bottomNotice"],
    };
    public const int PetPage = 4;

    /// <summary>The training of a pet: the pet, how far it would come, and that it has come that far.</summary>
    public static readonly ScrollPlan PetTraining = new(ScrollKind.PetTraining, "uiitempettrainingdialog", "UIItemPetTrainingDialog", 424, 559, 559, Exit(387), "m_confirm", new(118, 508, 186, 54),
        [new("m_petSlot", Slot(181.5, 242)) { Child = "m_slot" }], [0, 0, 0, 0], NoRooms)
    {
        Inner = "UIItemPetTrainingDialog_fla.PetTraning_3", InnerAt = (39.5, 188), InnerPages = [0, 34, 54, 74],
        MovedPage = 1, MovedTo = TrainedPage, Moved = new Dictionary<string, double> { ["m_petSlot"] = -43 },
        Gauge = "m_gaugeBar", Shines = [("m_trainingEffect", TrainedPage, true), ("m_completeEffect", TrainedPage, false)],
        OwnClips = ["m_body"], EmptyField = ChooseText, TaskFields = ["m_trainingItemName", "m_trainingExpDesc", TrainedText],
    };
    /// <summary>The pages of that window: no pet, a pet, its training asked for, trained. The two texts have no name in the movie.</summary>
    public const int ChosenPage = 1, TrainingPage = 2, TrainedPage = 3;
    public const string ChooseText = "choose", TrainedText = "trained";

    public static readonly List<ScrollPlan> All = [TakeBack, Repack, Socket, Extract, PetExtract, Enchant, Exchange, Alone, Upgrade, Remake, PetTraining];
}
