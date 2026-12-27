using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>
/// The desktop's windows of the boxes that open before the player's eyes (uiitemgachaboxdialog, uiitemlulluboxdialog, uiitempetboxdialog):
/// the machine or the box with what came out over it, what can come out, the two buttons that open one or ten, and the check boxes.
/// </summary>
public sealed class OpenBoxWindow : RewardWindow, IRewardWindow<OpenBoxBoard>
{
    /// <summary>The sizes the movies place themselves by.</summary>
    public const int CapsuleWide = 700, CapsuleHigh = 930, BoxWide = 606, BoxHigh = 659;
    /// <summary>
    /// The height of the stage each window needs to have all its parts on it as it stands (<see cref="UiController.MinStage"/>): the
    /// capsule machine its whole height, Lulu's box its ground with a third row of items, the pet box the button under two rows of pets.
    /// The client's smallest stage at the full UI option is 1032 high (1280 x 720), so all is on it there; on the lower stages of an
    /// interface size above 100 % the buttons and the cross would be under the window's edge, so it is drawn smaller there (deviation).
    /// </summary>
    public const int CapsuleStage = CapsuleHigh, LulluStage = 890, PetStage = 1030;
    public const int Columns = 8, LeastRows = 2, MostRows = 3;
    public const double Pitch = 66, RowPitch = 70, SlotSize = 60;

    /// <summary>The machine on its window, the opening in it its items go by behind, and their rows' own place.</summary>
    public const double MachineX = 50, MachineY = 414;
    public static readonly ScrollRect Glass = new(MachineX + 70.8, MachineY + 54, 457.6, 65.1);
    public const double RowX = MachineX - 379, RowY = MachineY + 55, RowStep = 65;
    /// <summary>The picture of the Lullu and the pet box's window; the box stands over it.</summary>
    public const double GroundY = 363.65;
    /// <summary>Where the clip of what came out stands on a capsule machine and on the others.</summary>
    public const double CapsuleResultX = MachineX + 25.95, CapsuleResultY = MachineY - 86.35, BoxResultX = 32, BoxResultY = -84;
    /// <summary>The band with the pets that came out, from the edge of a stage of <see cref="CardsWide"/>.</summary>
    public const double CardsX = -655, CardsY = 120, CardsWide = 1920;

    // the buttons
    public const int One = 0, Ten = 1, Skip = 2, Pays = 3, Coins = 4, Break = 5, Styles = 6, Guide = 7, CloseCards = 8;
    /// <summary>The slots of what came out count from here, those of what can come out from 0.</summary>
    public const int Results = 1000;

    readonly OpenBoxFilm film;
    readonly ListScroll scroll = new();
    internal new Action<bool> Open;
    internal Action<bool> SetSkip, SetPays;
    internal Action<OpenBoxLink> Link;
    internal Action CardsAway, Resized;
    int seen;

    public OpenBoxBoard Board { get; private set; }
    public OpenBoxFilm Film => film;
    public bool Capsule => Board.Kind == OpenBoxKind.Capsule;

    public OpenBoxWindow(OpenBoxKind kind, OpenBoxFilm film)
    {
        this.film = film;
        Board = new OpenBoxBoard { Kind = kind };
        scroll.Moved = ListMoved;
        if (kind != OpenBoxKind.Capsule) PlaceList();
    }

    public void Show(OpenBoxBoard board)
    {
        double high = Height;
        Board = board;
        if (!Capsule) PlaceList();
        if (Height != high) Resized?.Invoke();
        Showed();
    }

    // ---- where things are

    /// <summary>Rows of the items that show: a Lullu box makes room for a third.</summary>
    public int ShownRows => Board.Kind == OpenBoxKind.Lullu ? RowsOf(Board.Items.Count) : LeastRows;
    static int RowsOf(int items) => Math.Clamp(Lines(items), LeastRows, MostRows);
    static int Lines(int items) => (items + Columns - 1) / Columns;
    /// <summary>How far up a Lullu box stands for its third row: by what the list is higher than 0x8c (FUN_140e9cde0 @0x140e9cde0).</summary>
    public static int RaisedBy(int items) => RowsOf(items) > LeastRows ? (int)RowsHigh(MostRows) - 0x8c : 0;
    static double RowsHigh(int rows) => rows * RowPitch - 10;

    public double ItemsHigh => RowsHigh(ShownRows);
    double ItemsX => Board.Kind == OpenBoxKind.Lullu && Lines(Board.Items.Count) > MostRows ? 36 : 42;
    public const double ItemsY = 528;
    double ChecksY => ItemsY + ItemsHigh + 6;
    double ButtonsY => Board.Kind == OpenBoxKind.Pet ? 704 : ChecksY + 41;
    public double GroundHigh => ItemsHigh + 0x10d;
    bool HasBar => !Capsule && (Board.Bar || scroll.Last > 0);

    void PlaceList()
    {
        scroll.Place(568, ItemsY, 10, 0, ItemsHigh - 9);
        scroll.SetRows(Lines(Board.Items.Count), ShownRows);
    }

    public override double Width => Capsule ? 704 : BoxWide;
    public override double Height => Capsule ? 907 : Math.Max(GroundY + GroundHigh, Board.Kind == OpenBoxKind.Pet ? CardsY + 716 : 0);
    public override ListScroll List => HasBar ? scroll : null;
    protected override ScrollRect ListAt => new(ItemsX, ItemsY, Columns * Pitch, ItemsHigh);
    public override ScrollRect BarAt => Capsule ? new(2.95, -16.55, 700, 200) : new(0, 30, 600, 430);

    protected override bool Solid(double x, double y) => Capsule
        ? y >= 601 || y >= 118 && x >= MachineX && x < MachineX + 602
        : y >= GroundY && y < GroundY + GroundHigh;

    /// <summary>The place a machine's row of items has in its clip in a frame, null while it is out of sight. The rows follow each other
    /// round without a gap.</summary>
    public static double? RowAt(int row, double frame)
    {
        double f = frame % 900;
        return row switch
        {
            0 => f < 360 ? f * 910 / 359 : null,
            1 => f is >= 180 and < 720 ? -455 + (f - 180) * 1365 / 539 : null,
            _ => f >= 539 ? -455 + (f - 539) * 910 / 360 : null,
        };
    }

    /// <summary>Which of the ten is the <paramref name="i"/>-th that came out, on the clip they stand in; one alone stands in the middle.</summary>
    static double ResultX(int i, int count) => count == 1 ? 174 - 79 : -37 - 19 + 66 * i;
    const double ResultY = 103 + 21;

    public override ScrollRect BoxOf(RewardHit h) => h.Part switch
    {
        RewardPart.Close => Capsule ? new(659, 706, 38, 38) : new(561, 428, 38, 38),
        RewardPart.Slot when h.Index >= Results => new((Capsule ? CapsuleResultX : BoxResultX) + ResultX(h.Index - Results, Board.Result.Count),
            (Capsule ? CapsuleResultY : BoxResultY) + ResultY, SlotSize, SlotSize),
        RewardPart.Slot when Capsule => new(RowX + (RowAt(h.Index / OpenBoxBoard.CapsuleBag, film.RowsFrame) ?? -10000) + h.Index % OpenBoxBoard.CapsuleBag * RowStep, RowY, SlotSize, SlotSize),
        RewardPart.Slot => new(ItemsX + h.Index % Columns * Pitch, ItemsY + (h.Index / Columns - scroll.First) * RowPitch, SlotSize, SlotSize),
        RewardPart.Button => h.Index switch
        {
            One => new(Capsule ? 184 : 135, Capsule ? 796.05 : ButtonsY, 168, 54),
            Ten => new(Capsule ? 352 : 303, Capsule ? 796.05 : ButtonsY, 168, 54),
            Skip => new(Capsule ? 30 : 39, Capsule ? 866 : ChecksY - 4, 250, 31),
            Pays => new(307, ChecksY - 4, 250, 31),
            Coins => new(552, 856, 125, 42),
            Break => new(9, 430, 28, 29),
            Styles => new(42, 430, 28, 29),
            Guide => new(517, 428, 38, 38),
            _ => new(CardsX + 875, CardsY + (Board.Cards.Count == 1 ? 362 : 661.75), 168, 54),
        },
        _ => default,
    };

    /// <summary>The button is there.</summary>
    public bool Has(int button) => button switch
    {
        One or Ten or Skip => true,
        Pays => Board.Pays != null,
        Coins => Board.Coins,
        Break => Board.Break,
        Styles => Board.Styles,
        Guide => Board.Guide,
        _ => Board.Cards.Count > 0 && film.Since >= CloseCardsFrom,
    };
    /// <summary>The frame the band's button comes in.</summary>
    const int CloseCardsFrom = 79;
    double CardsHigh => 160 * (Board.Cards.Count == 1 ? 2.706 : 4.575);

    protected override RewardHit PartAt(double x, double y)
    {
        if (Board.Cards.Count > 0 && y >= CardsY && y < CardsY + CardsHigh)
            return Has(CloseCards) && BoxOf(new(RewardPart.Button, CloseCards)).Has(x, y) ? new(RewardPart.Button, CloseCards) : new(RewardPart.Body);
        for (int i = One; i < CloseCards; i++) if (Has(i) && BoxOf(new(RewardPart.Button, i)).Has(x, y)) return new(RewardPart.Button, i);
        for (int i = 0; ResultShown(i); i++) if (BoxOf(new(RewardPart.Slot, Results + i)).Has(x, y)) return new(RewardPart.Slot, Results + i);
        if (Capsule)
        {
            if (!Glass.Has(x, y) || y >= RowY + SlotSize) return default;
            for (int row = 0; row < 3; row++)
            {
                if (RowAt(row, film.RowsFrame) is not { } at) continue;
                double on = x - RowX - at;
                int i = (int)Math.Floor(on / RowStep);
                if (i is >= 0 and < OpenBoxBoard.CapsuleBag && on - i * RowStep < SlotSize && row * OpenBoxBoard.CapsuleBag + i < Board.Items.Count)
                    return new(RewardPart.Slot, row * OpenBoxBoard.CapsuleBag + i);
            }
            return default;
        }
        if (!ListAt.Has(x, y)) return default;
        int cell = ((int)((y - ItemsY) / RowPitch) + scroll.First) * Columns + (int)((x - ItemsX) / Pitch);
        return cell < Board.Items.Count && BoxOf(new(RewardPart.Slot, cell)).Has(x, y) ? new(RewardPart.Slot, cell) : default;
    }

    /// <summary>The item has come in: ten do so one after another.</summary>
    bool ResultShown(int i) => film.Since >= 0 && i < Board.Result.Count && (Board.Result.Count == 1 || film.Since >= 3 * (i + 1));

    public override string BindingOf(RewardHit h) => h.Part != RewardPart.Slot ? null
        : h.Index >= Results ? h.Index - Results < Board.Result.Count ? Board.Result[h.Index - Results].Slot : null
        : h.Index < Board.Items.Count ? Board.Items[h.Index] : null;

    protected override bool On(RewardHit h) => h.Part != RewardPart.Button || Has(h.Index) && h.Index switch
    {
        One or Ten => film.Ready,
        Skip or Pays => Capsule || film.Ready,
        _ => true,
    };

    protected override void Use(RewardHit h)
    {
        switch (h.Index)
        {
            case One or Ten: Open(h.Index == Ten); break;
            case Skip: SetSkip(!Board.Skip); break;
            case Pays: SetPays(Board.Pays == false); break;
            case CloseCards: CardsAway(); break;
            default: Link(LinkOf(h.Index)); break;
        }
    }

    public static OpenBoxLink LinkOf(int button) => button switch { Coins => OpenBoxLink.Coins, Break => OpenBoxLink.Break, Styles => OpenBoxLink.Styles, _ => OpenBoxLink.Guide };

    // ---- the film

    /// <summary>The machine's lights and items never stand still.</summary>
    public override bool Counting => Capsule || film.Counts || base.Counting;
    /// <summary>A box that opens goes on behind a hidden window: its press is still to be sent and answered.</summary>
    public override bool Idles => !film.Counts && !base.Counting;

    public override void Advance(double dt)
    {
        base.Advance(dt);
        bool ready = film.Ready;
        if (!film.Advance(dt)) return;
        bool came = seen < CloseCardsFrom && film.Since >= CloseCardsFrom;
        seen = film.Since;
        Mark(ready == film.Ready && !came ? RewardDirty.Motion : RewardDirty.Motion | RewardDirty.Buttons);
        PartsMoved();
    }

    internal override void PadPlaces(PadParts into)
    {
        void Button(int i) { if (Has(i)) Place(into, new(RewardPart.Button, i)); }
        into.Begin();
        if (Board.Cards.Count > 0)
        {
            Button(CloseCards);
            return;
        }
        for (int i = 0; ResultShown(i); i++) Place(into, new(RewardPart.Slot, Results + i));
        if (!Capsule)
        {
            into.Begin();
            for (int i = scroll.First * Columns; i < Math.Min(Board.Items.Count, (scroll.First + ShownRows) * Columns); i++) Place(into, new(RewardPart.Slot, i));
        }
        into.Begin();
        for (int i = One; i < CloseCards; i++) Button(i);
    }
}

/// <summary>One of those windows on the stage of the dialogs.</summary>
public sealed class OpenBoxWindowHost : RewardWindowHost
{
    public readonly OpenBoxWindow Window;
    readonly IOpenBox box;

    public OpenBoxWindowHost(UiController controller, IOpenBox box) : this(controller, box, new OpenBoxWindow(box.Kind, box.Film)) { }

    OpenBoxWindowHost(UiController controller, IOpenBox box, OpenBoxWindow window) : base(controller, window)
    {
        (this.box, Window) = (box, window);
        (window.Open, window.SetSkip, window.SetPays, window.Link, window.CardsAway) = (box.Open, box.SetSkip, box.SetPays, box.Link, box.CloseCards);
        window.Resized = Resize;
        box.Native = window;
    }

    protected override bool Spends(RewardHit h) => h.Index is OpenBoxWindow.One or OpenBoxWindow.Ten;
    protected override (int Kind, int Index) PadFirst => ((int)RewardPart.Button, OpenBoxWindow.One);
    protected override string WordOf(RewardHit h) => h.Index switch
    {
        OpenBoxWindow.One or OpenBoxWindow.Ten => Localize(OpenBoxTexts.Open(box.Kind, h.Index == OpenBoxWindow.Ten)),
        OpenBoxWindow.Skip => PadOwn(Window.Board.Skip ? "take" : "choose"),
        OpenBoxWindow.Pays => PadOwn(Window.Board.Pays == true ? "take" : "choose"),
        OpenBoxWindow.CloseCards => Localize(OpenBoxTexts.CardsAway),
        _ => PadOwn("open"),
    };
    protected override string QuestionOf(RewardHit h) => Spends(h) ? $"{PadMenu.Plain(Window.Board.Title)}: {WordOf(h)}" : null;
    protected override string TextTip(RewardHit h) => h.Part != RewardPart.Button ? null : Spends(h) ? box.ButtonTip(h.Index == OpenBoxWindow.Ten)
        : OpenBoxTexts.TipOf(box.Kind, h.Index) is { } key && Localize(key) is { Length: > 0 } text ? text : null;

    public override void Release()
    {
        if (box.Native == Window) box.Native = null;
    }
}

/// <summary>The words the movies put on their buttons.</summary>
public static class OpenBoxTexts
{
    internal static string Of(UiHost host, string key) => host.Player.Translate?.Invoke(key) ?? key;
    public const string CardsAway = "$s_common_close";
    /// <summary>What a refusal says: the words the client has for the boxes it opens by the stack (uiitemmultiopenboxdialog.cpp).</summary>
    public static string Refusal(int result) => result switch
    {
        Net.Packets.ItemBoxResult.ResultFailed => "s_err_cannot_open_multi_itembox_inventory_fail",
        Net.Packets.ItemBoxResult.ResultInventoryFull => "s_err_cannot_open_multi_itembox_inventory",
        _ => null,
    };
    public static string Open(OpenBoxKind kind, bool ten) => kind switch
    {
        OpenBoxKind.Capsule => ten ? "$s_itemgacha_dialog_multi_open" : "$s_itemgacha_dialog_single_open",
        OpenBoxKind.Lullu => ten ? "$s_item_lullubox_multi_open" : "$s_item_lullubox_single_open",
        _ => ten ? "$s_item_petbox_multi_open" : "$s_item_petbox_single_open",
    };
    public static string Skip(OpenBoxKind kind) => kind switch
    {
        OpenBoxKind.Capsule => "$s_itemgacha_dialog_show_effect", OpenBoxKind.Lullu => "$s_item_lullubox_checkbox_dont_show_effect", _ => "$s_item_petbox_checkbox_dont_show_effect",
    };
    /// <summary>What the Lullu box's other buttons say while the mouse is on them.</summary>
    internal static string TipOf(OpenBoxKind kind, int button) => kind != OpenBoxKind.Lullu ? null : button switch
    {
        OpenBoxWindow.Skip => "$s_item_lullubox_checkbox_dont_show_effect_tooltip",
        OpenBoxWindow.Break => "$s_item_lullubox_item_break_tooltip",
        OpenBoxWindow.Styles => "$s_item_lullubox_style_shop_tooltip",
        _ => null,
    };
    public const string Break = "$s_inventory_item_break", Styles = Coins, Guide = "$s_common_web_guide";
    public const string Pays = "$s_item_lullubox_checkbox_auto_pay_box", Coins = "$s_itemgacha_dialog_coinshop_open";
}
