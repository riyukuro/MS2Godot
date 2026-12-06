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
public class MeratMarketDialogTests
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
        var c = new BlueprintMarketDialogController { Send = sent.Add, Notice = notices.Add, Clock = () => now, PreviewCooldownMs = 5000 };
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
        var c = new MeratMarketDialogController { Send = sent.Add, EventTab = true };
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
        Assert.That(MeratMarketDialogController.IsShopCategory(9), Is.False);
    }
}
