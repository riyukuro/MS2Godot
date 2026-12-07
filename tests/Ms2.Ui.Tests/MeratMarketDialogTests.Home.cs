using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Items;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The merat market's home page: the banners (CAdBannerManagerCli, ApplyBanners @0x1412ee610), the home rows of the 0x65
/// page list (BuildItemList @0x14130c670 -> FillBannerProducts @0x1412fa370 kind 2), the limited rows (FUN_14130db60), my shop's
/// register / remove / update answers (@0x14130e2e0, @0x14130e560, @0x14130e790), CloseMarketAndClearAds (@0x140d5a290),
/// IsLimitedProduct (@0x14130b170) and the dialog key (vfunc_13 @0x1412e9f10).</summary>
public partial class MeratMarketDialogTests
{
    const long Now = 1_800_000_000;

    static AdBannerData Banner(string id, string type = "merat", int slot = -1, long begin = Now - 10, long end = Now + 10) =>
        new(AdBannerStore.Merat, id, type, "text2", "text3", "url", slot, begin, end);

    static int FindItem(GameTables t, int[] bases, Func<ItemData, bool> want) =>
        bases.SelectMany(b => Enumerable.Range(b, 1500)).FirstOrDefault(id => t.Items.Get(id) is { } d && want(d));

    /// <summary>An item that is neither an equip nor a box, with data on both data sets.</summary>
    static int OtherItem(GameTables t)
    {
        int id = FindItem(t, new[] { 20000000, 20300000, 20100000, 30000000 }, d => !d.IsEquipItem && d.Type != 0x19);
        Assert.That(id, Is.Not.Zero, "a plain item");
        return id;
    }

    /// <summary>An equip for <paramref name="gender"/> only (2: any) with no recommended job.</summary>
    static int Equip(GameTables t, int gender)
    {
        int id = FindItem(t, new[] { 11400000, 11300000, 11500000, 11600000, 11200000 },
            d => d.IsEquipItem && d.GenderLimit == gender && d.RecommendJobs.Count == 0);
        Assert.That(id, Is.Not.Zero, "an equip of gender " + gender);
        return id;
    }

    static MeratPremiumProduct Limit(params int[] items)
    {
        var p = new MeratPremiumProduct { Id = 900, JobFlags = 0xfff, Type = 3 };
        foreach (var i in items) p.LimitProducts.Add(new MeratPremiumProduct { ItemId = i });
        return p;
    }

    /// <summary>The product rows the page's item list shows (its dataProvider, the empty slots of the page left out).</summary>
    static int ListRows(UiHost host, object page)
    {
        var dp = host.Get(host.Get(page, "m_itemList"), "dataProvider");
        int n = (int)Rt.ToNumber(host.Get(dp, "length")), rows = 0;
        for (int i = 0; i < n; i++)
            if (host.Get(dp, i.ToString(System.Globalization.CultureInfo.InvariantCulture)) is { } row && !Rt.IsNullish(row) && !Rt.IsNullish(host.Get(row, "asProductType"))) rows++;
        return rows;
    }

    // ---- held lists ----------------------------------------------------------------------------------------------------

    /// <summary>OnMainPageProducts (0x65, meratmarketman.cpp:2043-2128): page 0 holds the three home groups then the flagged products
    /// in m_228 and hands the open market its page; OnUgcProductsPacket (0x66, :2182-2209) splits by home category into m_228 /
    /// m_248; ClearLists (@0x140d57e40) on close; CloseMarketAndClearAds (@0x140d5a290, uiservice.cpp:1154) drops the lists and
    /// the ads.</summary>
    [Test]
    public void TheHomePageAnswerFillsTheHeldListsUntilTheMarketCloses()
    {
        var h = new MeratHeldProducts();
        var pages = new List<int>();
        h.ListsArrived += pages.Add;
        h.Apply(new MeretMarketBrowse { Mode = 0x65, Page = 0, HomeGroups = new[] { new List<MeratProduct> { Ad(1) }, new() { Ad(2) }, new() }, Products = { Ad(3) } });
        Assert.That(h.Premium.Select(p => p.Premium.Id), Is.EqualTo(new[] { 1, 2, 3 }));
        h.Apply(new MeretMarketBrowse { Mode = 0x65, Page = 1, Products = { Ad(4) } });
        Assert.That(h.Premium.Select(p => p.Premium.Id), Is.EqualTo(new[] { 4 }), "a new page replaces the list");
        Assert.That(pages, Is.EqualTo(new[] { 0, 1 }));

        MeratProduct Ugc(long uid, byte home) { var p = Blueprint(uid); p.Ugc.HomeCategory = home; return p; }
        h.Apply(new MeretMarketBrowse { Mode = 0x66, Products = { Ugc(10, 1), Ugc(11, 2), Ugc(12, 3) } });
        Assert.That((h.Premium.Single().Ugc.Uid, h.Second.Single().Ugc.Uid), Is.EqualTo((10L, 11L)));
        Assert.That(pages.Last(), Is.EqualTo(3));

        h.Apply(Answer(0x67, Ad(500)));
        Assert.That(h.AdProducts, Is.Not.Empty);
        h.CloseMarketAndClearAds();
        Assert.That((h.Premium.Count, h.Second.Count, h.AdProducts.Count), Is.EqualTo((0, 0, 0)));
    }

    /// <summary>OnProductRemoved (0x0e) and OnProductUpdated (0x12 / 0x13) of a held product announce it to the open market.</summary>
    [Test]
    public void ARemovedOrUpdatedHeldProductIsAnnounced()
    {
        var h = new MeratHeldProducts();
        var removed = new List<long>();
        var updated = new List<string>();
        h.Removed += p => removed.Add(p.Ugc.Uid);
        h.Updated += p => updated.Add(p.Ugc.Title);
        h.Apply(Answer(0x0b, Blueprint(7), Blueprint(8)));
        var changed = Blueprint(7);
        changed.Ugc.Title = "renamed";
        h.Apply(Answer(0x12, changed));
        h.Apply(Answer(0x13, Blueprint(99)));
        Assert.That(updated, Is.EqualTo(new[] { "renamed" }), "only a held product");
        h.Apply(new MeretMarketBrowse { Mode = 0x0e, Key = new MeratKey(0, 8), Uid = 1 });
        Assert.That(removed, Is.Empty, "another uid keeps it");
        h.Apply(new MeretMarketBrowse { Mode = 0x0e, Key = new MeratKey(0, 8), Uid = 8 });
        Assert.That(removed, Is.EqualTo(new[] { 8L }));
        Assert.That(h.Count, Is.EqualTo(1));
    }

    // ---- banners -------------------------------------------------------------------------------------------------------

    /// <summary>FUN_14096b540 (adbannermanagercli.cpp:49) -> CollectActiveBanners (:79): the banners of the type's name ("merat",
    /// any case) that are running, of the language's slot first, then of slot -1.</summary>
    [Test]
    public void TheRunningMeratBannersAreTheLanguageSlotThenTheCommonOnes()
    {
        var store = new AdBannerStore();
        store.Apply(new BannerList(new[]
        {
            Banner("common"), Banner("cash", "cash"), Banner("mine", "MERAT", slot: 3), Banner("theirs", slot: 4),
            Banner("late", begin: Now + 1), Banner("ended", end: Now), Banner("first", slot: 3),
        }));
        Assert.That(store.Running(AdBannerStore.Merat, 3, Now).Select(b => b.TypeName), Is.EqualTo(new[] { "mine", "first", "common" }));
        store.Apply(new BannerList(Array.Empty<AdBannerData>()));
        Assert.That(store.Running(AdBannerStore.Merat, 3, Now), Is.Empty, "a new list replaces the old one");
    }

    /// <summary>ApplyBanners (@0x1412ee610, uimeratmarketdialog.cpp:1457) types the banners by their id (0xcf "limited_", 0xd2
    /// "homeproduct_" with feature 0x108, else 0xcc); LoadTab(0) hands the home page the banners and homeBannerShowTick 6000
    /// (uimeratmarketdialog.cpp:2061); BuildItemList(0) with 0x108 (:5974) builds the home rows of the held page list, a hidden
    /// limited set skipped, and links the banner of a product's category to its row.</summary>
    [Test, GameData]
    public void TheHomePageGetsTheBannersAndTheHomeRowsOfThePageAnswer()
    {
        var (t, model) = Tables();
        Assert.That(t.MeratMarketHomeBannerShowTick, Is.EqualTo(6000));
        var banners = new[] { Banner("homeproduct_a"), Banner("limited_b"), Banner("other") };
        var c = new MeratMarketDialogController
        {
            Send = _ => { }, Feature = f => f == 0x108, MeratBanners = () => banners, Buyer = new MeratBuyer { ServerTime = () => Now },
        };
        var (host, errs, tick) = Load(c, model);
        Assert.That(errs, Is.Empty);
        Assert.That((c.FindBanner("homeproduct_a")?.Type, c.FindBanner("limited_b")?.Type, c.FindBanner("other")?.Type),
            Is.EqualTo(((int?)0xd2, (int?)0xcf, (int?)0xcc)));
        Assert.That(c.Tab, Is.EqualTo(0));
        var page = c.Page(0);
        Assert.That(page, Is.Not.Null, "the home page");

        int item = OtherItem(t);
        c.Held.Apply(new MeretMarketBrowse
        {
            Mode = 0x65, Page = 0,
            HomeGroups = new[] { new List<MeratProduct> { Ad(500, p => { p.Category = "homeproduct_a"; p.ItemId = item; }) }, new(), new() },
            Products = { Ad(501), Ad(502, p => { p.Type = 3; p.Flag108 = true; }) },
        });
        c.BuildItemList(0);
        tick();
        Assert.That(errs, Is.Empty);
        Assert.That(ListRows(host, page), Is.EqualTo(2), "two home rows, the hidden set skipped");
        var linked = c.FindBanner("homeproduct_a");
        Assert.That((linked.Product, linked.Key), Is.EqualTo((0, new MeratKey(0, 500))));
    }

    /// <summary>Without feature 0x108 every banner but "limited_" is 0xcc and the home page gets no home rows (the old home's
    /// FillPage rows are STILL-OPEN).</summary>
    [Test, GameData]
    public void WithoutTheNewHomeTheHomeProductBannerIsPlain()
    {
        var (_, model) = Tables();
        var c = new MeratMarketDialogController { Send = _ => { }, MeratBanners = () => new[] { Banner("homeproduct_a") } };
        var (_, errs, _) = Load(c, model);
        Assert.That(errs, Is.Empty);
        Assert.That(c.FindBanner("homeproduct_a")?.Type, Is.EqualTo(0xcc));
    }

    /// <summary>The home row (ASMeratMarketHomeProduct::vfunc_1 @0x1409bfd70): productUIType by the product type, sn, the item's
    /// icon, ugctag false, isPreview in the event period, the changeable extra button of m_n158 2, the banner's look; the limited
    /// row (@0x1409bdea0) has the name and the expired flag.</summary>
    [Test, GameData]
    public void TheHomeAndLimitedRowsCarryTheProductFields()
    {
        var (t, model) = Tables();
        int item = OtherItem(t);
        var env = new MeratRowEnv { Model = model, Now = Now };
        var p = Ad(500, m => { m.Type = 7; m.ItemId = item; m.Value158 = 2; m.Name = "box"; m.Currency = 1; m.Price = 100; m.SalePrice = 80; });
        var home = MeratMarketRows.Home(p, new MeratBanner { Name = "homeproduct_a" }, env);
        Assert.That((home["asProductType"], home["productUIType"], home["sn"], home["ugctag"], home["isPreview"], home["type"]),
            Is.EqualTo((2, 2, 500, false, false, "banner")));
        Assert.That(home["iconPath"], Is.EqualTo(t.Items.Get(item).IconPath));
        Assert.That((home["showExtraButton"], home.ContainsKey("itemName")), Is.EqualTo((true, false)));
        Assert.That((home["price"], home["priceType"]), Is.EqualTo(("100", 1)));
        var limited = MeratMarketRows.Limited(Ad(501, m => { m.Name = "set"; m.BannerTag = 3; m.StartDate = Now + 5; m.EndDate = Now + 50; }), null, env);
        Assert.That((limited["asProductType"], limited["itemName"], limited["type"], limited["bgPath"], limited["expired"]),
            Is.EqualTo((1, "set", "normal", "bg3", true)));
        Assert.That(MeratMarketRows.Home(Blueprint(5), null, env), Is.Null, "a user-designed product has no premium row");
    }

    // ---- the limited tab -----------------------------------------------------------------------------------------------

    /// <summary>IsLimitedProduct (@0x14130b170, uimeratmarketdialog.cpp:5710): the limit set split by SplitPackageItems (:2419); no
    /// item is false, only plain items is true, else an equip the local player can wear (FUN_141b48a20,
    /// uiugcitemeditdialog.cpp:2348).</summary>
    [Test, GameData]
    public void ALimitedProductNeedsAPlainItemOrAnEquipThePlayerWears()
    {
        var (t, model) = Tables();
        var c = new MeratMarketDialogController();
        Load(c, model);
        int plain = OtherItem(t), male = Equip(t, 0), female = Equip(t, 1);
        model.Player.Gender = 0;
        Assert.That(c.IsLimitedProduct(Limit()), Is.False, "an empty set");
        Assert.That(c.IsLimitedProduct(Limit(999999999)), Is.False, "an item without data");
        Assert.That(c.IsLimitedProduct(Limit(plain)), Is.True, "plain items only");
        Assert.That(c.IsLimitedProduct(Limit(male)), Is.True);
        Assert.That(c.IsLimitedProduct(Limit(female)), Is.False, "an equip of the other gender only");
        Assert.That(c.IsLimitedProduct(Limit(plain, female)), Is.False, "the equips decide");
        Assert.That(c.IsLimitedProduct(Limit(female, male)), Is.True);
        model.Player.Gender = 1;
        Assert.That(c.IsLimitedProduct(Limit(female)), Is.True);
        model.HasLocalPlayer = false;
        Assert.That(c.IsLimitedProduct(Limit(female)), Is.False, "no local player");
        Assert.That(c.IsLimitedProduct(Limit(plain)), Is.True, "plain items need no player");
    }

    /// <summary>AddEventTab (@0x1412fb7e0, uimeratmarketdialog.cpp:3112) marks the game menu once (ShowHelper); FUN_14130db60
    /// (:6171) builds the limited rows of the ad products on the limited tab.</summary>
    [Test, GameData]
    public void TheLimitedTabMarksTheMenuAndBuildsItsRows()
    {
        var (t, model) = Tables();
        var marks = new List<bool>();
        var c = new MeratMarketDialogController { OpenTab = 7, ShowHelperMark = marks.Add, Buyer = new MeratBuyer { ServerTime = () => Now } };
        var (host, errs, tick) = Load(c, model);
        int plain = OtherItem(t);
        c.Held.RequestAds(2);
        c.Held.AdProductsArrived += flags => { if ((flags & 2) != 0) c.RefreshLimitedTab(c.Held.AdProducts.Count == 0); };
        c.Held.Apply(Answer(0x67, Ad(500, p => p.LimitProducts.Add(new MeratPremiumProduct { ItemId = plain })), Ad(501)));
        for (int i = 0; i < 5; i++) tick();
        Assert.That(errs, Is.Empty);
        Assert.That(c.Tab, Is.EqualTo(7));
        Assert.That(marks, Is.EqualTo(new[] { true }));
        c.RefreshLimitedTab(false);
        tick();
        Assert.That(marks, Has.Count.EqualTo(1), "marked once");
        Assert.That(ListRows(host, c.Page(7)), Is.EqualTo(2));
    }

    // ---- my shop -------------------------------------------------------------------------------------------------------

    /// <summary>OnRegisterItem (@0x14130e2e0, :6262) adds the row on my shop's tab, OnRemoveItem (@0x14130e560, :6287) removes it by
    /// its listing id, OnUpdateItem (@0x14130e790, :6311) closes the register dialog for a product with an item.</summary>
    [Test, GameData]
    public void MyShopFollowsTheRegisterRemoveAndUpdateAnswers()
    {
        var (t, model) = Tables();
        int closed = 0;
        var c = new MeratMarketDialogController { OpenTab = 4, Send = _ => { }, CloseRegisterDialog = () => closed++ };
        var (host, errs, tick) = Load(c, model);
        Assert.That(c.Tab, Is.EqualTo(4));
        int Rows() => ListRows(host, c.Page(4));
        Assert.That(Rows(), Is.Zero);
        c.Held.Registered += c.OnRegisterItem;
        c.Held.Removed += c.OnRemoveItem;
        c.Held.Updated += c.OnUpdateItem;
        c.Held.Apply(Answer(0x0d, Blueprint(7)));
        c.Held.Apply(Answer(0x0d, Blueprint(8)));
        tick();
        Assert.That(Rows(), Is.EqualTo(2));
        Assert.That(Rt.ToString(host.Get(host.Get(c.Page(4), "m_itemCounter"), "text")), Does.Contain("2"), "RefreshMyShop");
        c.Held.Apply(new MeretMarketBrowse { Mode = 0x0e, Key = new MeratKey(0, 7), Uid = 7 });
        tick();
        Assert.That(Rows(), Is.EqualTo(1));
        var noItem = Blueprint(8);
        noItem.Ugc.ItemId = 999999999;
        c.Held.Apply(Answer(0x12, noItem));
        Assert.That(closed, Is.Zero, "no item, no close");
        var withItem = Blueprint(8);
        withItem.Ugc.ItemId = OtherItem(t);
        c.Held.Apply(Answer(0x12, withItem));
        Assert.That(closed, Is.EqualTo(1), "a product with its item");
        Assert.That(errs, Is.Empty);
    }

    // ---- the key -------------------------------------------------------------------------------------------------------

    /// <summary>vfunc_13 (@0x1412e9f10, uimeratmarketdialog.cpp:688): Enter / Tab go to the movie's onProcessKey and are taken; a
    /// closed market takes nothing.</summary>
    [Test, GameData]
    public void TheMarketTakesEnterAndTabWhileOpen()
    {
        var (_, model) = Tables();
        var c = new MeratMarketDialogController { Send = _ => { } };
        var (_, errs, tick) = Load(c, model);
        Assert.That((c.Key(true), c.Key(false)), Is.EqualTo((true, true)));
        Assert.That(errs, Is.Empty);
        c.Close();
        for (int i = 0; i < 60 && !c.IsClosed; i++) tick();
        Assert.That(c.IsClosed, Is.True);
        Assert.That(c.Key(true), Is.False);
    }

    /// <summary>CUIService::FUN_141add520 (uiservice.cpp:1129) -> FUN_141add880 (:1437) and UIMeratMarketDialog::SearchByText
    /// (uimeratmarketdialog.cpp:6551): confirm box OK opens the market (empty arg) or searches by text on tab 8.</summary>
    [Test, GameData]
    public void AskOpenMeretMarketAndSearchByTextOpenSearchTabOrInvokeMovie()
    {
        var boxes = new List<Ms2.Ui.Hud.MessageBoxData>();
        int opened = 0;
        var searched = new List<string>();

        // Cancel (result 1) does nothing
        var b0 = MeratMarketDialogController.ShowAskOpenMeretMarket("need ticket", "Ticket", boxes.Add, () => opened++, searched.Add);
        b0.Callback(1, b0);
        Assert.That((opened, searched.Count, b0.Type), Is.EqualTo((0, 0, 1)));

        // OK (result 0) with empty search arg opens market
        var b1 = MeratMarketDialogController.ShowAskOpenMeretMarket("open market", "", boxes.Add, () => opened++, searched.Add);
        b1.Callback(0, b1);
        Assert.That((opened, searched.Count), Is.EqualTo((1, 0)));

        // OK (result 0) with item name searches in market
        var b2 = MeratMarketDialogController.ShowAskOpenMeretMarket("need ticket", "Alliance Ticket", boxes.Add, () => opened++, searched.Add);
        b2.Callback(0, b2);
        Assert.That((opened, searched), Is.EqualTo((1, new[] { "Alliance Ticket" })));

        // Pre-load SearchByText opens on tab 8 and consumes PendingSearchText on LoadTab(8)
        var (_, model) = Tables();
        var c = new MeratMarketDialogController { Send = _ => { } };
        c.SearchByText("Alliance Ticket");
        Assert.That((c.OpenTab, c.PendingSearchText), Is.EqualTo((8, "Alliance Ticket")));
        var (_, errs, tick) = Load(c, model);
        tick();
        Assert.That(c.Tab, Is.EqualTo(8));
        Assert.That(c.PendingSearchText, Is.Null, "LoadTab(8) handed searchItemLinkData to the movie");

        // Loaded SearchByText invokes searchFromItemLink immediately without leaving pending text or runtime errors
        c.SearchByText("Second Query");
        tick();
        Assert.That(c.PendingSearchText, Is.Null);
        Assert.That(errs, Is.Empty);
    }
}
