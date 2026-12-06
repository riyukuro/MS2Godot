using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The merat market's three movies (uimeratmarketdialog, uimeratmarketregisterdialog, uiblueprintmarketdialog; UIMeratMarketDialog
/// vfunc_28 @0x1412ea0e0, UIMeratMarketRegisterDialog, UIBlueprintMarketDialog @0x140bb9f50): each loads and takes its init data, every
/// callback of the movie is answered, and the sends go out as packets. Runs on both data sets.</summary>
[DataFixture]
public partial class MeratMarketDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static (GameTables, UiModel) Tables()
    {
        if (packs == null)
        {
            packs = TestData.Packs(DataSets.Dir());
            src = TestData.Movies(packs);
        }
        var t = new GameTables(packs, "en");
        return (t, new UiModel(t) { HasLocalPlayer = true });
    }

    static (UiHost, IEnumerable<string>, Action) Load(UiController c, UiModel model)
    {
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 60_000_000);
        p.StageW = 1600; p.StageH = 1200;
        p.Translate = k => k.TrimStart('$');
        var host = new UiHost(p, c, model);
        Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 20; i++) p.Tick();
        return (host, rt.Errors, () => p.Tick());
    }

    static MeratProduct Blueprint(long uid, int price = 100) => new()
    {
        Kind = 1,
        Key = new MeratKey(0, uid),
        Ugc = new MeratUgcProduct
        {
            Uid = uid, ItemId = 11000000, Price = price, Title = "plan" + uid, SellerName = "maker",
            User = new MeratUgcUser(0, 1, 2, "", "maker"),
            Blueprint = new MeratBlueprint(uid + 1000, 2, 2, 2, 0, 0, 1, 2, "bp" + uid),
        },
    };

    // ---- the blueprint market ------------------------------------------------------------------------------------------

    [Test, GameData]
    public void TheBlueprintMarketLoadsAndSearchesTheFirstPage()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new BlueprintMarketDialogController { Send = sent.Add };
        var (host, errs, tick) = Load(c, model);
        Assert.That(errs, Is.Empty);
        Assert.That(c.IsClosed, Is.False);
        c.Tick();
        var search = sent.OfType<MeretMarketSearchRequest>().Single();
        Assert.That(search.Mode, Is.EqualTo(0x1c));
        Assert.That(search.Cond.Page, Is.EqualTo(1));
        c.Tick();
        Assert.That(sent, Has.Count.EqualTo(1), "a search is sent once");
    }

    [Test, GameData]
    public void TheBlueprintMarketShowsTheRowsOfAnAnswerAndPagesByRequest()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new BlueprintMarketDialogController { Send = sent.Add };
        Load(c, model);
        c.Tick();
        var browse = new MeretMarketBrowse { Mode = 0x1c, Page = 1, Total = 2, Count = 2, PerPage = 8 };
        browse.Products.Add(Blueprint(1));
        browse.Products.Add(Blueprint(2));
        c.OnBrowse(browse);
        Assert.That(c.Products, Has.Count.EqualTo(2));
        sent.Clear();
        Assert.That(c.OnCallback("onChangePageRequest", new object[] { 6, 1 }), Is.True);
        c.Tick();
        var next = sent.OfType<MeretMarketSearchRequest>().Single();
        Assert.That((next.Mode, next.Cond.PageCopy), Is.EqualTo(((byte)0x1c, 6)));
        sent.Clear();
        c.OnCallback("onChangePageRequest", new object[] { 6, -1 });
        c.Tick();
        Assert.That(sent.OfType<MeretMarketSearchRequest>().Single().Cond.Page, Is.EqualTo(2), "a step back moves the page by four");
    }

    [Test, GameData]
    public void ABannedSearchTextSendsNothing()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new BlueprintMarketDialogController { Send = sent.Add, BanText = t => t == "zzz" ? "banned " + t : null };
        Load(c, model);
        c.Tick();
        sent.Clear();
        c.SearchText("zzz");
        c.Tick();
        Assert.That(sent, Is.Empty);
        c.SearchText("ok");
        Assert.That(c.Text, Is.EqualTo("ok"));
    }

    [Test, GameData]
    public void AClosedBlueprintMarketSendsNothing()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new BlueprintMarketDialogController { Send = sent.Add };
        var (_, _, tick) = Load(c, model);
        c.Close();
        for (int i = 0; i < 60 && !c.IsClosed; i++) tick();
        Assert.That(c.IsClosed, Is.True);
        c.Tick();
        c.OnBrowse(new MeretMarketBrowse { Mode = 0x1c, Page = 1 });
        Assert.That(sent.Count(p => p is MeretMarketSearchRequest), Is.LessThanOrEqualTo(1));
    }

    [Test, GameData]
    public void ThePreviewAsksForTheBlueprintOnceAndWaitsOutTheCooldown()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var notices = new List<string>();
        long now = 1000;
        var c = new BlueprintMarketDialogController { Send = sent.Add, Notice = notices.Add, Clock = () => now, PreviewCooldownMs = () => 5000 };
        Load(c, model);
        var p1 = Blueprint(1);
        c.Preview(p1);
        Assert.That(sent.OfType<BlueprintPreviewRequest>().Single().BlueprintUid, Is.EqualTo(1001));
        c.Preview(p1);
        Assert.That(notices, Has.Count.EqualTo(1), "the same blueprint again");
        c.Preview(Blueprint(2));
        Assert.That(notices, Has.Count.EqualTo(2), "inside the cool-down");
        now += 6000;
        c.Preview(Blueprint(2));
        Assert.That(sent.OfType<BlueprintPreviewRequest>().Count(), Is.EqualTo(2));
    }

    // ---- the register dialog -------------------------------------------------------------------------------------------

    [Test, GameData]
    public void TheRegisterDialogLoadsAndAnswersEveryCallback()
    {
        var (_, model) = Tables();
        var c = new MeratMarketRegisterDialogController();
        var (_, errs, _) = Load(c, model);
        Assert.That(errs, Is.Empty);
        Assert.That(c.IsClosed, Is.False);
        // an unknown selection, an empty fee ask and a register without an item are answered and send nothing
        var sent = new List<IOutPacket>();
        c.Send = sent.Add;
        Assert.That(c.OnCallback("onChangeSelectedIndex", new object[] { -1, false, Undefined.Value }), Is.True);
        Assert.That(c.OnCallback("onGetFee", new object[] { false, Undefined.Value }), Is.True);
        Assert.That(c.OnCallback("onClickRegister", new object[] { Undefined.Value, 0, 7u, "n", "d", false }), Is.True);
        Assert.That(sent, Is.Empty);
    }

    [Test, GameData]
    public void TheRegisterDialogHasTheSlotFlagsOfTheClient()
    {
        Assert.That(MeratMarketRegisterDialogController.SlotFlags, Is.EqualTo(0x1d15));
        Assert.That(MeratMarketRegisterDialogController.ResaleSlotFlags, Is.EqualTo(0x415));
        Assert.That(MeratMarketRegisterDialogController.UiId, Is.EqualTo(0x4ec5));
    }

    // ---- the main dialog -----------------------------------------------------------------------------------------------

    [Test, GameData]
    public void TheMarketLoadsOnTheHomeTabAndAsksForTheShopsList()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new MeratMarketDialogController { Send = sent.Add };
        var (_, errs, _) = Load(c, model);
        Assert.That(errs, Is.Empty);
        Assert.That(c.Tab, Is.EqualTo(0));
        Assert.That(sent.OfType<MeretMarketTabRequest>().Any(), Is.True, "the home page's list is asked");
    }

    [Test, GameData]
    public void ChangingToTheMyShopTabAsksForTheSellersOnceAndTheLimitedTabEveryTime()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new MeratMarketDialogController { Send = sent.Add };
        c.Held.Apply(Answer(0x67, Ad(500)));
        Load(c, model);
        sent.Clear();
        Assert.That(c.OnCallback("onChangeTab", new object[] { 4 }), Is.True);
        Assert.That(c.Tab, Is.EqualTo(4));
        Assert.That(sent.OfType<MeretMarketModeRequest>().Select(m => m.Mode), Is.EqualTo(new byte[] { 0x0b, 0x0c }));
        sent.Clear();
        c.OnCallback("onChangeTab", new object[] { 4 });
        Assert.That(sent, Is.Empty, "the tab's data is loaded once");
        c.OnCallback("onChangeTab", new object[] { 7 });
        c.OnCallback("onChangeTab", new object[] { 0 });
        sent.Clear();
        c.OnCallback("onChangeTab", new object[] { 7 });
        Assert.That(sent.OfType<MeretMarketModeRequest>().Select(m => m.Mode), Is.EqualTo(new byte[] { 0x67 }));
    }

    [Test, GameData]
    public void ACategoryListIsSearchedWithTheMovieConditionAndAPageStepsBack()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new MeratMarketDialogController { Send = sent.Add };
        var (host, _, _) = Load(c, model);
        c.OnCallback("onChangeTab", new object[] { 1 });
        sent.Clear();
        var data = host.Obj(("categoryIndex", 3), ("page", 1), ("gender", 2), ("sort", host.Obj(("sortValue", 1))), ("sortJob", host.Obj(("jobCode", 200))));
        Assert.That(c.OnCallback("onChangeList", new object[] { data }), Is.True);
        c.Tick();
        var search = sent.OfType<MeretMarketSearchRequest>().Single();
        Assert.That((search.Mode, search.Cond.A, search.Cond.B), Is.EqualTo(((byte)0x1b, 3, (byte)1)));
        sent.Clear();
        Assert.That(c.OnCallback("onChangePageRequest", new object[] { 6, -1 }), Is.True);
        c.Tick();
        Assert.That(sent.OfType<MeretMarketSearchRequest>().Single().Cond.Page, Is.EqualTo(2));
    }

    [Test, GameData]
    public void TheWalletAndStoreButtonsGoToTheHost()
    {
        var (_, model) = Tables();
        var seen = new List<string>();
        var c = new MeratMarketDialogController
        {
            BuyMerat = () => seen.Add("buy"), StarShop = () => seen.Add("star"), RefreshMerat = k => seen.Add("refresh" + k),
            Command = (n, _) => seen.Add(n),
        };
        Load(c, model);
        seen.Clear();   // the movie's own OnChangeModel at its load goes to the host too
        c.OnCallback("onClickBuyMerat", Array.Empty<object>());
        c.OnCallback("onClickStarShop", Array.Empty<object>());
        c.OnCallback("onClickRefreshBlueMerat", Array.Empty<object>());
        c.OnCallback("onClickRefreshRedMerat", Array.Empty<object>());
        c.OnCallback("onClickBanner", new object[] { 1 });
        Assert.That(seen, Is.EqualTo(new[] { "buy", "star", "refresh1", "refresh2", "onClickBanner" }));
    }

    [Test, GameData]
    public void TheMarketPriceConstantsAreReadFromTheConstantsTable()
    {
        var (t, _) = Tables();
        Assert.That(t.UgcShopSellMinPrice, Is.GreaterThan(0));
        Assert.That(t.UgcShopSellMaxPrice, Is.GreaterThanOrEqualTo(t.UgcShopSellMinPrice));
        Assert.That(t.UgcShopSaleDay, Is.GreaterThan(0));
        Assert.That(t.UgcShopAdFeeMerat, Is.GreaterThanOrEqualTo(0));
    }

    [Test]
    public void TheTabsAreNamedAsTheMovieNamesThem()
    {
        Assert.That(Enumerable.Range(0, MeratMarketDialogController.TabCount).Select(MeratMarketDialogController.TabName),
            Is.EqualTo(new[] { "m_tabHome", "m_tabBlueShop", "m_tabRedShop", "m_tabDesigners", "m_tabMyShop", "m_tabBookmark", "m_tabBasket", "m_tabLimited", "m_tabSearch" }));
        Assert.That(MeratMarketDialogController.IsShopCategory(10), Is.True);
        Assert.That(MeratMarketDialogController.IsShopCategory(12), Is.True);
        Assert.That(MeratMarketDialogController.IsShopCategory(9), Is.False);
        // IsShopTab (@0x1406a5040): 10..12 only; the search categories of meratmarketcategory.xml (100-300, 40300, 40600) are not shop lists
        Assert.That(MeratMarketDialogController.IsShopCategory(13), Is.False);
        Assert.That(MeratMarketDialogController.IsShopCategory(100), Is.False);
        Assert.That(MeratMarketDialogController.IsShopCategory(40300), Is.False);
    }

    /// <summary>FillSearchData (@0x14130fc10, uimeratmarketdialog.cpp:6624-6636) through FUN_140ec1da0: on a list tab the
    /// movie's gender is kept only on a sortGender tab and its job only on a sortJob tab of the list (110000 on tab 3).</summary>
    [Test, GameData]
    public void TheSortTabOfTheCategoryKeepsTheGenderOrTheJobFilter()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new MeratMarketDialogController { Send = sent.Add, Categories = new ShopCategoryTable(packs) };
        var (host, _, _) = Load(c, model);
        c.OnCallback("onChangeTab", new object[] { 3 });
        Assert.That(c.CurrentListId(), Is.EqualTo(110000));
        MeratSearchCond Search(int category)
        {
            sent.Clear();
            var data = host.Obj(("categoryIndex", category), ("page", 1), ("gender", 1), ("sort", host.Obj(("sortValue", 1))), ("sortJob", host.Obj(("jobCode", 10))));
            c.OnCallback("onChangeList", new object[] { data });
            c.Tick();
            return sent.OfType<MeretMarketSearchRequest>().Single().Cond;
        }
        var outfit = Search(102);   // <tab id="102" sortGender="true">
        Assert.That((outfit.Kind, outfit.Mask), Is.EqualTo(((byte)2, 0xfff)), "the female filter kept, the job dropped");
        var weapon = Search(112);   // <tab id="112" sortJob="true">
        Assert.That((weapon.Kind, weapon.Mask), Is.EqualTo(((byte)3, 2)), "the gender dropped, the level 10 job mask kept");
        var none = Search(300);     // not a tab of 110000
        Assert.That((none.Kind, none.Mask), Is.EqualTo(((byte)3, 0xfff)));
    }

    /// <summary>OnGetSearchAttrVisible (@0x1412ff700, uimeratmarketdialog.cpp:3757-3768): the search panel's genderVisible /
    /// jobVisible come from the category's sort tab of the current list (FUN_140ec1da0), not from the Command host.</summary>
    [Test, GameData]
    public void TheSearchPanelShowsGenderAndJobByTheSortTab()
    {
        var (_, model) = Tables();
        var commands = new List<string>();
        var c = new MeratMarketDialogController { Send = _ => { }, Categories = new ShopCategoryTable(packs), Command = (n, _) => commands.Add(n) };
        var (host, _, _) = Load(c, model);
        c.OnCallback("onChangeTab", new object[] { 3 });
        commands.Clear();   // the tab change's own OnChangeModel
        (bool, bool) Visible(int category)
        {
            var o = host.Obj();
            Assert.That(c.OnCallback("OnGetSearchAttrVisible", new object[] { category, o }), Is.True);
            return ((bool)host.Get(o, "genderVisible"), (bool)host.Get(o, "jobVisible"));
        }
        Assert.That(Visible(102), Is.EqualTo((true, false)), "<tab id=\"102\" sortGender=\"true\">");
        Assert.That(Visible(112), Is.EqualTo((false, true)), "<tab id=\"112\" sortJob=\"true\">");
        Assert.That(Visible(300), Is.EqualTo((false, false)), "not a tab of 110000");
        Assert.That(commands, Is.Empty, "answered here, not forwarded");
    }

    /// <summary>CShopCategoryTable's sort tabs on both data sets: the merat market list 110000 and the item design list 99999
    /// (BuildShopTabs(99999): the static tabs; FUN_141b41090 keeps the sort tabs with their sortGender).</summary>
    [Test, GameData]
    public void TheSortTabsKeepTheirGenderAndJobFlags()
    {
        Tables();
        var t = new ShopCategoryTable(packs);
        Assert.That(t.SortFlags(110000, 102), Is.EqualTo((true, false)));
        Assert.That(t.SortFlags(110000, 112), Is.EqualTo((false, true)));
        Assert.That(t.SortFlags(0, 102), Is.EqualTo((false, false)), "FUN_140ec1da0 returns for category 0");
        Assert.That(t.SortFlags(110000, 99), Is.EqualTo((false, false)));
        var design = t.StaticTabs(99999);
        Assert.That(design.Select(x => x.Id), Is.EqualTo(new[] { 0, 60001, 60002, 60003, 60004, 60005, 60006, 60007, 60008, 60009, 60010, 60011 }));
        Assert.That(design.All(x => x.IsSort), Is.True);
        Assert.That(design.Select(x => x.SortGender), Is.EqualTo(Enumerable.Repeat(true, 10).Concat(new[] { false, false })));
        var tables = new GameTables(packs, "en");
        Assert.That(design.Select(x => tables.CategoryName(x.NameId)), Has.All.Not.Empty, "string table 13 names every design category");
    }

    [Test, GameData]
    public void ACategoryAboveTheShopListsIsSearchedNotAskedAsAShopList()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new MeratMarketDialogController { Send = sent.Add };
        var (host, _, _) = Load(c, model);
        c.OnCallback("onChangeTab", new object[] { 1 });
        sent.Clear();
        var data = host.Obj(("categoryIndex", 102), ("page", 1), ("gender", 2), ("sort", host.Obj(("sortValue", 1))), ("sortJob", host.Obj(("jobCode", 200))));
        c.OnCallback("onChangeList", new object[] { data });
        c.Tick();
        Assert.That(sent.OfType<MeretMarketTabRequest>(), Is.Empty, "102 is a search category");
        Assert.That(sent.OfType<MeretMarketSearchRequest>().Single().Cond.A, Is.EqualTo(102));
        sent.Clear();
        data = host.Obj(("categoryIndex", 10), ("page", 1), ("gender", 2), ("sort", host.Obj(("sortValue", 1))), ("sortJob", host.Obj(("jobCode", 200))));
        c.OnCallback("onChangeList", new object[] { data });
        c.Tick();
        // ApplySearch returns at IsShopTab before RequestPending: a shop list picked on the page asks nothing here
        Assert.That(sent, Is.Empty, "a shop category is not searched (uimeratmarketdialog.cpp ApplySearch)");
        Assert.That(c.Category, Is.EqualTo(10));
    }

    [Test, GameData]
    public void TheSearchButtonClearsTheConditionSendsTheTabIndexAndShowsTheSearchTab()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new MeratMarketDialogController { Send = sent.Add };
        var (host, _, _) = Load(c, model);
        // the designers' entry of the search drop-down (tabIndex 3): OnClickSearchAll -> ApplySearchAll(bAll) -> vfunc_15 sends mode 0x68
        // with SendMeretMarketMode104's trailer = the condition's tab index (uimeratmarketdialog.cpp:936)
        host.Set(host.Get(host.Entity, "m_inputSearchAll"), "text", "chair");
        var drop = host.Get(host.Entity, "m_dropDownSearchAll");
        host.Set(drop, "selectedIndex", 2);
        Assert.That(Ms2.Avm2.Rt.ToNumber(host.Get(host.Invoke(drop, "getItemData", 2), "tabIndex")), Is.EqualTo(3));
        sent.Clear();
        Assert.That(c.OnCallback("onClickSearchAll", new object[] { null }), Is.True);
        Assert.That(c.Tab, Is.EqualTo(8), "changeTabToSearch after every press (uimeratmarketdialog.cpp:4052)");
        c.Tick();
        var s = sent.OfType<MeretMarketSortedSearchRequest>().Last();
        Assert.That((s.Cond.Text, s.Sort, c.SearchTabIndex, c.SearchCurrency), Is.EqualTo(("chair", (byte)3, 3, 1)));
        Assert.That(s.Cond.D, Is.EqualTo(0), "Clear sets the reset byte 0");
    }

    [Test, GameData]
    public void AResaleSendsTheHeldProductsOwnUidAndNothingWithoutIt()
    {
        var (t, model) = Tables();
        int itemId = new[] { 11000000, 34000002, 20000001 }.First(i => t.Items.Get(i) != null);
        var product = new MeratProduct
        {
            Kind = 1, Key = new MeratKey(0, 777),
            Ugc = new MeratUgcProduct { Uid = 555, ItemId = itemId, Price = 100, Title = "chair", SellerName = "maker", User = new MeratUgcUser(0, 1, 2, "", "maker") },
        };
        MeratProduct held = product;
        Func<int, MessageBoxData, bool> answer = null;
        var sent = new List<IOutPacket>();
        var c = new MeratMarketRegisterDialogController
        {
            ResaleKey = new MeratKey(0, 777), Mode = 1, FindProduct = k => k == held?.Key ? held : null, Send = sent.Add,
            ShowTermsBox = (_, _, _, cb) => { answer = cb; return null; },
        };
        var (host, errs, _) = Load(c, model);
        Assert.That(c.IsClosed, Is.False, string.Join("; ", errs));
        var slot = host.Obj(("productOID", "U_777"));
        Assert.That(c.OnCallback("onClickReRegister", new object[] { slot, 0, 7u, "chair", "a chair", false }), Is.True);
        Assert.That(answer, Is.Not.Null, "the terms box");
        answer(0, null);
        // SendMeretMarketMode18 (meratmarketman.cpp:495-504): FindProduct(key of the ugc id) and the product's m_n20
        Assert.That(sent.OfType<MeretMarketResaleRequest>().Single().Product.Product, Is.EqualTo(555));
        sent.Clear();
        held = null;
        answer(0, null);
        Assert.That(sent, Is.Empty, "no held product, no send");
    }

    [Test, GameData]
    public void TheBlueprintListResetsAndClosingForgetsThePreview()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var notices = new List<string>();
        long now = 1000;
        var c = new BlueprintMarketDialogController { Send = sent.Add, Notice = notices.Add, Clock = () => now, PreviewCooldownMs = () => 5000 };
        var (host, _, _) = Load(c, model);
        c.Tick();
        // vfunc_28 onChangeList: ChangeList(data, false), whatever the movie passes second
        c.OnCallback("onChangeList", new object[] { host.Invoke(host.Entity, "getSearchData"), true });
        Assert.That(c.Reset, Is.False);
        c.Preview(Blueprint(1));
        Assert.That(sent.OfType<BlueprintPreviewRequest>().Count(), Is.EqualTo(1));
        // vfunc_26 (@0x140bbab60) clears the held preview id and time with the dialog
        c.Close();
        Assert.That(notices, Is.Empty);
        sent.Clear();
        c.Preview(Blueprint(1));
        Assert.That(notices, Is.Empty, "the preview of a closed dialog is forgotten");
        Assert.That(sent.OfType<BlueprintPreviewRequest>().Count(), Is.EqualTo(1));
    }

    // ---- the held products, the register checks, the blueprint search ----------------------------------------------

    static MeratProduct Held(long key, long uid, int category, long lookUid = 0, long musicItem = 0, byte state = 2) => new()
    {
        Kind = 1,
        Key = new MeratKey(0, key),
        Ugc = new MeratUgcProduct
        {
            Uid = uid, ItemId = 11000000, CategoryId = category, Title = "t", SellerName = "maker", State = state,
            Look = lookUid != 0 ? new UgcLook { Uid = lookUid } : null,
            Music = musicItem != 0 ? new MeratMusicNote(musicItem, 1, 0, "", "song", "", 0, 0, 0, "") : null,
        },
    };

    static MeretMarketBrowse Answer(byte mode, params MeratProduct[] products)
    {
        var b = new MeretMarketBrowse { Mode = mode };
        b.Products.AddRange(products);
        return b;
    }

    /// <summary>CMeratMarketMan's held products: 0x0b replaces the list, 0x0d adds and announces a new key, 0x0e removes the key
    /// only for its uid, 0x15 changes the state and announces it; FindProductByDesignUid / FindProductByMusicUid
    /// (meratmarketman.cpp:769/783) find by the look uid and the music block's item uid.</summary>
    [Test]
    public void TheHeldProductsFollowTheSellersAnswers()
    {
        var h = new MeratHeldProducts();
        h.Apply(Answer(0x0b, Held(1, 10, 100, lookUid: 55), Held(2, 20, 400, musicItem: 99)));
        Assert.That((h.Count, h.DesignCount), Is.EqualTo((2, 1)));
        Assert.That(h.FindByDesignUid(55)?.Key.UgcId, Is.EqualTo(1));
        Assert.That(h.FindByMusicUid(99)?.Key.UgcId, Is.EqualTo(2));
        Assert.That(h.FindByMusicUid(55), Is.Null, "a design is not a music product");
        var registered = new List<long>();
        var changed = new List<long>();
        h.Registered += p => registered.Add(p.Key.UgcId);
        h.StateChanged += p => changed.Add(p.Key.UgcId);
        h.Apply(Answer(0x0d, Held(3, 30, 100, lookUid: 56)));
        h.Apply(Answer(0x0d, Held(3, 30, 100, lookUid: 56)));
        Assert.That(registered, Is.EqualTo(new long[] { 3 }), "a held key is not announced again");
        h.Apply(new MeretMarketBrowse { Mode = 0x0e, Key = new MeratKey(0, 3), Uid = 31 });
        Assert.That(h.Count, Is.EqualTo(3), "another uid keeps the product");
        h.Apply(new MeretMarketBrowse { Mode = 0x0e, Key = new MeratKey(0, 3), Uid = 30 });
        Assert.That(h.Count, Is.EqualTo(2));
        h.Apply(new MeretMarketBrowse { Mode = 0x15, Key = new MeratKey(0, 1), State = 4, SaleKind = 2, Time = 77 });
        Assert.That((h.Find(new MeratKey(0, 1)).Ugc.State, h.Find(new MeratKey(0, 1)).Ugc.SaleEnd), Is.EqualTo(((byte)4, 77L)));
        Assert.That(changed, Is.EqualTo(new long[] { 1 }));
        h.Apply(Answer(0x0b));
        Assert.That(h.Count, Is.EqualTo(0));
    }

    /// <summary>OnBookMarkList clears and adds, OnBookMarkAdded skips a held id, OnBookMarkRemoved drops it; AddBookMark keeps at most 16
    /// (meratmarketman.cpp:1002-1023).</summary>
    [Test]
    public void TheHeldBookmarksStopAtSixteen()
    {
        var h = new MeratHeldProducts();
        var list = new MeretMarketBrowse { Mode = 0x16, BookMarks = new() };
        for (int i = 1; i <= 17; i++) list.BookMarks.Add(new MeratBookMark(0, i, "s" + i, ""));
        h.Apply(list);
        Assert.That(h.BookMarkCount, Is.EqualTo(16));
        Assert.That(h.HasBookMark(17), Is.False);
        h.Apply(new MeretMarketBrowse { Mode = 0x18, Id = 3 });
        Assert.That(h.BookMarkCount, Is.EqualTo(15));
        h.Apply(new MeretMarketBrowse { Mode = 0x17, BookMarks = new() { new MeratBookMark(0, 5, "s5", "") } });
        Assert.That(h.BookMarkCount, Is.EqualTo(15), "a held id is not added twice");
        h.Apply(new MeretMarketBrowse { Mode = 0x17, BookMarks = new() { new MeratBookMark(0, 3, "s3", "") } });
        Assert.That(h.BookMarkCount, Is.EqualTo(16));
    }

    /// <summary>GetRegisteredDesignCount, FUN_1406a50b0 (meratmarketbasketinfo.cpp:2355): only the designs on sale (state 2)
    /// count toward the register fee; a pending, expired or sold design and a music score do not.</summary>
    [Test]
    public void TheRegisterFeeCountsOnlyTheDesignsOnSale()
    {
        var h = new MeratHeldProducts();
        h.Apply(Answer(0x0b, Held(1, 10, 100, lookUid: 55), Held(2, 20, 100, lookUid: 56, state: 1), Held(3, 30, 100, lookUid: 57, state: 3),
            Held(4, 40, 100, lookUid: 58, state: 4), Held(5, 50, 400, musicItem: 99)));
        Assert.That((h.Count, h.DesignCount), Is.EqualTo((5, 1)));
        Assert.That(MeratHeldProducts.RegisterFee(h.DesignCount), Is.EqualTo(30));
    }

    /// <summary>The Maple2 server's register fee (UgcMarketRules.RegisterFee): nothing without a listing, 30 from one, 50 from two,
    /// 100 from nine.</summary>
    [Test]
    public void TheRegisterFeeFollowsTheHeldDesignCount()
    {
        Assert.That(new[] { 0, 1, 2, 8, 9, 40 }.Select(n => MeratHeldProducts.RegisterFee(n)), Is.EqualTo(new long[] { 0, 30, 50, 50, 100, 100 }));
    }

    /// <summary>IsAlreadyListed (@0x141319f10): a design by its ugc uid, a written score by its item uid; an empty score is never
    /// listed.</summary>
    [Test]
    public void AnItemIsListedByItsDesignOrItsWrittenScore()
    {
        var h = new MeratHeldProducts();
        h.Apply(Answer(0x0b, Held(1, 10, 100, lookUid: 55), Held(2, 20, 400, musicItem: 99)));
        var design = Ms2.Ui.Items.Item.Create(new Ms2.Ui.Items.ItemData { Id = 11000000, Type = 0x16 }, 0);
        design.Record = new EquipItem { Ugc = new UgcLook { Uid = 55 } };
        Assert.That(h.IsListed(design), Is.True);
        design.Record.Ugc.Uid = 54;
        Assert.That(h.IsListed(design), Is.False);
        var score = Ms2.Ui.Items.Item.Create(new Ms2.Ui.Items.ItemData { Id = 35000001, Type = 0xc }, 0);
        score.Uid = 99;
        score.Record = new EquipItem { HasMusic = true, MusicWriter = "me" };
        Assert.That(h.IsListed(score), Is.True);
        score.Record.MusicWriter = "";
        Assert.That(h.IsListed(score), Is.False, "an empty score");
    }

    static (MeratMarketRegisterDialogController, List<MessageBoxData>, List<IOutPacket>, Func<Func<int, MessageBoxData, bool>>) Register(
        UiModel model, Ms2.Ui.Items.Item item, Action<MeratMarketRegisterDialogController> setup = null)
    {
        var boxes = new List<MessageBoxData>();
        var sent = new List<IOutPacket>();
        Func<int, MessageBoxData, bool> terms = null;
        var c = new MeratMarketRegisterDialogController
        {
            Candidates = () => new[] { item }, ShowData = boxes.Add, Send = sent.Add, PlaySound = _ => { },
            ShowTermsBox = (_, _, _, cb) => { terms = cb; return null; },
        };
        setup?.Invoke(c);
        var (_, errs, _) = Load(c, model);
        Assert.That(c.IsClosed, Is.False, string.Join("; ", errs));
        return (c, boxes, sent, () => terms);
    }

    static object[] RegisterArgs(MeratMarketRegisterDialogController c, long uid) =>
        new object[] { c.Host.Obj(("itemGUID", uid.ToString())), 0, 7u, "chair", "a chair", false };

    /// <summary>OnClickRegister's FUN_140ebc4a0 (uimeratmarketregisterdialog.cpp:~970): at 100 held products the notice
    /// BlockFormat(0xa29, 100) and nothing more; below it the terms box. A registered listing raises guide trigger 5.</summary>
    [Test, GameData]
    public void TheHundredthProductIsRefusedWithTheCapNotice()
    {
        var (t, model) = Tables();
        var item = Ms2.Ui.Items.Item.Create(new Ms2.Ui.Items.ItemData { Id = 11000000, Type = 0x16 }, 0);
        item.Uid = 7;
        int count = 100;
        var guides = new List<int>();
        var (c, boxes, sent, terms) = Register(model, item, r => { r.ProductCount = () => count; r.GuideTrigger = guides.Add; });
        Assert.That(c.OnCallback("onClickRegister", RegisterArgs(c, 7)), Is.True);
        Assert.That(boxes.Select(b => b.Msg), Is.EqualTo(new[] { Ms2.Quest.ClientFormat.Format(t.Common(0xa29) ?? "", 100) }));
        Assert.That(terms(), Is.Null);
        count = 99;
        boxes.Clear();
        c.OnCallback("onClickRegister", RegisterArgs(c, 7));
        Assert.That(boxes, Is.Empty);
        Assert.That(terms(), Is.Not.Null);
        terms()(0, null);
        Assert.That(sent.OfType<MeretMarketAddProductRequest>().Count(), Is.EqualTo(1));
        Assert.That(guides, Is.EqualTo(new[] { 5 }));
    }

    /// <summary>SendRegisterRequest's fee check: a fee that changed since it was shown asks to refresh it
    /// (s_ugc_itemedit_error_check_register_fee) and sends nothing; the box's OK runs OnForceUpdateFeeMsgBox (@0x141319180).</summary>
    [Test, GameData]
    public void AChangedFeeAsksToRefreshItAndSendsNothing()
    {
        var (_, model) = Tables();
        var item = Ms2.Ui.Items.Item.Create(new Ms2.Ui.Items.ItemData { Id = 11000000, Type = 0x16 }, 0);
        item.Uid = 7;
        long fee = 30;
        var (c, boxes, sent, terms) = Register(model, item, r => r.Fee = _ => fee);
        c.OnCallback("onChangeSelectedIndex", new object[] { 0, false, c.Host.Obj() });
        c.OnCallback("onClickRegister", RegisterArgs(c, 7));
        fee = 50;
        terms()(0, null);
        Assert.That(sent, Is.Empty);
        var box = boxes.Single();
        Assert.That(box.HasCallback, Is.True);
        Assert.That(box.Callback(0, box), Is.True);
        Assert.That(c.IsClosed, Is.False);
    }

    /// <summary>OnChangeSelectedIndex (@0x14131c570): the selection plays Market_ItemChoice and changes the fee even when the movie
    /// passes no object; GetSellPriceRange gives a score the script's lowest price, a design its table row's.</summary>
    [Test, GameData]
    public void ASelectionWithoutAnObjectStillPlaysTheSoundAndTheScoreKeepsItsLowestPrice()
    {
        var (t, model) = Tables();
        var item = Ms2.Ui.Items.Item.Create(new Ms2.Ui.Items.ItemData { Id = 35000001, Type = 0xc }, 0);
        item.Uid = 8;
        var sounds = new List<string>();
        var (c, _, _, _) = Register(model, item, r => r.PlaySound = sounds.Add);
        Assert.That(c.OnCallback("onChangeSelectedIndex", new object[] { 0, false, Undefined.Value }), Is.True);
        Assert.That(c.Selected, Is.SameAs(item));
        Assert.That(sounds, Is.EqualTo(new[] { "Market_ItemChoice" }));
        Assert.That(c.SellPriceRange(item.Data).Min, Is.EqualTo(15));
        var row = t.UgcDesigns.All.FirstOrDefault(r => r.MarketMinPrice > 0);
        if (row != null)
        {
            var (min, max) = c.SellPriceRange(new Ms2.Ui.Items.ItemData { Id = row.ItemId, Type = 0x16 });
            Assert.That(min, Is.EqualTo(row.MarketMinPrice));
            Assert.That(max, Is.GreaterThanOrEqualTo(min));
        }
        Assert.That(c.Key(true), Is.True, "Tab goes to onProcessKey");
        Assert.That(c.Key(false), Is.False, "only Tab");
    }

    /// <summary>The resale form: the tags are m_str200 up to its last ','; a resale does not raise the guide trigger, and
    /// Close (vfunc_67) puts the mode and key back to a new listing.</summary>
    [Test, GameData]
    public void TheResaleTagsDropTheNameAndCloseForgetsTheResale()
    {
        Assert.That(MeratMarketRegisterDialogController.TagsHead("red,chair,My Chair"), Is.EqualTo("red,chair"));
        Assert.That(MeratMarketRegisterDialogController.TagsHead("My Chair"), Is.EqualTo(""));
        Assert.That(MeratMarketRegisterDialogController.TagsHead(null), Is.EqualTo(""));
        var (t, model) = Tables();
        int itemId = new[] { 11000000, 34000002, 20000001 }.First(i => t.Items.Get(i) != null);
        var product = new MeratProduct
        {
            Kind = 1, Key = new MeratKey(0, 777),
            Ugc = new MeratUgcProduct { Uid = 555, ItemId = itemId, Price = 100, Title = "a,b,chair", SellerName = "maker", User = new MeratUgcUser(0, 1, 2, "", "maker") },
        };
        var guides = new List<int>();
        Func<int, MessageBoxData, bool> answer = null;
        var sent = new List<IOutPacket>();
        var c = new MeratMarketRegisterDialogController
        {
            ResaleKey = new MeratKey(0, 777), Mode = 1, FindProduct = k => k == product.Key ? product : null, Send = sent.Add,
            GuideTrigger = guides.Add, ShowTermsBox = (_, _, _, cb) => { answer = cb; return null; },
        };
        var (host, errs, _) = Load(c, model);
        Assert.That(c.IsClosed, Is.False, string.Join("; ", errs));
        c.OnCallback("onClickReRegister", new object[] { host.Obj(("productOID", "U_777")), 0, 7u, "chair", "a chair", false });
        answer(0, null);
        Assert.That(sent.OfType<MeretMarketResaleRequest>().Count(), Is.EqualTo(1));
        Assert.That(guides, Is.Empty);
        c.Close();
        Assert.That((c.Mode, c.ResaleKey), Is.EqualTo((0, new MeratKey(0, 0))));
    }

    /// <summary>onClickBookMark (uimeratmarketdialog.cpp:836-846): at 16 bookmarks the notice BlockFormat(0xa1e, 16) instead of the
    /// bookmark flow.</summary>
    [Test, GameData]
    public void ASeventeenthBookmarkShowsTheCapNotice()
    {
        var (t, model) = Tables();
        int count = 16;
        var boxes = new List<MessageBoxData>();
        var commands = new List<string>();
        var c = new MeratMarketDialogController { BookMarkCount = () => count, ShowData = boxes.Add, Command = (n, _) => commands.Add(n) };
        Load(c, model);
        Assert.That(c.OnCallback("onClickBookMark", new object[] { 1 }), Is.True);
        Assert.That(boxes.Select(b => b.Msg), Is.EqualTo(new[] { Ms2.Quest.ClientFormat.Format(t.Common(0xa1e) ?? "", 16) }));
        Assert.That(commands, Does.Not.Contain("onClickBookMark"));
        count = 15;
        c.OnCallback("onClickBookMark", new object[] { 1 });
        Assert.That(commands, Does.Contain("onClickBookMark"));
    }

    /// <summary>OnChangeTab (@0x1412fdf30, uimeratmarketdialog.cpp:3482-3489): leaving the event tab when the event is over hides
    /// the tab and clears m_2f2; BuildTabs sets it when it adds the tab.</summary>
    [Test, GameData]
    public void LeavingAnEndedEventTabClearsTheEventFlag()
    {
        var (_, model) = Tables();
        var c = new MeratMarketDialogController();
        c.Held.Apply(Answer(0x67, Ad(500)));
        Load(c, model);
        Assert.That(c.LimitedShown, Is.True);
        c.OnCallback("onChangeTab", new object[] { 7 });
        c.OnCallback("onChangeTab", new object[] { 0 });
        Assert.That(c.LimitedShown, Is.True, "the event still runs");
        c.OnCallback("onChangeTab", new object[] { 7 });
        Assert.That((c.Held.AdProducts.Count, c.Held.AdFlags), Is.EqualTo((0, 2)), "a loaded limited tab asks for the ads again");
        Assert.That(c.HasEventTab(), Is.True, "the shown tab holds while its answer is out");
        c.Held.Apply(Answer(0x67));
        c.OnCallback("onChangeTab", new object[] { 0 });
        Assert.That(c.LimitedShown, Is.False);
    }

    /// <summary>A premium ad product every job may buy, on sale without dates.</summary>
    static MeratProduct Ad(int id, Action<MeratPremiumProduct> set = null)
    {
        var p = new MeratPremiumProduct { Id = id, JobFlags = 0xfff };
        set?.Invoke(p);
        return new MeratProduct { Kind = 0, Key = new MeratKey(0, id), Premium = p };
    }

    /// <summary>vfunc_65 (@0x1412ec7d0, uimeratmarketdialog.cpp:1157-1178): the open asks for the sale settings (0x6b), the bookmarks
    /// (0x16) and the ads of flag 2 (0x67, SendMeretMarketMode103 drops the held ads first).</summary>
    [Test]
    public void TheOpenAsksForTheSettingsTheBookmarksAndTheAds()
    {
        var sent = new List<IOutPacket>();
        var c = new MeratMarketDialogController { Send = sent.Add };
        c.Held.Apply(Answer(0x67, Ad(500)));
        c.Open();
        Assert.That(sent.OfType<MeretMarketModeRequest>().Select(m => m.Mode), Is.EqualTo(new byte[] { 0x6b, 0x16, 0x67 }));
        Assert.That((c.Held.AdProducts.Count, c.Held.AdFlags), Is.EqualTo((0, 2)));
    }

    /// <summary>A GMS2 server has no case for the MeretMarket modes 0x6b and 0x67: the open asks for the bookmarks only and keeps the
    /// held ads, and the limited tab sends no 0x67 either.</summary>
    [Test]
    public void TheGms2OpenAsksForTheBookmarksOnly()
    {
        var sent = new List<IOutPacket>();
        var c = new MeratMarketDialogController { Send = sent.Add, Gms2 = true };
        c.Held.Apply(Answer(0x67, Ad(500)));
        c.Open();
        Assert.That(sent.OfType<MeretMarketModeRequest>().Select(m => m.Mode), Is.EqualTo(new byte[] { 0x16 }));
        Assert.That((c.Held.AdProducts.Count, c.Held.AdFlags), Is.EqualTo((1, 0)));
    }

    /// <summary>vfunc_65 (uimeratmarketdialog.cpp:1157-1178) runs before the movie loads: its 0x67 request drops the ads of an earlier
    /// answer, so BuildTabs adds no limited tab, and the new answer appends it (RefreshLimitedTab). Loading first would build the tab
    /// from the old ads, and the open's reset of m_2f1 would let the answer append a second one.</summary>
    [Test, GameData]
    public void TheOpenBeforeTheLoadBuildsNoLimitedTabFromEarlierAds()
    {
        var (_, model) = Tables();
        var early = new MeratMarketDialogController();
        early.Held.Apply(Answer(0x67, Ad(500)));
        Load(early, model);
        Assert.That(early.LimitedShown, Is.True, "held ads at the load build the limited tab");

        var c = new MeratMarketDialogController();
        c.Held.Apply(Answer(0x67, Ad(500)));
        c.Held.AdProductsArrived += flags => { if ((flags & 2) != 0) c.RefreshLimitedTab(c.Held.AdProducts.Count == 0); };
        c.Open();
        var (_, errs, tick) = Load(c, model);
        Assert.That(errs, Is.Empty);
        Assert.That(c.LimitedShown, Is.False, "the open dropped the earlier ads before the load");
        c.Held.Apply(Answer(0x67, Ad(501)));
        for (int i = 0; i < 5; i++) tick();
        Assert.That(errs, Is.Empty);
        Assert.That(c.LimitedShown, Is.True, "the answer appends the limited tab");
    }

    /// <summary>BuildTabs (uimeratmarketdialog.cpp:3139) adds the limited tab only when HasEventTab (@0x14130b490, :5748-5771) finds an
    /// ad product; RefreshLimitedTab (@0x14130ce70, :6049), on the 0x67 answer of flag 2, appends it to the open market and opens it
    /// when it is the asked tab with a limited product (DefaultTab @0x14130abd0).</summary>
    [Test, GameData]
    public void TheAdAnswerAppendsTheLimitedTabToTheOpenMarket()
    {
        var (t, model) = Tables();
        var c = new MeratMarketDialogController { OpenTab = 7 };
        var (_, errs, tick) = Load(c, model);
        Assert.That(errs, Is.Empty);
        Assert.That(c.LimitedShown, Is.False, "no ads: no limited tab");
        Assert.That(c.Tab, Is.Not.EqualTo(7), "the asked limited tab needs a limited product");
        c.Held.RequestAds(2);
        c.Held.AdProductsArrived += flags => { if ((flags & 2) != 0) c.RefreshLimitedTab(c.Held.AdProducts.Count == 0); };
        int other = OtherItem(t);
        c.Held.Apply(Answer(0x67, Ad(500, p => p.LimitProducts.Add(new MeratPremiumProduct { ItemId = other }))));
        for (int i = 0; i < 5; i++) tick();
        Assert.That(errs, Is.Empty);
        Assert.That(c.LimitedShown, Is.True);
        Assert.That(c.Tab, Is.EqualTo(7));
    }

    /// <summary>An empty answer skips the refresh (OnAdProducts passes m_270.IsEmpty()), and an ad the buyer cannot take adds no tab.</summary>
    [Test, GameData]
    public void AnAdTheBuyerCannotTakeAddsNoLimitedTab()
    {
        var (_, model) = Tables();
        var c = new MeratMarketDialogController { Buyer = new MeratBuyer { JobGroup = () => 10 } };
        Load(c, model);
        c.Held.Apply(Answer(0x67, Ad(500, p => p.JobFlags = 1)));
        c.RefreshLimitedTab(false);
        Assert.That(c.LimitedShown, Is.False);
        c.Held.Apply(Answer(0x67, Ad(501, p => p.FlagF0 = true)));
        Assert.That(c.HasEventTab(), Is.True, "m_bf0 skips the buyer checks of the loose test");
    }

    /// <summary>OnChangeTab (uimeratmarketdialog.cpp:3497-3501): leaving my shop sets the seller state 0 (SetSellerState
    /// meratmarketman.cpp:963) and refreshes the shop.</summary>
    [Test, GameData]
    public void LeavingMyShopClearsTheSellerState()
    {
        var (_, model) = Tables();
        var c = new MeratMarketDialogController();
        c.Held.SetSellerState(1);
        Load(c, model);
        c.OnCallback("onChangeTab", new object[] { 4 });
        Assert.That(c.Held.SellerState, Is.EqualTo(1), "my shop keeps it");
        c.OnCallback("onChangeTab", new object[] { 0 });
        Assert.That(c.Held.SellerState, Is.EqualTo(0));
    }

    /// <summary>OnAdProducts (@0x140d5c2f0, meratmarketman.cpp:2129-2181) keeps the premium ads only, hands the dialog the flags and clears
    /// them; OnSaleNoticeTimes (@0x140d5de90, :2454-2466) keeps the sales total and writes the sale end into every held product.</summary>
    [Test]
    public void TheHeldAdsAndSaleNoticeFollowTheAnswers()
    {
        var h = new MeratHeldProducts();
        var flags = new List<int>();
        h.AdProductsArrived += flags.Add;
        h.RequestAds(2);
        h.Apply(Answer(0x67, Ad(500), Held(1, 10, 100), Ad(501)));
        Assert.That(h.AdProducts.Select(p => p.Premium.Id), Is.EqualTo(new[] { 500, 501 }));
        Assert.That((flags.Single(), h.AdFlags), Is.EqualTo((2, 0)));
        h.Apply(Answer(0x0b, Held(1, 10, 100), Held(2, 20, 400)));
        h.Apply(new MeretMarketBrowse { Mode = 0x1a, SalesTotal = 900, SaleEnd = 1234 });
        Assert.That(h.SalesTotal, Is.EqualTo(900));
        Assert.That(h.Find(new MeratKey(0, 1)).Ugc.Time88, Is.EqualTo(1234));
        Assert.That(h.Find(new MeratKey(0, 2)).Ugc.Time88, Is.EqualTo(1234));
        h.Clear();
        Assert.That((h.AdProducts.Count, h.SellerState), Is.EqualTo((0, 0)));
    }

    /// <summary>IsProductAvailable (@0x140d5b4c0, meratmarketman.cpp:2909) and IsLevelAllowed (@0x140ebfc70, uimeratmarketcommon.cpp:832).</summary>
    [Test]
    public void TheAdProductChecksFollowTheClient()
    {
        var buyer = new MeratBuyer { Level = () => 30, LevelCap = () => 70, JobGroup = () => 10, ServerTime = () => 1000 };
        bool Avail(bool strict, Action<MeratPremiumProduct> set) => MeratProductRules.IsAvailable(Ad(1, set), strict, buyer);
        Assert.That(Avail(true, _ => { }), Is.True);
        Assert.That(Avail(false, p => p.Flag108 = true), Is.False, "hidden");
        Assert.That(Avail(true, p => p.MinLevel = 40), Is.False);
        Assert.That(Avail(false, p => { p.MinLevel = 40; p.FlagF0 = true; }), Is.True, "m_bf0 skips the buyer checks when loose");
        Assert.That(Avail(true, p => p.JobFlags = 1), Is.False, "the knight bit is 2");
        Assert.That(Avail(true, p => p.AchievementId = 5), Is.False, "the achievement is not started");
        Assert.That(Avail(true, p => { p.StartDate = 2000; p.EndDate = 3000; }), Is.False, "not on sale yet");
        Assert.That(Avail(false, p => { p.StartDate = 2000; p.EndDate = 3000; p.BuyLimitReset = 1; }), Is.True, "a loose check with a limit reset");
        Assert.That(Avail(false, p => { p.StartDate = 2000; p.EndDate = 3000; p.BuyLimitReset = 99; }), Is.False);
        Assert.That(Avail(true, p => { p.Type = 3; p.LimitCount = 5; p.SoldCount = 5; }), Is.False, "sold out");
        Assert.That(Avail(true, p => { p.StartDate = 500; p.EndDate = 900; p.EventStart = 900; p.EventEnd = 2000; p.BuyLimitReset = 1; }), Is.False,
            "the strict check refuses a product off sale");
        Assert.That(MeratProductRules.IsLevelAllowed(80, new MeratPremiumProduct { MinLevel = 10 }, 70), Is.False, "0 is the level cap");
        Assert.That(MeratProductRules.IsLevelAllowed(0, new MeratPremiumProduct { MinLevel = 10 }, 70), Is.True);
    }

    /// <summary>ShowSearchResult (@0x140bbb5c0): a text search titles the sort list $s_meratmarket_search_category, and its first page
    /// at FUN_1406a3ea0's limit (the group of fifteen pages of eight rows: 120) asks to narrow the search.</summary>
    [Test, GameData]
    public void ATextSearchAtTheLimitAsksToNarrowIt()
    {
        var (_, model) = Tables();
        var boxes = new List<MessageBoxData>();
        var c = new BlueprintMarketDialogController { ShowData = boxes.Add };
        var (host, _, _) = Load(c, model);
        c.Tick();
        Assert.That(c.SearchLimit, Is.EqualTo(120));
        c.SearchText("chair");
        c.Tick();
        var answer = new MeretMarketBrowse { Mode = 0x1c, Page = 1, Total = 119, Count = 1, PerPage = 8 };
        answer.Products.Add(Blueprint(1));
        c.OnBrowse(answer);
        Assert.That(boxes, Is.Empty);
        Assert.That(Rt.ToString(host.Get(host.Child("m_sort"), "title")), Is.EqualTo("$s_meratmarket_search_category"));
        answer.Total = 120;
        c.OnBrowse(answer);
        Assert.That(boxes, Has.Count.EqualTo(1));
        Assert.That(boxes[0].HasCallback, Is.True);
    }

    /// <summary>vfunc_13 (@0x140bbad70): Enter searches only while the search input has the focus.</summary>
    [Test, GameData]
    public void EnterSearchesOnlyFromTheFocusedInput()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var c = new BlueprintMarketDialogController { Send = sent.Add };
        var (host, _, _) = Load(c, model);
        c.Tick();
        sent.Clear();
        var input = host.Child("m_inputSearch");
        host.Set(input, "focused", 0);
        Assert.That(c.EnterKey(), Is.False);
        host.Set(input, "focused", 1);
        Assert.That(c.EnterKey(), Is.True);
        c.Tick();
        Assert.That(sent.OfType<MeretMarketSearchRequest>().Count(), Is.EqualTo(1));
    }

    /// <summary>Preview (@0x140bbc870): the cool-down is the server's (OnGvg kind 34, seconds x 1000), and an open home info dialog
    /// takes the product's name and seller before the blueprint is asked.</summary>
    [Test, GameData]
    public void ThePreviewTellsTheHomeInfoTheNameAndSeller()
    {
        var (_, model) = Tables();
        var sent = new List<IOutPacket>();
        var info = new List<(string, string)>();
        long now = 1000, cooldown = 0;
        var c = new BlueprintMarketDialogController { Send = sent.Add, Clock = () => now, PreviewCooldownMs = () => cooldown, HomeItemInfo = (n, s) => info.Add((n, s)) };
        Load(c, model);
        c.Preview(Blueprint(1));
        Assert.That(info.Single().Item2, Is.EqualTo("maker"));
        cooldown = 30_000;
        c.Preview(Blueprint(2));
        Assert.That(sent.OfType<BlueprintPreviewRequest>().Count(), Is.EqualTo(1), "inside the server's cool-down");
        now += 30_001;
        c.Preview(Blueprint(2));
        Assert.That(sent.OfType<BlueprintPreviewRequest>().Count(), Is.EqualTo(2));
    }

    /// <summary>FUN_14193b630 (uigamemenudialog.cpp:1812): the ugcshop entry opens the market only when CanStartTrade holds.</summary>
    [Test]
    public void TheUgcShopEntryAsksTheTradeFirst()
    {
        Assert.That(GameMenuBindings.UgcShopMayOpen(null), Is.True);
        var book = new TradeBook();
        Assert.That(GameMenuBindings.UgcShopMayOpen(book), Is.True);
        book.Dialog = () => new FakeTradeDialog();
        var notices = new List<string>();
        book.Notice += (text, _, _) => notices.Add(text);
        Assert.That(GameMenuBindings.UgcShopMayOpen(book), Is.False);
        Assert.That(notices, Has.Count.EqualTo(1));
    }

    sealed class FakeTradeDialog : ITradeDialog
    {
        public string Partner => "";
        public void Close() { }
        public void SetTradeSlotItem(bool mine, int slot, Ms2.Ui.Items.Item item) { }
        public void ClearTradeSlot(bool mine, int slot) { }
        public void SetSideMeso(int side, long meso) { }
        public void SetLatch(bool mine, bool on) { }
        public void RequestFailed(int result) { }
    }
}
