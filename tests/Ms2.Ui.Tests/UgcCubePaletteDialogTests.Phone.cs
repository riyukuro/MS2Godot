using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

// the palette's window for a phone, over the same controller
public partial class UgcCubePaletteDialogTests
{
    static readonly PhoneScreen[] FurnitureScreens =
    {
        new(3120, 1440, 512, 145), new(2400, 1080, 400, 100), new(1280, 720, 267, 60), new(1920, 1080, 440), new(2560, 1080, 420, 80), new(1600, 1200, 400),
    };

    sealed class PhoneRig
    {
        public Rig R;
        public PhoneFurnitureWindow W;
        public PhoneFurnitureHost Shown;
        public UgcCubePaletteDialogController C => R.C;
        double clock;

        public PhoneRig(PhoneScreen? on = null, double text = 1, bool guest = false, Action<Rig> before = null)
        {
            var s = on ?? FurnitureScreens[0];
            var (_, _, tables) = Data();
            R = NewRig(true);
            R.Craft.Owner = new FakeCraftOwner(isLocal: true);
            if (guest) R.Ctx.InOwnersHouse = () => true;
            before?.Invoke(R);
            W = new PhoneFurnitureWindow(new PhoneKit(new PhoneMetrics(s, PhoneFurnitureWindow.LayoutWidth, text), new PhonePartsTests.Letters()), C) { Clock = () => clock };
            var host = new PhoneFurnitureHost(C, W, 1280, 720);
            Shown = host;
            R.P = host.Player;
            R.Host = new UiHost(host.Player, C, new UiModel(tables) { HasLocalPlayer = true });
            Assert.That(R.Host.Load(), Is.True);
            W.Place(new PhoneRect(W.M.SafeLeft, W.M.Gap, W.M.SafeRight - W.M.SafeLeft, W.M.SafeBottom - W.M.Gap), []);
            C.Tick();
            Answer();
            W.Settle();
        }

        /// <summary>Until the palette's own waits are over: the list read again, the preview shown.</summary>
        public void Wait() { for (int i = 0; i < 12; i++) Frame(0.1); }

        /// <summary>The server's answer to the last cube that was asked for.</summary>
        public void Answer()
        {
            if (R.Craft.Current.RequestPending && C.Holder.FindByIndex(C.ShownRow + 1) is { } asked) R.Craft.SetCraftItem(asked.Info);
            Wait();
            R.Sent.Clear();
        }

        public void Frame(double dt = 0.016) { R.Now += Math.Max(1, (long)(dt * 1000)); C.Tick(); W.Tick(dt); W.Advance(dt); W.Settle(); }

        public PhonePart Find(PhoneArea a, string name) { W.Settle(); return a.Find(name); }

        public void Tap(PhoneArea area, string name, double pause = 1)
        {
            var p = Find(area, name);
            Assert.That(p, Is.Not.Null, $"{name} of {area.Name}: {string.Join(", ", area.Parts.Concat(area.List?.Parts ?? new()).Select(q => q.Name).Take(40))}");
            bool still = area.Parts.Contains(p);
            if (!still) { area.List.Show(p); W.Mark(area); p = Find(area, name); }
            var b = still ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset);
            W.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
            Lift((b.X + b.W / 2.0, b.Y + b.H / 2.0), pause);
        }

        public void Pass(double seconds) => clock += seconds;

        /// <summary>The finger up, and a while without one.</summary>
        public void Lift((double X, double Y) at, double pause = 1)
        {
            W.MouseUp(at.X, at.Y, false);
            clock += pause;
            W.Settle();
        }
    }

    static string Hex(IOutPacket p)
    {
        var w = new Maple2.PacketLib.Tools.ByteWriter();
        p.Write(w);
        return p.Op + " " + Convert.ToHexString(w.Buffer.AsSpan(0, w.Length));
    }

    static IEnumerable<(string Name, object[] Args)> Clicks(UgcCubePaletteDialogController c)
    {
        yield return ("onSortCategoryChange", new object[] { 3 });
        yield return ("onMainCategoryChange", new object[] { 1 });
        yield return ("onSubCategoryChange", new object[] { (uint)c.SubCategories[^1].Id });
        yield return ("onUseableCube", new object[] { true });
        yield return ("onItemChange", new object[] { 1 });
        yield return ("onUseableCube", new object[] { false });
        yield return ("onSearchCubeItem", new object[] { "a" });
        yield return ("onCubeTypeChange", new object[] { (uint)c.Types[1].Id, (uint)c.Types[1].Box });
        yield return ("onCubeTypeChange", new object[] { (uint)c.Types[0].Id, (uint)c.Types[0].Box });
    }

    /// <summary>The same clicks in the movie and on the phone leave the same list and ask the server for the same.</summary>
    [Test, GameData]
    public void OnAPhoneTheSameChoicesAskForTheSameAsInTheMovie()
    {
        var movie = Open();
        movie.C.Tick();
        var phone = new PhoneRig();
        Assert.That(phone.C.SubCategories, Is.EqualTo(movie.C.SubCategories));
        Assert.That(phone.C.MainCategories, Is.EqualTo(movie.C.MainCategories));
        void Same(string after)
        {
            Assert.That(phone.C.Holder.Cubes.Select(x => x.ItemId), Is.EqualTo(movie.C.Holder.Cubes.Select(x => x.ItemId)), after);
            Assert.That((phone.C.Filter.Category, phone.C.Filter.Box, phone.C.Filter.Tag, phone.C.Filter.SortType, phone.C.Filter.Text),
                Is.EqualTo((movie.C.Filter.Category, movie.C.Filter.Box, movie.C.Filter.Tag, movie.C.Filter.SortType, movie.C.Filter.Text)), after);
        }
        Same("opened");
        foreach (var (name, args) in Clicks(movie.C).ToList())
        {
            foreach (var r in new[] { movie, phone.R })
            {
                if (r.Craft.Current.RequestPending) r.Craft.SetCraftItem(new CubeItemInfo());
                r.Sent.Clear();
                Assert.That(r.C.OnCallback(name, args), Is.True, name);
                r.C.Tick();
            }
            Same(name);
            Assert.That(phone.R.Sent.Select(Hex), Is.EqualTo(movie.Sent.Select(Hex)), name + " asks for the same");
        }
    }

    /// <summary>The movie's list of types reports the row that is set in it, so another type begins at its first category; the order stays.</summary>
    [Test, GameData]
    public void OnAPhoneAnotherTypeBeginsAsInTheMovie()
    {
        var movie = Open();
        movie.C.Tick();
        var phone = new PhoneRig();
        void Row(string list, int row, Action tap)
        {
            if (list == "m_cubeTypeList") movie.Host.Set(movie.Host.Child(list), "selectedIndex", row);
            else movie.C.OnCallback(list == "m_sortCategory" ? "onSortCategoryChange" : "onSubCategoryChange", new object[] { (uint)(list == "m_sortCategory" ? movie.C.Sorts : movie.C.SubCategories)[row].Id });
            movie.P.Tick();
            movie.C.Tick();
            tap();
            phone.C.Tick();
            Assert.That(State(phone.C), Is.EqualTo(State(movie.C)), list + " " + row);
        }
        static (int, int, int, int, int, int) State(UgcCubePaletteDialogController c) => (c.Filter.Category, c.Filter.Box, c.Filter.Tag, c.Filter.SortType, c.MainCategory, c.Holder.Cubes.Count);
        Assert.That(State(phone.C), Is.EqualTo(State(movie.C)));
        phone.W.OpenList(true);
        Row("m_sortCategory", 3, () => { phone.Tap(phone.W.Filters, "order"); phone.Tap(phone.W.Popup, "choice 3"); });
        Row("m_subCategory", 2, () => phone.Tap(phone.W.Categories, "category " + phone.C.SubCategories[2].Id));
        for (int i = 1; i < phone.C.Types.Count; i++) { int type = phone.C.Types[i].Id; Row("m_cubeTypeList", i, () => phone.Tap(phone.W.Types, "type " + type)); }
        Row("m_cubeTypeList", 0, () => phone.Tap(phone.W.Types, "type " + phone.C.Types[0].Id));
    }

    [Test, GameData]
    public void OnAPhoneEveryChoiceIsATap()
    {
        var r = new PhoneRig();
        Assert.That((r.W.Open, r.W.Strip.Hidden, r.W.Dims), Is.EqualTo((false, false, false)), "it begins as the strip");
        Assert.That(r.Find(r.W.Strip, "in hand"), Is.Not.Null, "with the first piece in the hand");
        r.Tap(r.W.Strip, "list");
        Assert.That((r.W.Open, r.W.Strip.Hidden, r.W.Dims), Is.EqualTo((true, true, true)));

        r.Tap(r.W.Goods, "piece 3");
        Assert.That(r.R.Sent, Has.Count.EqualTo(1), "a tap asks for the piece");
        Assert.That(r.C.ShownRow, Is.EqualTo(3));
        r.Answer();
        Assert.That(r.C.Holder.Selected.ItemId, Is.EqualTo(r.C.Holder.Cubes[3].ItemId));
        r.Tap(r.W.Goods, "piece 3");
        Assert.That((r.W.Open, r.R.Sent.Count), Is.EqualTo((false, 0)), "the chosen one again goes back to the house and asks for nothing");

        r.Tap(r.W.Strip, "hand");
        r.Tap(r.W.Filters, "order");
        r.Tap(r.W.Popup, "choice 2");
        Assert.That(r.C.Filter.SortType, Is.EqualTo(r.C.Sorts[2].Id));
        r.Tap(r.W.Filters, "main category");
        Assert.That(r.W.Popup.Hidden, Is.EqualTo(r.C.MainCategories.Count == 1), "one alone is no choice");
        if (!r.W.Popup.Hidden)
        {
            r.Tap(r.W.Popup, "choice 1");
            Assert.That(r.C.MainCategory, Is.EqualTo(1));
        }
        int second = r.C.SubCategories[1].Id;
        r.Tap(r.W.Categories, "category " + second);
        Assert.That(r.C.Filter.Tag, Is.EqualTo(second));
        r.Tap(r.W.Filters, "owned");
        Assert.That(r.C.Filter.OwnedOnly, Is.True);
        r.Frame();
        Assert.That(r.Find(r.W.Goods, "piece 0"), Is.Null, "nobody owns one");
        r.Tap(r.W.Filters, "owned");
        r.Tap(r.W.Filters, "usable");
        Assert.That((r.C.Filter.OwnedOnly, r.C.Filter.UsableOnly), Is.EqualTo((false, true)));

        foreach (var t in r.C.Types.Skip(1).ToList())
        {
            r.Answer();
            r.Tap(r.W.Types, "type " + t.Id);
            Assert.That((r.C.Filter.Category, r.C.Filter.Box), Is.EqualTo((t.Id, t.Box)));
            Assert.That(r.W.Categories.Hidden, Is.EqualTo(r.C.SubCategories.Count == 0));
        }
        r.R.Sent.Clear();
        int at = r.C.Filter.Tag;
        r.Tap(r.W.Types, "type " + r.C.Types[^1].Id);
        Assert.That((r.C.Filter.Tag, r.R.Sent.Count), Is.EqualTo((at, 0)), "the type that is chosen already");
        r.Tap(r.W.Details, "use");
        Assert.That(r.W.Open, Is.False);
    }

    /// <summary>In another's house only what the owner's helpers may use is there, without amounts.</summary>
    [Test, GameData]
    public void OnAPhoneAHelperSeesWhatTheMovieShowsOne()
    {
        var r = new PhoneRig(guest: true);
        r.W.OpenList(true);
        Assert.That(r.Find(r.W.Filters, "owned"), Is.Null);
        Assert.That(r.Find(r.W.Details, "counts"), Is.Null);
        Assert.That(r.C.Types.Count, Is.LessThan(new PhoneRig().C.Types.Count));
        Assert.That(r.W.Types.List.Parts.Concat(r.W.Types.Parts).Count(p => p.Name.StartsWith("type ")), Is.EqualTo(r.C.Types.Count));
    }

    /// <summary>The purse over the list is the one that pays: a helper's pieces come out of what the owner gave the home.</summary>
    [Test, GameData]
    public void OnAPhoneTheMoneyIsTheOneThatPays([Values] bool guest)
    {
        var budget = (Mesos: 7654321L, Merats: 87L);
        var r = new PhoneRig(guest: guest, before: rig => rig.Ctx.BuildBudget = () => budget);
        r.W.OpenList(true);
        r.Wait();
        string[] Amounts() { r.W.Settle(); return r.W.Bar.Parts.SelectMany(p => p.Texts).Select(t => t.Text).Where(t => t is { Length: > 0 } && t.All(ch => char.IsDigit(ch) || ch == ',')).ToArray(); }
        Assert.That(Amounts(), Is.EqualTo(guest ? new[] { "7,654,321", "87" } : new[] { "0", "0" }));
        budget = (7654311, 87);     // a piece was placed
        r.Wait();
        Assert.That(Amounts()[0], Is.EqualTo(guest ? "7,654,311" : "0"));
    }

    [Test, GameData]
    public void OnAPhoneTheStripHasThePiecesPlacedLast()
    {
        var r = new PhoneRig();
        var ids = r.C.Holder.Cubes.Skip(5).Take(3).Select(c => c.ItemId).ToArray();
        foreach (int row in new[] { 5, 6, 7 })
        {
            r.C.OnCallback("onItemChange", new object[] { row });
            r.Answer();
            r.C.Install();
        }
        r.C.OnCallback("onItemChange", new object[] { 1 });
        r.Answer();
        Assert.That(new[] { 0, 1, 2 }.Select(i => r.Find(r.W.Strip, "recent " + i)?.Key), Is.EqualTo(ids.Reverse().Select(i => i.ToString())), "the last one first");
        r.Tap(r.W.Strip, "recent 1");
        Assert.That((r.R.Sent.Count, r.W.Open), Is.EqualTo((1, false)), "one is asked for, and the house stays in sight");
        r.Answer();
        Assert.That(r.C.Holder.Selected.ItemId, Is.EqualTo(ids[1]));
        Assert.That(r.Find(r.W.Strip, "recent 0").Key, Is.EqualTo(ids[2].ToString()), "what is in the hand is not among the others");

        // one that the shown list has not: the recent box opens with it
        r.C.OnCallback("onCubeTypeChange", new object[] { (uint)r.C.Types[1].Id, (uint)r.C.Types[1].Box });
        r.Answer();
        Assume.That(r.C.Holder.FindByItemId(ids[0]), Is.Null);
        r.C.PickRecent(ids[0]);
        r.C.Tick();
        r.Answer();
        Assert.That((r.C.Filter.Box, r.C.Holder.Selected.ItemId), Is.EqualTo((CubePalette.RecentBox, ids[0])));
    }

    /// <summary>The build mode's button is what buys, whatever the window does meanwhile: one question, one piece.</summary>
    [Test, GameData]
    public void OnAPhoneAPieceIsAskedForOnceAndBoughtOnce()
    {
        var r = new PhoneRig();
        int placed = 0;
        bool idle = true;
        (r.C.ConfirmPlacement, r.C.ServerTime, r.C.NoBoxShown) = (() => placed++, () => 1_765_000_000, () => idle);
        var cube = r.C.Holder.Cubes.Skip(1).First(x => x.Buyable && !x.IsLocked && x.SalePrice > 0 && x.OwnedCount <= x.StockAndPlacedCount);
        r.C.OnCallback("onItemChange", new object[] { cube.Index - 1 });
        Assert.That(r.C.PlaceOrBuySelected(), Is.False, "nothing while the piece is still asked for");
        r.Answer();
        Assert.That(r.C.PlaceOrBuySelected(), Is.True);
        idle = false;
        Assert.That((r.C.PlaceOrBuySelected(), r.R.Boxes.Count, placed), Is.EqualTo((false, 1, 0)), "a second tap asks nothing more");
        r.W.OpenList(true);
        r.Frame();
        r.W.OpenList(false);
        r.Frame();
        var box = r.R.Boxes.Single();
        Assert.That(box.Callback(0, box), Is.True);
        Assert.That((placed, r.R.Boxes.Count), Is.EqualTo((1, 1)));
        // no tap of the window places or buys
        r.W.OpenList(true);
        r.Answer();
        foreach (string name in new[] { "use" }) r.Tap(r.W.Details, name);
        Assert.That((placed, r.R.Boxes.Count), Is.EqualTo((1, 1)));
    }

    /// <summary>The yes buys the piece that was asked about: with another one in hand by then, or another one asked for, nothing is bought.</summary>
    [Test, GameData]
    public void OnAPhoneTheYesBuysNoOtherPieceThanTheAskedOne([Values] bool answered)
    {
        var r = new PhoneRig();
        int placed = 0;
        (r.C.ConfirmPlacement, r.C.ServerTime, r.C.NoBoxShown) = (() => placed++, () => 1_765_000_000, () => true);
        var two = r.C.Holder.Cubes.Skip(1).Where(x => x.Buyable && !x.IsLocked && x.SalePrice > 0 && x.OwnedCount <= x.StockAndPlacedCount).Take(2).ToArray();
        void Take(UgcCube c) => r.C.OnCallback("onItemChange", new object[] { c.Index - 1 });
        Take(two[0]);
        r.Answer();
        Assert.That(r.C.PlaceOrBuySelected(), Is.True);
        var box = r.R.Boxes.Single();
        Take(two[1]);
        if (answered) r.Answer();
        box.Callback(0, box);
        Assert.That(placed, Is.Zero, "another piece");
        r.Answer();
        Take(two[0]);
        r.Answer();
        Assert.That(r.C.PlaceOrBuySelected(), Is.True);
        box = r.R.Boxes.Last();
        box.Callback(0, box);
        Assert.That(placed, Is.EqualTo(1), "the asked one");
    }

    /// <summary>What a new piece costs stands above the button, and nowhere else in the details.</summary>
    [Test, GameData]
    public void OnAPhoneTheDetailsNameThePriceOnce()
    {
        var r = new PhoneRig();
        var (_, _, tables) = Data();
        string price = tables.Common(0x6f9);
        var cube = r.C.Holder.Cubes.First(x => x.Buyable && !x.IsLocked && x.SalePrice > 0 && !x.Data.ShopSell);
        r.C.OnCallback("onItemChange", new object[] { cube.Index - 1 });
        r.Answer();
        r.W.OpenList(true);
        r.Wait();
        Assert.That(r.Find(r.W.Details, "price"), Is.Not.Null);
        var texts = r.W.Details.Parts.Concat(r.W.Details.List?.Parts ?? new()).SelectMany(p => p.Texts).Select(t => t.Text).ToList();
        Assert.That(texts, Is.Not.Empty);
        Assert.That(texts.Where(t => t.StartsWith(price + " :", StringComparison.Ordinal)), Is.Empty);
        // the desktop's tooltip keeps it
        var tip = new ItemTooltip(r.R.Host.Model, 8);
        tip.Fill(r.C.SheetOf(cube).Item);
        Assert.That(tip.Data["itemSellPrice"]?.ToString(), Does.StartWith(price));
    }

    /// <summary>A second owner's helper places what is not in the stock without a question (FUN_140930ce0).</summary>
    [Test, GameData]
    public void ASecondOwnerPlacesWithoutAQuestion([Values] bool named)
    {
        var housing = new HousingState();
        housing.Apply(new ResponseCubeSecondOwner(42, named ? 77 : 0), 42);
        var r = new PhoneRig(before: g => g.Ctx.HasSecondOwner = () => housing.HasKnownSecondOwner);
        int placed = 0;
        (r.C.ConfirmPlacement, r.C.ServerTime) = (() => placed++, () => 1_765_000_000);
        var cube = r.C.Holder.Cubes.Skip(1).First(x => x.Buyable && !x.IsLocked && x.SalePrice > 0 && x.OwnedCount <= x.StockAndPlacedCount);
        r.C.OnCallback("onItemChange", new object[] { cube.Index - 1 });
        r.Answer();
        Assert.That(r.C.PlaceOrBuySelected(), Is.True);
        Assert.That((placed, r.R.Boxes.Count), Is.EqualTo(named ? (1, 0) : (0, 1)));
        housing.ServerEnter();
        Assert.That(housing.HasKnownSecondOwner, Is.False);
    }

    /// <summary>The strip and the house's card end above the experience bars, which reach over the whole width.</summary>
    [Test]
    public void ThePhonesStripStandsAboveTheExperienceBars([ValueSource(nameof(FurnitureScreens))] PhoneScreen s)
    {
        var t = new TouchLayout();
        var m = new PhoneMetrics(s, PhoneFurnitureWindow.LayoutWidth);
        Assert.That(PhoneHouseRoom.Whole(t, m, 5).Bottom, Is.EqualTo(m.SafeBottom - m.Gap), "no controls: the safe area");
        float unit = s.Height / 720f;
        t.Resolve(s.Width, s.Height, (float)s.Dpi, 100, false, s.Left, s.Top, s.Right, s.Bottom, new TouchFloor(unit), true);
        var room = PhoneHouseRoom.Whole(t, m, m.SafeTop + m.Gap);
        Assert.That((room.X, room.Y, room.Right), Is.EqualTo((m.SafeLeft, m.SafeTop + m.Gap, m.SafeRight)));
        Assert.That(room.Bottom, Is.LessThanOrEqualTo(s.Height - TouchLayout.BarsTop * unit - m.Gap));
        Assert.That(PhoneFurnitureWindow.StripRoom(room, [], 200, 300, 400, 500, m.Gap).Bottom, Is.EqualTo(room.Bottom));
    }

    [Test, GameData]
    public void OnAPhoneTheListIsSearchedWhenNoLetterComesForAMoment()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        int all = r.C.Holder.Cubes.Count;
        string word = r.C.Holder.Cubes[4].Name;
        r.W.SearchFocusChanged(true);
        r.W.SearchTyped(word[..1]);
        r.Frame(0.2);
        r.W.SearchTyped(word);
        r.Frame(0.2);
        Assert.That(r.C.Filter.Text ?? "", Is.Empty, "still writing");
        r.Frame(0.2);
        r.Wait();
        Assert.That(r.C.Filter.Text, Is.EqualTo(word));
        Assert.That(r.C.Holder.Cubes.Count, Is.InRange(1, all - 1));
        Assert.That(r.C.Holder.Cubes.All(c => c.Name.Contains(word, StringComparison.OrdinalIgnoreCase)), Is.True);
        Assert.That(r.W.StepsBack(), Is.True);
        Assert.That(r.W.Open, Is.True, "the first step only leaves the field");
        r.W.SearchFocusChanged(false);
        Assert.That((r.W.StepsBack(), r.W.Open, r.W.StepsBack()), Is.EqualTo((true, false, false)));
        Assert.That(r.C.Filter.Text, Is.EqualTo(word), "the list stays as it was for the next time");
        r.W.OpenList(true);
        r.W.SearchFocusChanged(true);
        r.W.SearchTyped(word[..1]);
        r.W.OpenList(false);
        r.W.SearchFocusChanged(false);
        Assert.That(r.C.Chosen.Text, Is.EqualTo(word[..1]), "closed at once after a letter");
    }

    /// <summary>The shown piece stays when the list becomes another one, whose rows are other pieces or none.</summary>
    [Test, GameData]
    public void OnAPhoneTheShownPieceIsDrawnWhenItIsNoLongerInTheList()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        r.Tap(r.W.Goods, "piece 5");
        r.Answer();
        var shown = r.C.Preview.Value.Cube;
        Assert.That(r.C.Holder.Cubes[5].ItemId, Is.EqualTo(shown.ItemId));
        string word = r.C.Holder.Cubes.First(c => r.C.Holder.Cubes.Count(o => o.Name.Contains(c.Name, StringComparison.OrdinalIgnoreCase)) == 1 && !shown.Name.Contains(c.Name, StringComparison.OrdinalIgnoreCase)).Name;
        r.C.SetSearchText(word);
        for (int i = 0; i < 12; i++) r.Frame(0.05);       // before the server's answer
        Assert.That(r.C.Holder.Cubes, Has.Count.EqualTo(1));
        var (item, tip) = r.C.SheetOf(shown);
        Assert.That((item?.ItemId, tip != null), Is.EqualTo(((int?)shown.ItemId, true)), "a row the list does not have");
        r.W.PreviewChanged();
        r.W.Settle();
        r.Answer();
        Assert.That(r.C.Preview.Value.Cube.ItemId, Is.EqualTo(r.C.Holder.Cubes[0].ItemId));
    }

    /// <summary>Another text size or another screen makes the palette anew: what was chosen in it stays.</summary>
    [Test, GameData]
    public void OnAPhoneThePaletteMadeAnewHasWhatWasChosen()
    {
        var r = new PhoneRig();
        r.C.OnCallback("onMainCategoryChange", [r.C.MainCategories[^1].Id]);
        r.C.OnCallback("onSubCategoryChange", [(uint)r.C.SubCategories[^1].Id]);
        r.C.OnCallback("onUseableCube", [true]);
        r.Answer();
        r.C.OnCallback("onSortCategoryChange", [2u]);
        r.Answer();
        r.W.OpenList(true);
        r.Tap(r.W.Goods, "piece 4");
        r.Answer();
        var was = r.C.Chosen;
        var again = new PhoneRig(FurnitureScreens[1]);
        Assert.That(again.C.Chosen, Is.Not.EqualTo(was));
        again.C.Choose(was);
        again.Wait();
        again.Answer();
        Assert.That(again.C.Chosen, Is.EqualTo(was));
        Assert.That((was.Sort, was.Usable, was.ItemId), Is.EqualTo((2, true, again.C.Holder.Selected.ItemId)));
    }

    /// <summary>The screen changed while the player lies dead: the palette made then is empty until the player can build again.</summary>
    [Test, GameData]
    public void OnAPhoneThePaletteMadeAnewForADeadPlayerIsFilledLater()
    {
        var r = new PhoneRig();
        r.C.OnCallback("onSubCategoryChange", [(uint)r.C.SubCategories[2].Id]);
        r.Answer();
        r.W.OpenList(true);
        r.Tap(r.W.Goods, "piece 4");
        r.Answer();
        var was = r.C.Chosen;
        bool dead = true;
        var again = new PhoneRig(FurnitureScreens[1], before: x => x.C.Dead = () => dead);
        again.C.Choose(was);
        again.Wait();
        Assert.That(again.C.Types, Is.Empty);
        Assert.That(again.C.Chosen, Is.EqualTo(was), "for the next change of the screen");
        dead = false;
        again.Wait();
        again.Answer();
        Assert.That((again.C.Types.Count, again.C.Chosen), Is.EqualTo((r.C.Types.Count, was)));
        Assert.That(again.C.Holder.Selected.ItemId, Is.EqualTo(was.ItemId));
        again.C.OnCallback("onSubCategoryChange", [(uint)again.C.SubCategories[1].Id]);
        again.Wait();
        Assert.That(again.C.Chosen.Sub, Is.EqualTo(again.C.SubCategories[1].Id), "it is chosen only once");
    }

    /// <summary>The housing guide's arrow asks where the search field is: over the strip that is its button for the list, in the open
    /// list the field itself, until something is searched for.</summary>
    [Test, GameData]
    public void OnAPhoneTheGuidesArrowFindsTheListsButton()
    {
        var r = new PhoneRig();
        r.Shown.Place(100, 50, 2);
        Compare();
        r.W.Mirrored = true;
        r.W.Settle();
        Compare();
        r.W.OpenList(true);
        r.W.Settle();
        Field();
        r.W.SearchFocusChanged(true);
        Assert.That(Asked().Visible, Is.False, "it is written in");
        r.W.SearchFocusChanged(false);
        Field();
        r.W.SearchTyped("a");
        r.W.Settle();
        Assert.That(Asked().Visible, Is.False, "something is searched for");
        r.W.SearchTyped("");
        r.W.Settle();
        Field();
        r.W.OpenList(false);
        r.W.Settle();
        Compare();

        void Field()
        {
            var b = r.W.SearchBox;
            var at = Asked();
            Assert.That(b.Empty, Is.False);
            Assert.That((at.Visible, at.Position.X, at.Position.Y), Is.EqualTo((true, (b.X + b.W / 2.0 - 100) / 2, (b.Y + b.H / 2.0 - 50) / 2)));
        }
        GuideNode Asked() => new GuideObjectNode(r.R.Host, r.R.Host.Entity).Child("m_cubeSearch");
        void Compare()
        {
            var b = r.Find(r.W.Strip, "list").Box;
            var at = Asked();
            Assert.That((at.Visible, at.Position.X, at.Position.Y, at.WidthCeil), Is.EqualTo((true, (b.X + b.W / 2.0 - 100) / 2, (b.Y - 50) / 2.0, 0.0)));
        }
    }

    /// <summary>The key of the build mode's end steps back in the open list, then does what it does in the movie.</summary>
    [Test, GameData]
    public void OnAPhoneBackClosesAMenuThenTheListThenEndsTheBuilding()
    {
        var r = new PhoneRig();
        int offs = 0;
        r.C.CraftModeOff = () => offs++;
        r.W.OpenList(true);
        r.Tap(r.W.Filters, "order");
        Assert.That(r.W.Popup.Hidden, Is.False);
        Assert.That((r.C.EscapeKey(), r.W.Popup.Hidden, r.W.Open, offs), Is.EqualTo((true, true, true, 0)));
        Assert.That((r.C.EscapeKey(), r.W.Open, offs), Is.EqualTo((true, false, 0)));
        Assert.That((r.C.EscapeKey(), offs), Is.EqualTo((true, 1)));
    }

    /// <summary>Of thousands of pieces only the ones near the view are laid out, wherever the list stands.</summary>
    [Test, GameData]
    public void OnAPhoneOnlyTheRowsInSightAreLaidOut()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        foreach (var t in r.C.Types.ToList())
        {
            if (t.Box != 100) continue;
            r.C.Filter.Tag = 0;
            r.C.OnCallback("onUseableCube", new object[] { false });
        }
        r.Frame();
        int count = r.C.Holder.Cubes.Count;
        Assert.That(count, Is.GreaterThan(1000));
        var list = r.W.Goods.List;
        int end = list.Content - list.View.H, step = Math.Max(1, end / 40);
        for (int y = 0; y <= end; y = y == end ? end + 1 : Math.Min(end, y + step))
        {
            list.Scroll.Jump(y);
            r.W.Mark(r.W.Goods);
            r.W.Settle();
            Assert.That(list.Parts, Has.Count.LessThan(220));
            var rows = list.Parts.Where(p => p.Name.StartsWith("piece ")).ToList();
            Assert.That(rows.Min(p => p.Box.Y), Is.LessThanOrEqualTo(y));
            Assert.That(rows.Max(p => p.Box.Bottom), Is.GreaterThanOrEqualTo(Math.Min(list.Content, y + list.View.H)));
            Assert.That(rows.Select(p => p.Name), Is.Unique);
        }
        Assert.That(list.Parts.Any(p => p.Name == "piece " + (count - 1)), "the last one can be reached");
    }

    /// <summary>A swipe lays out the next rows before they come into sight.</summary>
    [Test, GameData]
    public void OnAPhoneASwipeNeverShowsAnEmptyRow()
    {
        var r = new PhoneRig();
        r.W.OpenList(true);
        r.C.Filter.Tag = 0;
        r.C.OnCallback("onUseableCube", new object[] { false });
        r.W.Settle();
        var list = r.W.Goods.List;
        double x = list.View.X + 4, y = list.View.Bottom - 30;
        for (int swipe = 0; swipe < 12; swipe++)
        {
            r.W.MouseDown(x, y);
            for (int i = 1; i <= 6; i++)
            {
                r.W.MouseMove(x, y - i * list.View.H / 8.0);
                r.W.Settle();
                Covered();
            }
            r.W.MouseUp(x, y - list.View.H * 6 / 8.0, false);
            for (int i = 0; i < 8; i++) { r.Frame(); Covered(); }
        }
        Assert.That(list.Scroll.Offset, Is.GreaterThan(list.View.H * 5));
        void Covered()
        {
            int from = list.Scroll.Offset, to = Math.Min(list.Content, from + list.View.H);
            var rows = list.Parts.Where(p => p.Name.StartsWith("piece ")).ToList();
            Assert.That((rows.Min(p => p.Box.Y) <= from + r.W.M.Gap, rows.Max(p => p.Box.Bottom) >= to - r.W.M.Gap), Is.EqualTo((true, true)), $"at {from}");
        }
    }

    [Test, GameData]
    public void OnAPhoneNothingIsMadeWhileNothingChanges([Values] bool open)
    {
        var r = new PhoneRig();
        r.W.OpenList(open);
        for (int i = 0; i < 200; i++) r.Frame();
        long bytes = Alloc.Least(() => { for (int i = 0; i < 600; i++) { r.W.Tick(0.016); r.W.Advance(0.016); r.W.Settle(); } });
        Assert.That(bytes, Is.Zero);
    }

    /// <summary>Undo and redo of the strip: a press is a step, a grey one says why and does nothing, and a long press only says what it is.</summary>
    [Test, GameData]
    public void OnAPhoneUndoAndRedoTakeOneStepAPress([ValueSource(nameof(FurnitureScreens))] PhoneScreen s, [Values(1, 1.5)] double text)
    {
        var steps = new FakeSteps();
        var r = new PhoneRig(s, text, before: steps.Wire);
        PhonePart Undo() => r.Find(r.W.Strip, "undo");
        PhonePart Redo() => r.Find(r.W.Strip, "redo");
        r.Tap(r.W.Strip, "undo");
        r.Tap(r.W.Strip, "redo");
        Assert.That(steps.Presses, Is.Empty, "grey");

        steps.Undo = true;
        ((INativeCubePalette)r.Shown).StepsChanged();
        r.Tap(r.W.Strip, "undo");
        r.Tap(r.W.Strip, "undo");
        r.Tap(r.W.Strip, "redo");
        Assert.That(steps.Presses, Is.EqualTo(new[] { "undo", "undo" }));
        (steps.Undo, steps.Redo) = (false, true);
        ((INativeCubePalette)r.Shown).StepsChanged();
        r.Tap(r.W.Strip, "redo");
        r.Tap(r.W.Strip, "undo");
        Assert.That(steps.Presses, Is.EqualTo(new[] { "undo", "undo", "redo" }));
        Undo().Hold();
        Redo().Hold();
        Assert.That(steps.Presses.Count, Is.EqualTo(3), "a long press only says what it is");
        Assert.That(r.R.Sent, Is.Empty);

        double mm = 25.4 / s.Dpi;
        foreach (var p in new[] { Undo(), Redo() })
            Assert.That((Math.Min(p.Box.W, p.Box.H) * mm >= 6.9, p.Box.W >= r.W.M.Button, p.Box.H >= r.W.M.Button), Is.EqualTo((true, true, true)), p.Name);
        // the one that places and removes is on the list's side: the list, or a piece, is between
        foreach (bool mirrored in new[] { false, true })
        {
            r.W.Mirrored = mirrored;
            var (undo, redo, list) = (Undo().Box, Redo().Box, r.Find(r.W.Strip, "list").Box);
            Assert.That(undo.X, Is.LessThan(redo.X));
            Assert.That(mirrored ? list.X < undo.X : list.X > redo.X, Is.True, $"mirrored {mirrored}");
        }
    }

    /// <summary>A tap that bounces takes back one step, not two.</summary>
    [Test, GameData]
    public void OnAPhoneADoubleTapIsNoSecondUndo([Values("undo", "redo")] string name)
    {
        var steps = new FakeSteps { Undo = true, Redo = true };
        var r = new PhoneRig(before: steps.Wire);
        r.Tap(r.W.Strip, name, 0.2);
        r.Tap(r.W.Strip, name);
        Assert.That(steps.Presses, Is.EqualTo(new[] { name }), "a bounce");
        r.Tap(r.W.Strip, name);
        Assert.That(steps.Presses, Is.EqualTo(new[] { name, name }), "a new tap");
    }

    /// <summary>A thumb that lands on undo or redo and moves, as beside the stick, takes no step, also when it comes back.</summary>
    [Test, GameData]
    public void OnAPhoneAThumbThatMovesOnUndoIsNoStep([ValueSource(nameof(FurnitureScreens))] PhoneScreen s, [Values("undo", "redo")] string name, [Values] bool back)
    {
        var steps = new FakeSteps { Undo = true, Redo = true };
        var r = new PhoneRig(s, before: steps.Wire);
        var b = r.Find(r.W.Strip, name).Box;
        double x = b.X + b.W / 2.0, y = b.Y + b.H / 2.0, way = r.W.M.Swipe + 2;
        r.W.MouseDown(x, y);
        r.W.MouseMove(x - way, y);
        if (back) r.W.MouseMove(x, y);
        r.Lift((back ? x : x - way, y));
        Assert.That(steps.Presses, Is.Empty);
        r.Tap(r.W.Strip, name);
        Assert.That(steps.Presses, Is.EqualTo(new[] { name }), "a tap still is one");
    }

    /// <summary>Where the list's button "use" was stand undo and redo a moment later: one more tap there is none of them.</summary>
    [Test, GameData]
    public void OnAPhoneTheTapThatClosesTheListIsNoUndo([Values("undo", "redo")] string name, [Values(0.4, 0.75)] double after, [Values] bool question)
    {
        var steps = new FakeSteps { Undo = true, Redo = true };
        var r = new PhoneRig(before: steps.Wire);
        // or the tap that answers a question, for which the strip gives way
        if (question) r.W.Away = true; else r.W.OpenList(true);
        r.Frame();
        if (question) r.W.Away = false; else r.W.OpenList(false);
        r.Pass(after);
        r.Tap(r.W.Strip, name);
        Assert.That(steps.Presses, Is.Empty);
        r.Tap(r.W.Strip, name);
        Assert.That(steps.Presses, Is.EqualTo(new[] { name }));
    }

    /// <summary>Where the strip has no room for undo and redo it still has the piece in the hand and the list.</summary>
    [Test, GameData]
    public void OnAPhoneANarrowStripGoesWithoutUndoAndRedo()
    {
        var r = new PhoneRig();
        int bare = r.W.M.Gap + 2 * (r.Find(r.W.Strip, "list").Box.W + r.W.M.Gap);
        r.W.Place(new PhoneRect(r.W.M.SafeLeft, r.W.M.Gap, bare, r.W.M.SafeBottom - r.W.M.Gap), []);
        Assert.That((r.Find(r.W.Strip, "undo"), r.Find(r.W.Strip, "redo")), Is.EqualTo(((PhonePart)null, (PhonePart)null)));
        Assert.That(r.Find(r.W.Strip, "list").Box.Right, Is.LessThanOrEqualTo(r.W.Strip.Box.Right));
    }

    /// <summary>What someone else places or takes away in a planned house or a blueprint changes the amounts of the piece in the hand.</summary>
    [Test, GameData]
    public void OnAPhoneTheAmountsFollowWhatOthersPlace([Values(1, 3)] int plot)
    {
        int placed = 0;
        var r = new PhoneRig(before: x => { x.Ctx.PlotMode = () => plot; x.Ctx.PlacedById = _ => placed; x.Ctx.PlacedRevision = () => placed; });
        r.W.OpenList(true);
        Assert.That(string.Concat(r.Find(r.W.Details, "counts").Texts.Select(t => t.Text)), Does.Contain("0 / 0"));
        placed = 3;
        r.Wait();
        Assert.That(string.Concat(r.Find(r.W.Details, "counts").Texts.Select(t => t.Text)), Does.Contain("3 / 0"));
    }

    /// <summary>On every phone the pieces are wide enough for a finger, and everything stands in its window and its area.</summary>
    [Test, GameData]
    public void OnAPhoneEverythingIsInItsPlaceAndWideEnough([ValueSource(nameof(FurnitureScreens))] PhoneScreen s, [Values(1, 1.5)] double text)
    {
        var r = new PhoneRig(s, text);
        var w = r.W;
        double mm = 25.4 / s.Dpi;
        Assert.That(w.Strip.Box.H * mm, Is.LessThan(w.Piece * mm + 5), "slim");
        Assert.That(w.Strip.Box.Y, Is.GreaterThan(s.Height * 55 / 100), "in the lower part, away from where is built");
        void Check(string where)
        {
            w.Settle();
            Assert.Multiple(() =>
            {
                foreach (var a in w.Areas.Where(a => !a.Hidden && a != w.Frame && a != w.Note))
                {
                    foreach (var p in a.Parts)
                    {
                        Assert.That(new PhoneRect(0, 0, s.Width, s.Height).Has(p.Box), $"{where}, {a.Name}: {p.Name} {p.Box} is on the screen");
                        if (p.Tap != null) Assert.That(Math.Min(p.Box.W, p.Box.H) * mm, Is.GreaterThan(s.Height * mm < 60 ? 6.4 : 6.9), $"{where}, {a.Name}: {p.Name}");
                    }
                    foreach (var p in a.List?.Parts ?? new()) Assert.That(p.Box.X >= 0 && p.Box.Right <= a.List.View.W, $"{where}, {a.Name}: {p.Name} {p.Box} in {a.List.View}");
                }
                Assert.That(w.Filters.Parts.Where(p => p.LabelSize > 0).Select(p => p.LabelSize).Distinct().Count(), Is.LessThanOrEqualTo(1), $"{where}: the row's texts are of one size");
                foreach (var p in w.Goods.List?.Parts.Where(p => p.Slot >= 0 && !w.Goods.Hidden) ?? []) Assert.That(p.Box.W * mm, Is.GreaterThanOrEqualTo(8.99), p.Name);
            });
        }
        Check("strip");
        foreach (var p in w.Strip.Parts.Where(p => p.Slot >= 0)) Assert.That(p.Box.H * mm, Is.GreaterThanOrEqualTo(8.99), p.Name);
        w.OpenList(true);
        Check("list");
        r.Tap(w.Filters, "main category");
        Check("categories");
        w.ClosePopup();
        foreach (var t in r.C.Types.Skip(1).ToList()) { r.Tap(w.Types, "type " + t.Id); Check("type " + t.Id); }
    }

    [Test, GameData]
    public void OnAPhoneAHeldPieceSaysItsNameBesideTheStrip([ValueSource(nameof(FurnitureScreens))] PhoneScreen s)
    {
        var r = new PhoneRig(s);
        r.Find(r.W.Strip, "hand").Hold();
        r.W.Settle();
        Assert.That(r.W.Note.Parts.Single().Label, Is.EqualTo(r.C.Holder.Selected.Name));
        Assert.That(r.W.Note.Box.Meets(r.W.Strip.Box), Is.False);
    }

    [Test]
    public void ThePhonesStripKeepsClearOfWhatStandsThere()
    {
        var room = new PhoneRect(100, 20, 2800, 1400);
        PhoneRect Room(params PhoneRect[] taken) => PhoneFurnitureWindow.StripRoom(room, taken, 200, 500, 900, 1600, 16);
        var free = Room();
        Assert.That((free.Bottom, free.X + free.W / 2), Is.EqualTo((room.Bottom, room.X + room.W / 2)), "at the bottom, in the middle");
        var stick = new PhoneRect(100, 900, 600, 520);
        var buttons = new PhoneRect(2200, 700, 700, 720);
        var row = new PhoneRect(900, 1260, 900, 160);
        var box = Room(stick, buttons, row);
        Assert.That(box.W, Is.GreaterThanOrEqualTo(900));
        foreach (var t in new[] { stick, buttons, row }) Assert.That(box.Meets(t), Is.False, t.ToString());
        Assert.That(box.Bottom, Is.LessThanOrEqualTo(row.Y));
        // two buttons side by side, one of them left of the middle: the room beside both is found
        box = Room(new PhoneRect(1300, 1000, 300, 420), new PhoneRect(1700, 1000, 300, 420), new PhoneRect(2100, 800, 800, 620));
        Assert.That((box.X >= room.X, box.Right, box.Bottom), Is.EqualTo((true, 1300 - 16, room.Bottom)));
        // nowhere to stand: the bottom, over the rest
        Assert.That(Room(new PhoneRect(0, 0, 3000, 1440)).Bottom, Is.EqualTo(room.Bottom));
    }
}
