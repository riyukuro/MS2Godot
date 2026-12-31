using Ms2.Formats.World;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// The furnishing palette on a phone. Two states: a strip at the edge of the screen with the piece in the hand, the ones placed last and
/// the button of the list, which leaves the middle of the screen free to build in; and the list over the whole screen, with the types,
/// the categories, the search and the details of the chosen piece. What the lists hold comes from
/// <see cref="UgcCubePaletteDialogController"/>, and a tap reports to its <see cref="UgcCubePaletteDialogController.OnCallback"/> what a
/// click in the original's window does: there is no rule of its own here, and nothing is bought here either. Placing a piece is what buys it, by the
/// build mode's own button and with its own question.
/// PhoneFurnitureWindow.List.cs has the list.
/// </summary>
public sealed partial class PhoneFurnitureWindow : PhoneTradeWindow
{
    /// <summary>The open list's width at the size the layout is given in.</summary>
    public const int LayoutWidth = 2826;
    /// <summary>The smallest side of a piece's picture, in millimetres.</summary>
    public const double PieceMm = 9;
    /// <summary>At most so many of the pieces placed last are on the strip.</summary>
    public const int RecentMost = 8;
    const string TitleKey = "$s_construct_help_item_select";
    const string OwnKey = "$s_ms2godot_furniture_";
    const double MoneySeconds = 0.25, SearchSeconds = 0.3, CountSeconds = 0.5;

    /// <summary>The signs of undo and redo, which the client has no pictures of.</summary>
    public const string UndoPicture = "undo", RedoPicture = "redo";
    /// <summary>The least width of their buttons.</summary>
    public const double StepMm = 7;
    static readonly string ListPicture = PhoneHouseWindow.ToolPicture(HomeMenuDialogController.AllTools[0], false, false);
    static string CoinOf(int kind, int itemId, bool red) => kind == 1 ? PhoneBagWindow.MesoPicture : ShopController.CurrencyIcon(kind, itemId, red).Icon is { Length: > 0 } s ? s : null;
    string Coin(int kind, int itemId) => CoinOf(kind, itemId, Data?.IsFeatureEnabled(Feature.RedMerat) == true);

    /// <summary>The pictures the window needs, loaded before it opens.</summary>
    public static readonly string[] Pictures = new[] { ListPicture, UndoPicture, RedoPicture, PhoneBagWindow.MesoPicture, PhoneBagWindow.MeratPicture }
        .Concat(new[] { false, true }.SelectMany(red => new[] { 3, 9, 10 }.Select(k => CoinOf(k, 0, red)))).Distinct().ToArray();

    /// <summary>What the picture of a piece is made of. A piece that shows the same is not drawn again.</summary>
    public readonly record struct Picture(string Icon, bool Locked, string Sale, string Count);

    readonly UgcCubePaletteDialogController controller;
    readonly int side, types;

    /// <summary>The strip, there while the list is closed.</summary>
    public PhoneArea Strip { get; }
    public PhoneArea Details { get; }
    /// <summary>The row over the pieces: the order, what is left out, and the main category.</summary>
    public PhoneArea Filters { get; }
    public PhoneArea Goods { get; }
    public PhoneArea Categories { get; }
    public PhoneArea Types { get; }

    /// <summary>The list opened or closed.</summary>
    public Action OpenChanged = () => { };
    /// <summary>The search field takes or loses the keyboard; what is written in it.</summary>
    public Action<bool> FocusSearch = _ => { };
    public Action<string> WriteSearch = _ => { };

    protected override PhoneArea SheetArea => Details;
    protected override UiModel Data => controller.Model;
    string Own(string name) => T(OwnKey + name);
    string Title0 => PhoneMarkup.Text(T(TitleKey));

    public PhoneFurnitureWindow(PhoneKit kit, UgcCubePaletteDialogController controller) : base(kit)
    {
        this.controller = controller;
        side = Math.Max(M.S(322), M.Button + 2 * M.CellGap);
        Types = AddArea("types", Inside.Right - side, side, true);
        Details = AddArea("details", Inside.X, M.S(734), true);
        types = Details.Box.Right + M.Gap;
        Filters = AddArea("filters", types, Types.Box.X - M.Gap - types);
        Goods = AddArea("goods", types, Types.Box.X - M.Gap - types, true);
        Categories = AddArea("categories", types, Math.Max(M.S(316), M.Button + 2 * M.CellGap), true);
        Strip = AddArea("strip", 0, 0);
        (Filters.Look, Strip.Look) = (PhoneLook.None, PhoneLook.None);
        CloseEdges = Types.Box;
        int whole = Types.Box.X - M.Gap - types, half = (whole - M.Gap) / 2;
        MoneyEdges = new PhoneRect(types, Inside.Y, half, Inside.H);
        SearchEdges = new PhoneRect(MoneyEdges.Right + M.Gap, Inside.Y, types + whole - MoneyEdges.Right - M.Gap, Inside.H);
        Reveal();
    }

    /// <summary>The words that wait for the translator.</summary>
    public void Start()
    {
        SearchHint = PhoneMarkup.Text(T("$s_ugc_cube_palette_dialog_search_item"));
        SetTitle(Title0, Kit.Font.Shape(ListPicture) > 0 ? ListPicture : null);
        MarkAll();
    }

    // ---- open and closed

    public bool Open { get; private set; }
    public override bool Dims => Open;
    protected override bool Framed => Open;
    protected override PhoneRect NoteBeside => Open || Strip.Hidden ? base.NoteBeside : Strip.Box;
    protected override PhoneRect Covers => Open ? Window : Away ? default : Strip.Box;

    bool away;
    /// <summary>The strip gives way to something else that is open.</summary>
    public bool Away { get => away; set { if (away == value) return; away = value; if (!value) backAt = Clock(); Reveal(); Mark(Strip); if (!Open) TouchedChanged?.Invoke(); } }

    void Reveal()
    {
        Strip.Hidden = Open || Away || Strip.Box.Empty;
        foreach (var a in new[] { Bar, Details, Filters, Goods, Types }) a.Hidden = !Open;
        Categories.Hidden = !Open || controller.SubCategories.Count == 0;
    }

    /// <summary>So long after the strip has come back undo and redo take no tap: they then stand where the list's button "use" was, or beside a
    /// question's "yes", and a finger that taps once more means that.</summary>
    const double StepsRest = 0.8;
    double backAt = double.NegativeInfinity;

    void OwnTap(Action step) { if (Clock() - backAt >= StepsRest) step(); }

    public void OpenList(bool open)
    {
        if (Open == open) return;
        if (!open) { LeaveSearch(); ClosePopup(); }
        Lose();
        Hush();
        Open = open;
        Reveal();
        if (open) { Edges(); toChosen = true; moneyWait = 0; }
        else backAt = Clock();
        MarkAll();
        TouchedChanged?.Invoke();
        OpenChanged();
    }

    protected override void AskClose() => OpenList(false);

    /// <summary>The key of the build mode's end: it steps back in the open list first; false when that is closed.</summary>
    public bool StepsBack()
    {
        if (!Open) return false;
        Back();
        return true;
    }

    /// <summary>The window is gone from its stage.</summary>
    public void Closed() => Rest();

    // it has no bag inside
    protected override void BagChanged() { }
    protected override void BagTurned() { }
    protected override void BagSlotChanged(int slot) { }
    protected override void BagLost() { }

    // ---- what the controller says

    public void ControlsChanged()
    {
        Reveal();
        if (!Open) return;
        ClosePopup();
        Edges();
        Mark(Filters);
        Mark(Categories);
        Mark(Types);
        Mark(Goods);
    }

    public void ListChanged(bool show)
    {
        recentOld = true;
        if (!searching && controller.Filter.Text is var text && (text ?? "") != written) ShowText(text ?? "");
        if (show) toChosen = true;
        Mark(Strip);
        Mark(Goods);
        Mark(Details);
    }

    public void RowSelected()
    {
        Mark(Goods);
        Mark(Details);
    }

    public void PreviewChanged()
    {
        sheetTab = 0;
        Mark(Strip);
        Mark(Goods);        // the amounts of what is in the hand changed with it
        Mark(Details);
    }

    public void RecentChanged() { recentOld = true; Mark(Strip); }
    /// <summary>There is something to undo or to redo, or no longer.</summary>
    public void StepsChanged() => Mark(Strip);

    /// <summary>The first row in sight, from 0.</summary>
    public int FirstRow => Open && rowPitch > 0 ? (Goods.List.Scroll.Offset + rowPitch / 2) / rowPitch * columns : 0;

    // ---- what is in the hand

    UgcCube hand;
    (int Placed, int Have) handCounts;
    (long Stock, long Placed, int Plot, UgcCube Hand) countedFrom;
    double countWait;
    readonly List<UgcCube> recent = new();
    bool recentOld = true;

    /// <summary>Called each frame. Nothing is made while nothing changed.</summary>
    public void Tick(double dt)
    {
        if (searchWait > 0 && (searchWait -= dt) <= 0) Search();
        if (controller.Holder?.Selected is var now && !ReferenceEquals(now, hand)) { hand = now; recentOld = true; countWait = 0; Mark(Strip); }
        if ((countWait -= dt) <= 0)
        {
            countWait = CountSeconds;
            // a piece that someone else placed or took away tells nobody
            var from = controller.Ctx is { } c ? (c.Stock?.Revision ?? 0, c.PlacedRevision?.Invoke() ?? 0, c.PlotMode?.Invoke() ?? 0, hand) : default;
            if (from != countedFrom)
            {
                countedFrom = from;
                var counts = hand == null ? default : (hand.StockAndPlacedCount, hand.OwnedCount);
                if (counts != handCounts) { handCounts = counts; Mark(Strip); if (Open) { Mark(Details); Mark(Goods); } }
            }
        }
        if (Open && (moneyWait -= dt) <= 0) { moneyWait = MoneySeconds; WatchMoney(); }
    }

    static int Free(CubePreview p) => p.Have - p.Placed;

    void ReadRecent()
    {
        if (!recentOld) return;
        recentOld = false;
        recent.Clear();
        foreach (var c in controller.Recent())
        {
            if (hand != null && c.ItemId == hand.ItemId) continue;
            recent.Add(c);
            if (recent.Count == RecentMost) break;
        }
    }

    // ---- the strip

    /// <summary>The side of a piece's picture.</summary>
    public int Piece => Math.Max(M.S(176), (int)Math.Ceiling(PieceMm * M.Screen.Dpi / 25.4));
    public int StripHeight => Piece + 2 * M.Gap;
    int WordsWide => M.S(420);
    int LeastWords => M.S(220);
    int StepWidth => Math.Max(M.Button, (int)Math.Ceiling(StepMm * M.Screen.Dpi / 25.4));
    /// <summary>The strip's width with the piece in the hand, <paramref name="words"/> beside it, undo and redo, and so many others.</summary>
    int StripWidth(int words, int others, bool steps = true) => M.Gap + 2 * (Piece + M.Gap) + (steps ? 2 * (StepWidth + M.Gap) : 0) + (words > 0 ? words + M.Gap : 0) + others * (Piece + M.Gap);

    readonly List<PhoneRect> taken = new();
    PhoneRect room;
    bool mirrored;
    /// <summary>The strip's button for the list is at the side of the thumb that has the buttons.</summary>
    public bool Mirrored { get => mirrored; set { if (mirrored == value) return; mirrored = value; Mark(Strip); } }

    /// <summary>The screen's room for the strip, and what stands in it.</summary>
    public void Place(PhoneRect room, IReadOnlyList<PhoneRect> taken)
    {
        this.room = room;
        this.taken.Clear();
        this.taken.AddRange(taken);
        if (PlaceStrip()) Mark(Strip);
    }

    /// <summary>True when it has another place. It marks nothing: a mark while the strip is built would wait for a frame that never comes.</summary>
    bool PlaceStrip()
    {
        ReadRecent();
        var box = StripRoom(room, taken, StripHeight, StripWidth(0, 0), StripWidth(LeastWords, Math.Min(3, recent.Count)), StripWidth(WordsWide, recent.Count), M.Gap, StripWidth(0, 0, steps: false));
        // no empty room at its end
        if (!box.Empty)
        {
            var (steps, words, others) = Shares(box.W);
            int w = StripWidth(words, others, steps);
            box = new PhoneRect(Math.Clamp(room.X + room.W / 2 - w / 2, box.X, box.Right - w), box.Y, w, box.H);
        }
        if (box == Strip.Box) return false;
        Strip.Box = box;
        Reveal();
        if (!Open) TouchedChanged?.Invoke();
        return true;
    }

    /// <summary>What of the strip's width the words and how many other pieces have. Only where nothing else fits it goes without undo and redo.</summary>
    (bool Steps, int Words, int Others) Shares(int width)
    {
        if (width < StripWidth(0, 0)) return (false, 0, Math.Clamp((width - StripWidth(0, 0, steps: false)) / (Piece + M.Gap), 0, recent.Count));
        int left = width - StripWidth(0, 0);
        int others = Math.Clamp((left - LeastWords - M.Gap) / (Piece + M.Gap), 0, recent.Count);
        int words = left - others * (Piece + M.Gap) - M.Gap;
        return words >= LeastWords ? (true, Math.Min(words, WordsWide), others) : (true, 0, Math.Clamp(left / (Piece + M.Gap), 0, recent.Count));
    }

    /// <summary>The lowest place in the middle of a room, clear of what is taken: first one that is wide enough for the words and some
    /// pieces, in the lower part of the screen only, then the narrowest one of use, and last one of the width
    /// <paramref name="bare"/>. Without any it stands at the bottom, over what is there: without it nothing can be chosen.</summary>
    public static PhoneRect StripRoom(PhoneRect room, IReadOnlyList<PhoneRect> taken, int height, int least, int good, int most, int gap, int bare = 0)
    {
        int top = Math.Min(room.Bottom - height, room.Bottom - room.H * 45 / 100);
        foreach (int wide in new[] { Math.Min(good, room.W), Math.Min(least, room.W), Math.Min(bare > 0 ? bare : least, room.W) })
            for (int y = room.Bottom - height; y >= top;)
            {
                if (Widest(y) is { W: var w } free && w >= wide)
                {
                    w = Math.Min(w, most);
                    return new PhoneRect(Math.Clamp(room.X + room.W / 2 - w / 2, free.X, free.Right - w), y, w, height);
                }
                // up to where the highest of what is in the way at this height ends
                int next = int.MinValue;
                foreach (var t in taken) if (Meets(t, y)) next = Math.Max(next, t.Y - gap - height);
                y = Math.Min(next, y - 1);
            }
        int narrow = Math.Min(good, room.W);
        return new PhoneRect(room.X + (room.W - narrow) / 2, room.Bottom - height, narrow, height);

        bool Meets(PhoneRect t, int y) => !t.Empty && t.Bottom + gap > y && t.Y - gap < y + height;
        PhoneRect Widest(int y)
        {
            PhoneRect best = default;
            for (int from = room.X; from < room.Right;)
            {
                int to = room.Right, over = room.Right;
                bool blocked = false;
                foreach (var t in taken)
                {
                    if (!Meets(t, y) || t.Right + gap <= from) continue;
                    if (t.X - gap <= from) { from = t.Right + gap; blocked = true; break; }
                    if (t.X - gap < to) (to, over) = (t.X - gap, t.Right + gap);
                }
                if (blocked) continue;
                if (to - from > best.W) best = new PhoneRect(from, y, to - from, height);
                from = Math.Max(over, to);
            }
            return best;
        }
    }

    void BuildStrip()
    {
        PlaceStrip();
        var b = Strip.Box;
        if (b.Empty) return;
        int g = M.Gap, p = Piece, y = b.Y + g, at = b.X + g;
        var (steps, words, others) = Shares(b.W);
        Strip.Parts.Add(new PhonePart { Name = "ground", Kind = PhoneKind.Panel, Look = PhoneLook.Clear, Box = b });
        PhoneRect Take(int w)
        {
            var box = new PhoneRect(mirrored ? b.X + b.Right - at - w : at, y, w, p);
            at += w + g;
            return box;
        }
        BuildHand(Take(p + (words > 0 ? words + g : 0)));
        // in the middle: away from the thumb that places and removes, and from the one that walks; undo is the left one on either side
        if (steps) { Step(mirrored); Step(!mirrored); }
        for (int i = 0; i < others; i++)
        {
            var c = recent[i];
            int id = c.ItemId;
            string name = c.Name;
            var slot = Kit.SlotAt("recent " + i, i, Take(p), () => controller.PickRecent(id), "strip");
            (slot.Key, slot.Shows, slot.Hold) = (id.ToString(System.Globalization.CultureInfo.InvariantCulture), PictureOf(c, false), () => Say(name));
            Strip.Parts.Add(slot);
        }
        var open = Kit.Button("list", Take(p), null, () => OpenList(true), PhoneLook.Cell, icon: ListPicture, iconHeight: p * 6 / 10, row: "strip");
        open.Hold = () => Say(Title0);
        Strip.Parts.Add(open);

        void Step(bool redo)
        {
            bool can = redo ? controller.CanRedoStep() : controller.CanUndoStep();
            string why = can ? null : PhoneMarkup.Text(OwnWords.Of(redo ? "There is no undone building step to do again." : "There is no building step to undo."));
            var key = Kit.Button(redo ? "redo" : "undo", Take(StepWidth), null, () => OwnTap(redo ? controller.RedoStep : controller.UndoStep), PhoneLook.Cell, why,
                icon: redo ? RedoPicture : UndoPicture, iconHeight: StepWidth * 45 / 100, row: "strip");
            key.Hold = () => Say(PhoneMarkup.Text(controller.StepTip(redo, key: false)));
            Strip.Parts.Add(key);
        }
    }

    /// <summary>The piece in the hand with its name, and how many are placed or what one costs. A tap opens the list at it.</summary>
    void BuildHand(PhoneRect box)
    {
        var card = Card("hand", box, () => OpenList(true), PhoneLook.Card);
        card.Row = "strip";
        Strip.Parts.Add(card);
        int g = M.Gap, x = box.X + (hand == null ? 0 : box.H) + g, room = box.Right - g - x, middle = box.Y + box.H / 2, size = M.S(38), pitch = PhoneKit.LinePitch(size);
        string name = hand?.Name ?? Title0;
        card.Hold = hand == null ? null : () => Say(name);
        if (hand != null)
        {
            var slot = Kit.SlotAt("in hand", -1, new PhoneRect(box.X, box.Y, box.H, box.H), null);
            (slot.Slot, slot.Shows) = (RecentMost, PictureOf(hand, false));
            Strip.Parts.Add(slot);
        }
        if (room < LeastWords / 2) return;
        var (lines, fitted) = Kit.Fit(name, size, room, 2 * pitch, 2);
        var counts = hand == null ? default : controller.PreviewOf(hand, 0);
        bool below = hand != null && (counts.Counts && counts.Have > 0 || hand.Buyable);
        int rows = lines.Length + (below ? 1 : 0), first = middle - (rows - 1) * pitch / 2;
        for (int i = 0; i < lines.Length; i++) card.Texts.Add(new PhoneText(lines[i], fitted, PhoneKit.White, x, first + i * pitch));
        (card.Label, card.LabelSize) = (name, fitted);
        if (!below) return;
        int last = first + (rows - 1) * pitch;
        // what is left of the own ones first: only then does placing one cost something
        if (counts.Counts && counts.Have > 0 && (Free(counts) > 0 || !hand.Buyable)) Put(card, CountText(counts), size, PhoneKit.Gold, x, last, room);
        else
        {
            int left = PutMoney(card, Coin(PayKind(hand), hand.ItemId), null, hand.SalePrice, size, PhoneKit.White, box.Right - g, last, room);
            Shift(card, x - left, 1);
        }
    }

    static string CountText(in CubePreview p) => Shown(p.Placed) + " / " + Shown(p.Have);

    /// <summary>Moves the amount that was put into a part last: its text and the coin before it.</summary>
    static void Shift(PhonePart p, int by, int texts)
    {
        for (int i = p.Texts.Count - texts; i < p.Texts.Count; i++) p.Texts[i] = p.Texts[i] with { X = p.Texts[i].X + by };
        if (p.Icons.Count > 0) p.Icons[^1] = p.Icons[^1] with { Box = p.Icons[^1].Box.Moved(by, 0) };
    }

    int PayKind(UgcCube c) => c.PriceCount == 3 && controller.Ctx?.RedMerat?.Invoke() == true ? 10 : c.PriceCount;

    Picture PictureOf(UgcCube c, bool amounts)
    {
        string count = null;
        if (amounts && controller.PreviewOf(c, 0) is { Counts: true, Have: > 0 } p) count = p.Placed > 0 ? CountText(p) : Shown(p.Have);
        return new Picture(c.IconPath, c.IsLocked, controller.SaleTag(c), count);
    }

    /// <summary>What the slot of a part shows; false for none.</summary>
    public static bool Read(PhonePart part, BagSlotLook look, List<(string, object)> members)
    {
        if (part.Shows is not Picture p) return false;
        members.Clear();
        members.Add(("iconPath", p.Icon));
        if (p.Locked) members.Add(("itemLock", true));
        if (p.Count != null) members.Add(("itemCount", p.Count));
        look.Read(members);
        if (p.Sale is { Length: > 0 } sale) look.Over.Add(new BagSlotLayer("export_icon_enchant", 0, 0, 1.227, sale, 2, 1));
        return true;
    }

    protected override void Build(PhoneArea area)
    {
        area.List?.Clear();
        if (area == Strip)
        {
            if (!area.Hidden) BuildStrip();
            GuideMoved?.Invoke();
        }
        if (area.Hidden || area == Strip) return;
        if (area == Details) BuildDetails();
        else if (area == Filters) BuildFilters();
        else if (area == Goods) BuildGoods();
        else if (area == Categories) BuildCategories();
        else BuildTypes();
    }
}
