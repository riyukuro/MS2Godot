using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UIBillDialog (uibeautyshopdialog.cpp:2282, OnLoadComplete @0x1418cd2a0, vfunc_28 @0x1418cd7a0, FUN_1418cda70; needs
/// MS2_DATA): the load modes, the answer of the movie and the total. Texts are not compared.</summary>
[DataFixture]
public class BillDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    sealed class Rig
    {
        public BillDialogController C = new();
        public UiHost Host;
        public List<(int, bool)> Answers = new();
        public List<(int Kind, uint Price)> Sales = new();
        public BillData Data;
        public List<(string Sum, string Label, string Original, bool PcBangSale)> Sums = new();

        public Rig(string checkText = "", bool sale = false, int feeType = 1, bool load = true, int shopKind = 1,
            string warning = "warn", bool checkedState = true, int? saleIndex = null,
            List<(string Detail, string PriceText)> rows = null, string category = "cat")
        {
            if (packs == null)
            {
                var d = DataSets.Dir();
                packs = TestData.Packs(d);
                src = TestData.Movies(packs);
            }
            var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            Data = new BillData
            {
                Answer = (r, c) => Answers.Add((r, c)),
                Category = category,
                Rows = rows ?? new() { ("a", "1"), ("b", "2") },
                ShopKind = shopKind,
                FeeType = feeType,
                Price = 1000,
                CheckText = checkText,
                Warning = warning,
                Checked = checkedState,
            };
            C.Data = Data;
            C.HasPlayer = () => true;
            C.PriceText = (t, i, a, tag) => { Texts.Add((t, i, a, tag)); return "p" + a; };
            C.ShopSale = (k, price, lv) =>
            {
                Sales.Add((k, price));
                if (saleIndex.HasValue) return (price, saleIndex.Value);
                return sale ? (price / 2, 3) : null;
            };
            C.Wallet = () => new long[] { 100, 100, 100, 100 };
            C.SumShown = (a, b, c, d) => Sums.Add((a, b, c, d));
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, model);
            if (!load) return;
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            Errors = rt.Errors.ToList();
            for (int i = 0; i < 10; i++) p.Tick();
        }

        public List<(int, int, uint, string)> Texts = new();
        public List<string> Errors = new();
    }

    [GameData]
    [Test]
    public void LoadFillsTheListInTheNormalMode()
    {
        var r = new Rig();
        Assert.That(r.C.IsClosed, Is.False);
        Assert.That(r.Errors, Is.Empty, "the movie took initData and buildList");
    }

    [GameData]
    [Test]
    public void SubmitAnswersTheOwnerAndCloses()
    {
        var r = new Rig("coupon");
        Assert.That(r.C.OnCallback("OnSubmit", new object[] { 0.0, true }), Is.True);
        Assert.That(r.Answers, Is.EqualTo(new[] { (0, true) }));
        Assert.That(r.C.Data, Is.Null, "the bill is forgotten with the close");
        Assert.That(r.C.OnCallback("OnSubmit", new object[] { 1.0, false }), Is.False, "a second answer is not taken");
        Assert.That(r.Answers, Has.Count.EqualTo(1));
    }

    /// <summary>The client takes any argument count above 0, an absent check box is false (SetArgsIfAny, asdata.cpp:437).</summary>
    [GameData]
    [Test]
    public void SubmitWithOneArgumentAnswersWithAnUncheckedBox()
    {
        var r = new Rig();
        Assert.That(r.C.OnCallback("OnSubmit", new object[] { 0.0 }), Is.True);
        Assert.That(r.Answers, Is.EqualTo(new[] { (0, false) }));
        Assert.That(r.C.Data, Is.Null, "closed");
    }

    [GameData]
    [Test]
    public void SubmitWithNoArgumentAnswersNothing()
    {
        var r = new Rig();
        r.C.OnCallback("OnSubmit", System.Array.Empty<object>());
        Assert.That(r.Answers, Is.Empty);
        Assert.That(r.C.Data, Is.Not.Null, "not closed");
    }

    [GameData]
    [Test]
    public void TheCheckBoxModeOpensCheckedFromTheBill()
    {
        var r = new Rig("coupon");
        var check = r.Host.Child("m_checkbox");
        Assert.That(check, Is.Not.Null);
        Assert.That(Rt.ToBoolean(r.Host.Get(check, "selected")), Is.True, "Checked = true selects the box");
        Assert.That(Rt.ToBoolean(r.Host.Get(check, "enabled")), Is.True);
    }

    [GameData]
    [Test]
    public void ASaleShowsThePriceBeforeAndNoSaleShowsNone()
    {
        var r = new Rig(sale: true);
        var shown = new List<(string Sum, string Label, string Original, bool NoSale)>();
        r.C.SumShown = (a, b, c, d) => shown.Add((a, b, c, d));
        r.C.UpdatePrice(1000);
        Assert.That(shown.Single().Original, Is.Not.Empty, "the price before the sale");
        Assert.That(shown.Single().NoSale, Is.False);
        var n = new Rig();
        var none = new List<(string, string, string, bool)>();
        n.C.SumShown = (a, b, c, d) => none.Add((a, b, c, d));
        n.C.UpdatePrice(1000);
        Assert.That(none.Single().Item3, Is.Empty);
        Assert.That(none.Single().Item4, Is.True);
    }

    [GameData]
    [Test]
    public void AClosedDialogIgnoresTheCallbacks()
    {
        var r = new Rig();
        r.C.Close();
        Assert.That(r.C.OnCallback("OnSubmit", new object[] { 0.0, false }), Is.False);
        Assert.That(r.C.OnCallback("OnSetSumPrice", System.Array.Empty<object>()), Is.False);
        Assert.That(r.Answers, Is.Empty);
    }

    [GameData]
    [Test]
    public void TheTotalAsksTheSaleOfTheShopKind()
    {
        var r = new Rig(sale: true);
        r.Sales.Clear(); r.Texts.Clear();
        r.C.OnCallback("OnSetSumPrice", System.Array.Empty<object>());
        Assert.That(r.Sales, Is.EqualTo(new[] { (1, 1000u) }));
        Assert.That(r.Texts.Single().Item3, Is.EqualTo(500u), "the price after the sale is shown");
    }

    [GameData]
    [Test]
    public void WithoutAPriceTextNothingIsGuessed()
    {
        var r = new Rig();
        r.C.PriceText = null;
        r.Texts.Clear();
        Assert.DoesNotThrow(() => r.C.UpdatePrice(500));
        Assert.That(r.Texts, Is.Empty);
    }

    [GameData]
    [Test]
    public void ThePoolFeeBuildsItsTextFromTheWallet()
    {
        var r = new Rig(feeType: 4);
        r.Texts.Clear();
        r.C.UpdatePrice(500);
        var shown = new List<(string Sum, string Label)>();
        r.C.SumShown = (a, b, c, d) => shown.Add((a, b));
        r.C.UpdatePrice(500);
        Assert.That(r.Texts, Is.Empty, "fee type 4 does not use the price text");
        Assert.That(shown.Single().Sum, Is.Not.Empty, "the pool text is built from the wallet");
        Assert.That(shown.Single().Label, Is.Not.Empty);
        Assert.That(r.Errors, Is.Empty);
    }

    /// <summary>
    /// UIItemColoringDialog::BuildBillRows (@0x1419b0b10, uiitemcoloringdialog.cpp:1050-1081) + OpenBill (@0x1419b0ef0):
    /// ShopKind 0 hands BillDialog.buildList an ASArray of { category, detail, strPrice } rows in checkbox mode,
    /// populates m_list (category, detail, price) without AS3 errors, and triggers OnSetSumPrice.
    /// </summary>
    [GameData]
    [Test]
    public void ItemColoringShopKindZeroFillsArrayPayloadInCheckboxModeAndFiresOnSetSumPrice()
    {
        var r = new Rig(checkText: "voucher", feeType: 4, shopKind: 0, warning: "warn-text", checkedState: false,
            saleIndex: BeautyShopSales.NoSale, rows: new() { ("- Blade", "150") }, category: "dye-cat");
        Assert.That(r.Errors, Is.Empty, "ShopKind 0 buildList must accept an ASArray without TypeError");
        Assert.That(r.Sums, Has.Count.EqualTo(1), "buildList must fire OnSetSumPrice");
        Assert.That(r.Sums[0].PcBangSale, Is.False, "NoSale (2) must not mark the total as PC-bang");
        Assert.That(r.Sales, Is.EqualTo(new[] { (0, 1000u) }));
        var list = r.Host.Child("m_list");
        Assert.That(list, Is.Not.Null);
        Assert.That(Rt.ToString(r.Host.Get(r.Host.Get(list, "category"), "text")), Is.EqualTo("dye-cat"));
        Assert.That(Rt.ToString(r.Host.Get(r.Host.Get(list, "detail"), "text")), Is.EqualTo("- Blade"));
        Assert.That(Rt.ToString(r.Host.Get(r.Host.Get(list, "price"), "text")), Is.EqualTo("150"));
        var check = r.Host.Child("m_checkbox");
        Assert.That(check, Is.Not.Null);
        Assert.That(Rt.ToBoolean(r.Host.Get(check, "enabled")), Is.False);
        Assert.That(Rt.ToBoolean(r.Host.Get(check, "selected")), Is.False);
        var warning = r.Host.Child("m_warning");
        Assert.That(warning, Is.Not.Null);
        Assert.That(Rt.ToString(r.Host.Get(warning, "text")), Is.EqualTo("warn-text"));
    }

    /// <summary>ShopKind 0 also fills cleanly in normal mode and with multiple rows (CommonShop.buildBillItemListText).</summary>
    [GameData]
    [Test]
    public void ItemColoringShopKindZeroFillsMultiRowArrayInNormalMode()
    {
        var r = new Rig(checkText: "", feeType: 1, shopKind: 0, saleIndex: BeautyShopSales.NoSale,
            rows: new() { ("- RowA", "100"), ("- RowB", "200") }, category: "dye-cat");
        Assert.That(r.Errors, Is.Empty);
        Assert.That(r.Sums, Has.Count.EqualTo(1), "buildList must fire OnSetSumPrice");
        var list = r.Host.Child("m_list");
        Assert.That(Rt.ToString(r.Host.Get(r.Host.Get(list, "category"), "text")), Is.EqualTo("dye-cat"));
        Assert.That(Rt.ToString(r.Host.Get(r.Host.Get(list, "detail"), "text")), Is.EqualTo("- RowA"));
        Assert.That(Rt.ToString(r.Host.Get(r.Host.Get(list, "price"), "text")), Is.EqualTo("100"));
        var container = r.Host.Get(r.Host.Entity, "m_listContainer");
        Assert.That(container, Is.Not.Null);
        Assert.That((int)Rt.ToNumber(r.Host.Get(container, "numChildren")), Is.EqualTo(1), "second row added to m_listContainer");
    }

    /// <summary>
    /// Whole-list sweep of every UIBillDialog (0x4e7b) opener and mode:
    /// ShopKind 0 (UIItemColoringDialog, uiitemcoloringdialog.cpp:1050), ShopKind 1 (UIBeautyShopDialog, uibeautyshopdialog.cpp:775),
    /// ShopKind 2 (UIBeautyShopStyleDialog, uibeautyshopstyledialog.cpp:935), ShopKind 3 (UIWeddingHallReservationDialog,
    /// uiweddinghallreservationdialog.cpp:345) across normal and checkbox modes.
    /// </summary>
    [GameData]
    [Test]
    public void EveryShopKindAndModeFillsWithoutErrorsAndFiresOnSetSumPrice()
    {
        var cases = new (int Kind, string Check, string Warn, bool Checked, int Fee)[]
        {
            (0, "", "", false, 4),
            (0, "dye-coupon", "dye-warn", true, 4),
            (1, "", "", false, 1),
            (1, "beauty-coupon", "", true, 4),
            (1, "special-coupon", "special-warn", false, 4),
            (2, "", "", false, 1),
            (3, "", "", false, 4),
            (3, "wedding-coupon", "wedding-warn", true, 4),
        };
        foreach (var (kind, check, warn, isChecked, fee) in cases)
        {
            var r = new Rig(checkText: check, feeType: fee, shopKind: kind, warning: warn, checkedState: isChecked,
                saleIndex: BeautyShopSales.NoSale, rows: new() { ("- Detail", "500") }, category: "bill-cat");
            Assert.That(r.Errors, Is.Empty, $"ShopKind {kind} mode '{(check.Length > 0 ? "checkbox" : "normal")}'");
            Assert.That(r.Sums, Has.Count.EqualTo(1), $"ShopKind {kind} must fire OnSetSumPrice");
            Assert.That(r.Sales, Is.EqualTo(new[] { (kind, 1000u) }), $"ShopKind {kind} queries its own sale");
            var list = r.Host.Child("m_list");
            Assert.That(Rt.ToString(r.Host.Get(r.Host.Get(list, "category"), "text")), Is.EqualTo("bill-cat"),
                $"ShopKind {kind} populates m_list.category");
        }
    }

    /// <summary>
    /// UIBillDialog::FUN_1418cda70 (@0x1418cda70, uibeautyshopdialog.cpp:2463-2470): for ShopKind 3
    /// (UIWeddingHallReservationDialog, 0x4f8d), the bill reads GetHallPrice (@0x140fdcb30, uiweddinghallreservationdialog.cpp:431)
    /// and sets nSale = 2 (NoSale) so setSumPrice receives false and renders $s_bill_total instead of $s_bill_pcbang_total.
    /// </summary>
    [GameData]
    [Test]
    public void WeddingHallShopKindThreeResolvesHallPriceAndNoSaleInsteadOfPcBangTotal()
    {
        var halls = WeddingHallTable.Of((1, 2, new WeddingHallTable.Hall(2000001, 2000001, 750) { Grade = 1 }));
        var wedding = new WeddingHallReservationDialogController { Halls = halls, Package = 1 };
        wedding.SelectHall(2);

        var r = new Rig(checkText: "", feeType: 4, shopKind: 3, load: false, rows: new() { ("Hall", "750") }, category: "Grade 1");
        r.Data.Price = 100; // stale value; client replaces with GetHallPrice() = 750
        r.C.ShopSale = (k, price, lv) => BillDialogController.ResolveShopSale(k, price, lv, wedding: wedding);
        Assert.That(r.Host.Load(), Is.True);
        for (int i = 0; i < 10; i++) r.Host.Player.Tick();

        Assert.That(r.Sums, Has.Count.EqualTo(1));
        Assert.That(r.Sums[0].PcBangSale, Is.False, "ShopKind 3 sets nSale = 2 so m_sumText is $s_bill_total, not $s_bill_pcbang_total");
        Assert.That(r.Sums[0].Sum, Does.Contain("750"), "ShopKind 3 uses GetHallPrice() = 750");
        Assert.That(r.Sums[0].Original, Is.Not.Empty, "nPrice (750) != nOriginal (100) shows original price");
        var sumText = r.Host.Child("m_sumText");
        Assert.That(Rt.ToString(r.Host.Get(sumText, "text")), Is.EqualTo("s_bill_total"));
    }
}
