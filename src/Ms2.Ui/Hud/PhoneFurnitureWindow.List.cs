using System.Globalization;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

// the open list: from the left the chosen piece, the pieces, their categories and the types
public sealed partial class PhoneFurnitureWindow
{
    /// <summary>So many rows beyond the view are laid out, so that a swipe does not begin a new layout with every row.</summary>
    const int RowsBeyond = 3;

    void Report(string name, params object[] args) => controller.OnCallback(name, args);

    /// <summary>Where the areas are: a box without categories, as the pieces placed last, has the whole width for its pieces.</summary>
    void Edges()
    {
        int g = M.Gap, right = Types.Box.X - g, top = Inside.Y + M.Button + g;
        bool some = controller.SubCategories.Count > 0;
        Filters.Box = new PhoneRect(types, Inside.Y, right - types, M.Button);
        var kinds = new PhoneRect(right - M.S(300), top, M.S(300), Inside.Bottom - top);
        var goods = new PhoneRect(types, top, (some ? kinds.X - g : right) - types, kinds.H);
        if (goods == Goods.Box && kinds == Categories.Box) return;
        (Goods.Box, Categories.Box) = (goods, kinds);
        Mark(Frame);
        Mark(Goods);
    }

    // ---- what is shown

    void BuildTypes()
    {
        var cells = new List<PhoneKit.Cell>();
        int now = -1;
        foreach (var t in controller.Types)
        {
            if (t.Id == controller.Filter.Category && t.Box == controller.Filter.Box) now = cells.Count;
            // the same type again would begin at its first category
            bool here = now == cells.Count;
            cells.Add(new("type " + t.Id, t.Label, () => { LeaveSearch(); if (!here) Report("onCubeTypeChange", (uint)t.Id, (uint)t.Box); }, Key: t.Box.ToString(CultureInfo.InvariantCulture)));
        }
        Kit.Column(Types, "types", Types.Box.Less(M.CellGap), Math.Max(M.S(190), M.Button + M.RowGap), cells, now);
    }

    void BuildCategories()
    {
        var cells = new List<PhoneKit.Cell>();
        int now = -1;
        foreach (var c in controller.SubCategories)
        {
            bool here = c.Id == controller.Filter.Tag;
            if (here && now < 0) now = cells.Count;
            cells.Add(new("category " + c.Id, c.Label, () => { LeaveSearch(); if (!here) Report("onSubCategoryChange", (uint)c.Id); }));
        }
        Kit.Column(Categories, "categories", Categories.Box.Less(M.CellGap), M.Button + M.RowGap, cells, now);
        if (Categories.List.Parts.Find(p => p.Look == PhoneLook.CellOn) is { } on) Categories.List.Show(on);
    }

    void BuildFilters()
    {
        // all texts of the row are as small as the one that needs it most
        for (int size = M.S(42), least = size; ; size = least)
        {
            Filters.Parts.Clear();
            BuildFilters(size);
            foreach (var p in Filters.Parts) if (p.LabelSize > 0) least = Math.Min(least, p.LabelSize);
            if (least == size) return;
        }
    }

    void BuildFilters(int size)
    {
        var b = Filters.Box;
        int g = M.Gap;
        bool some = controller.SubCategories.Count > 0;
        if (some)
        {
            var box = new PhoneRect(Categories.Box.X, b.Y, Categories.Box.W, b.H);
            var mains = controller.MainCategories;
            // one alone is no choice, but it says what the ones below it are
            int at = -1;
            for (int i = 0; i < mains.Count; i++) if (mains[i].Id == controller.MainCategory) at = i;
            Drop("main category", box, at < 0 ? "" : mains[at].Label, mains, at, "onMainCategoryChange", size);
            b = b with { W = box.X - g - b.X };
        }
        int n = (controller.Sorts.Count > 0 ? 1 : 0) + 1 + (controller.OwnedCanBeChosen ? 1 : 0), taken = 0;
        // the last one ends where the row does, whatever the division leaves
        int From(int i) => b.X + PhoneKit.Round(i * (double)(b.W + g) / n);
        PhoneRect Take() { int x = From(taken++); return new PhoneRect(x, b.Y, From(taken) - g - x, b.H); }
        if (controller.Sorts.Count > 0)
        {
            int at = 0;
            for (int i = 0; i < controller.Sorts.Count; i++) if (controller.Sorts[i].Id == controller.Filter.SortType) at = i;
            Drop("order", Take(), controller.Sorts[at].Label, controller.Sorts, at, "onSortCategoryChange", size);
        }
        Switch("usable", "$s_ugc_cube_palette_dialog_useable", controller.Filter.UsableOnly, "onUseableCube");
        if (controller.OwnedCanBeChosen) Switch("owned", "$s_ugc_cube_palette_dialog_ownership", controller.Filter.OwnedOnly, "onOwnershipCube");

        void Switch(string name, string key, bool on, string call) =>
            Filters.Parts.Add(Kit.Button(name, Take(), PhoneMarkup.Text(T(key)), () => { LeaveSearch(); Report(call, !on); }, on ? PhoneLook.CellOn : PhoneLook.Grey, size: size, row: "filters"));
    }

    /// <summary>A button that shows what is chosen of several, and opens them below it.</summary>
    void Drop(string name, PhoneRect box, string label, IReadOnlyList<CubeChoice> of, int now, string call, int size)
    {
        int arrow = M.S(36), g = M.Gap, wide = (int)Math.Round(arrow * (Kit.Font.Shape(PhoneKit.Next) is > 0 and var shape ? shape : 1));
        bool one = of.Count < 2;
        var p = Kit.Button(name, box, "", () =>
        {
            LeaveSearch();
            if (one) return;
            var cells = new List<PhoneKit.Cell>();
            for (int i = 0; i < of.Count; i++)
            {
                var c = of[i];
                cells.Add(new("choice " + i, c.Label, () => Report(call, c.Id), Look: i == now ? PhoneLook.Yellow : PhoneLook.Grey));
            }
            ShowMenu(name, Goods, cells, Math.Max(box.W, M.S(560)), under: box);
        }, PhoneLook.Cell, row: "filters");
        Kit.Face(p, label, size, PhoneKit.OnCell, within: one ? null : box with { W = box.W - wide - g });
        if (!one) p.Icons.Add(new PhoneIcon(PhoneKit.Next, new PhoneRect(box.Right - g - wide, box.Y + (box.H - arrow) / 2, wide, arrow), PhoneKit.InField));
        Filters.Parts.Add(p);
    }

    // ---- the pieces

    int columns = 1, rowPitch, builtFrom, builtTo;
    bool toChosen;

    void BuildGoods()
    {
        var list = Goods.List;
        list.Bar = default;
        var cubes = controller.Holder?.Cubes;
        var view = Goods.Box.Less(M.Gap);
        int count = cubes?.Count ?? 0, g = M.Gap;
        if (count == 0)
        {
            rowPitch = 0;
            Nothing(Goods, view, controller.FocusActive ? null : T("$s_ms2godot_shop_none_found"));
            return;
        }
        // whole rows of a picture with its price under it; what is left over is shared
        int price = M.S(56), least = Math.Max(Piece, M.S(212));
        columns = Math.Max(1, (view.W + g) / (least + g));
        int cell = (view.W + g) / columns - g, rows = Math.Max(1, (view.H + g) / (Piece + price + g)), slot;
        rowPitch = (view.H + g) / rows;
        slot = Math.Min(cell, rowPitch - g - price);
        int across = columns * (cell + g) - g, high = slot + price;
        list.View = new PhoneRect(view.X + (view.W - across) / 2, view.Y, across, rows * rowPitch - g);
        (list.Row, list.Rim, list.Content) = (rowPitch, M.Rim, (count + columns - 1) / columns * rowPitch - g);
        list.Sized();
        Barred(Goods);
        int chosen = controller.ShownRow;
        if (toChosen)
        {
            toChosen = false;
            int y = Math.Max(chosen, 0) / columns * rowPitch;
            if (y < list.Scroll.Offset || y + high > list.Scroll.Offset + list.View.H) list.Scroll.Jump(y);
        }
        int first = list.Scroll.Offset / rowPitch;
        (builtFrom, builtTo) = (Math.Max(0, first - RowsBeyond), first + rows + RowsBeyond);
        for (int i = builtFrom * columns; i < Math.Min(count, (builtTo + 1) * columns); i++)
        {
            int row = i;
            var c = cubes[i];
            var box = new PhoneRect(i % columns * (cell + g), i / columns * rowPitch, cell, high);
            var card = Card("piece " + i, box, () => Tap(row), PhoneLook.CardOn);
            card.Look = i == chosen ? PhoneLook.CardOn : PhoneLook.Card;
            card.Chosen = i == chosen;
            card.Key = c.ItemId.ToString(CultureInfo.InvariantCulture) + " " + c.InstanceId.ToString(CultureInfo.InvariantCulture);
            if (c.Buyable)
            {
                int left = PutMoney(card, Coin(PayKind(c), c.ItemId), null, c.SalePrice, M.S(36), c.IsLocked ? PhoneKit.OffInk : PhoneKit.White, box.Right - g / 2, box.Bottom - price / 2, cell - g);
                Shift(card, -(left - box.X - g / 2) / 2, 1);
            }
            list.Parts.Add(card);
            var picture = Kit.SlotAt("picture " + i, i, new PhoneRect(box.X + (cell - slot) / 2, box.Y, slot, slot), null);
            picture.Shows = PictureOf(c, true);
            list.Parts.Add(picture);
        }
    }

    /// <summary>Near the end of the rows that are laid out come the next ones.</summary>
    protected override void Rolled(PhoneArea area)
    {
        if (area != Goods || rowPitch <= 0) return;
        int top = Goods.List.Scroll.Offset, first = top / rowPitch, last = (top + Goods.List.View.H) / rowPitch;
        if (first <= builtFrom && builtFrom > 0 || last >= builtTo && builtTo * rowPitch < Goods.List.Content) Mark(Goods);
    }

    /// <summary>A piece is chosen by a tap, and with that asked for; the chosen one again goes back to the building with it.</summary>
    void Tap(int row)
    {
        LeaveSearch();
        if (row == controller.ShownRow) OpenList(false);
        else Report("onItemChange", row);
    }

    // ---- the chosen piece

    void BuildDetails()
    {
        sheet.Clear();
        Details.List.Bar = default;
        if (controller.Preview is not { } preview || (controller.Holder?.Cubes.Count ?? 0) == 0)
        {
            sheet.Nothing = true;
            sheet.Empty = Title0;
            BuildSheet(Details, sheet);
            return;
        }
        var cube = preview.Cube;
        var (item, tip) = controller.SheetOf(cube);
        if (item == null) { sheet.Nothing = true; sheet.Empty = Title0; BuildSheet(Details, sheet); return; }
        int row = preview.Row;
        var shown = controller.PreviewOf(cube, row);       // the amounts of now
        (sheet.Slot, sheet.Binding) = (row, ChosenKey);
        FillSheet(tip as IReadOnlyDictionary<string, object>, item, _ => null);
        sheet.Name = cube.Name;
        int top = LayHead(), bottom = FootTop - M.Gap;
        if (Details.Find("details picture") is { } picture) picture.Shows = PictureOf(cube, false);
        // the buttons that only some pieces have; they name the row, which is another piece's when the list is a new one
        bool listed = controller.Holder.FindByIndex(row + 1) is { } there && there.ItemId == cube.ItemId && there.InstanceId == cube.InstanceId;
        var more = new List<PhoneKit.Cell>();
        if (listed && controller.PreviewHudOn()) more.Add(new("preview", T("$s_skillpreview_title"), () => Report("onClickPreview", (uint)row)));
        if (listed && UgcCubePaletteDialogController.IsDesign(cube)) more.Add(new("design", Own("design"), () => { Report("onDoubleClickCube", (uint)row); if (controller.EditDialogOpen()) OpenList(false); }));
        if (shown.Destroy) more.Add(new("destroy", T("$s_mail_remove"), () => { if (controller.Holder?.SelectedInfo?.InstanceId == cube.InstanceId) Report("onDestroyCubeItem"); }));
        string key = FormattableString.Invariant($"{cube.ItemId} {cube.InstanceId}");
        if (more.Count > 0)
        {
            var c = ContentOf(Details);
            for (int i = 0; i < more.Count; i++) more[i] = more[i] with { Key = key };
            Kit.ButtonRow(Details.Parts, "details more", new PhoneRect(c.X, bottom - M.Button, c.W, M.Button), more, M.S(42));
            bottom -= M.Button + M.Gap;
        }
        if (cube.Buyable)
        {
            string coin = Coin(PayKind(cube), cube.ItemId);
            long price = cube.SalePrice, before = cube.OriginPrice;
            bottom = LayPrice(bottom, "price", T("$s_ms2godot_shop_price"), coin, null, price, price > Held(PayKind(cube), price));
            if (price < before)
            {
                var c = ContentOf(Details);
                int high = M.S(56);
                bottom -= high - M.Gap;
                var was = new PhonePart { Name = "price before", Kind = PhoneKind.Text, Look = PhoneLook.None, Box = new PhoneRect(c.X, bottom, c.W, high) };
                PutMoney(was, null, null, before, M.S(38), PhoneKit.Quiet, c.Right - M.TextMargin, bottom + high / 2, c.W / 2, struck: true);
                Put(was, PhoneMarkup.Text(controller.SaleTag(cube) ?? ""), M.S(38), PhoneKit.Yellow, c.X + M.TextMargin, bottom + high / 2, c.W / 2 - M.TextMargin);
                Details.Parts.Add(was);
                bottom -= M.Gap;
            }
        }
        if (shown.Counts) bottom = LayPrice(bottom, "counts", Own("counts"), null, null, CountText(shown), false);
        SheetLines(Details, sheet, new PhoneRect(ContentOf(Details).X, top, ContentOf(Details).W, bottom - top));
        var use = Kit.Button("use", FootOf(Details), Own("use"), () => OpenList(false), PhoneLook.Yellow, size: M.Big);
        use.Key = key;
        Details.Parts.Add(use);
    }

    // ---- the money

    double moneyWait;
    (long Mesos, long Merats, int Kind) moneyShown = (-1, -1, -1);

    long Held(int kind, long amount) => Data?.Player is { } pc ? CurrencyWallet.Amount(pc, kind, amount, () => 0, () => 0) : 0;

    /// <summary>The purses that pay: the player's, and for a helper what the owner gave the home for it.</summary>
    void WatchMoney()
    {
        var budget = controller.HelpersBudget;
        // of the two kinds of merets the one that the chosen piece costs
        int kind = budget == null && controller.Preview is { Cube: { Buyable: true } c } && PayKind(c) is 9 or 10 ? 9 : 3;
        var now = budget is { } b ? (b.Mesos, b.Merats, kind) : (Held(1, 0), Held(kind, 0), kind);
        if (now == moneyShown) return;
        moneyShown = now;
        SetMoney(new PhoneMoney[] { new("mesos", PhoneBagWindow.MesoPicture, Shown(now.Item1)), new("merets", Coin(kind, 0) ?? PhoneBagWindow.MeratPicture, Shown(now.Item2)) });
        Mark(Details);
    }

    // ---- the search

    string written = "";
    bool searching;
    double searchWait;

    public int SearchTextSize => M.S(42);
    /// <summary>What is written in the search field.</summary>
    public string SearchText => written;
    public bool Searching => searching;

    void SearchShown()
    {
        ShowSearch(written, searching);
        GuideMoved?.Invoke();
    }

    void ShowText(string text)
    {
        written = text;
        WriteSearch(text);
        SearchShown();
    }

    /// <summary>The field's own text changed: the list follows when no letter came for a moment.</summary>
    public void SearchTyped(string text)
    {
        if (text == written) return;
        written = text;
        searchWait = SearchSeconds;
        SearchShown();
    }

    public void SearchFocusChanged(bool on)
    {
        if (searching == on) return;
        searching = on;
        SearchShown();
        if (!on && searchWait > 0) Search();
    }

    void Search()
    {
        searchWait = 0;
        if (written != (controller.Filter.Text ?? "")) Report("onSearchCubeItem", written);
    }

    protected override void SearchTapped() => FocusSearch(true);
    protected override void SearchCleared()
    {
        ShowText("");
        Search();
    }
    protected override bool LeaveSearch()
    {
        if (!searching) return false;
        FocusSearch(false);
        return true;
    }

    // ---- the guide's arrows. A phone's guide waits while a window has the whole screen (HudScene.GuideWaits): with the list open the
    // places are right, but its arrows and words are not drawn

    /// <summary>The middle of a type's cell; nothing while the list is closed. The arrow comes from the left with its words: at the
    /// strip's button they would lie on the piece's name.</summary>
    public (double X, double Y)? TypeAt(int type)
    {
        Settle();
        var a = Types;
        if (!Open || a.Hidden || a.Find("type " + type.ToString(CultureInfo.InvariantCulture)) is not { } p) return null;
        double x = p.Box.X + p.Box.W / 2.0, y = p.Box.Y + p.Box.H / 2.0;
        if (!a.Parts.Contains(p)) (x, y) = (x + a.List.View.X, Math.Clamp(y + a.List.View.Y - a.List.Scroll.Offset, a.List.View.Y, a.List.View.Bottom));
        return (x, y);
    }

    /// <summary>Where the arrow to the search goes: the upper edge of the strip's button for the list, in the open list the middle of the
    /// search field until something is searched for. The words stand above the place, or below it where the screen ends.</summary>
    public (double X, double Y)? SearchAt()
    {
        if (!Open) return !Strip.Hidden && Strip.Find("list") is { Box: var b } ? (b.X + b.W / 2.0, b.Y) : null;
        return searching || written.Length > 0 || SearchBox is not { Empty: false } f ? null : (f.X + f.W / 2.0, f.Y + f.H / 2.0);
    }

    /// <summary>Another place for the arrow to the search, or none.</summary>
    public Action GuideMoved { get; set; }
}
