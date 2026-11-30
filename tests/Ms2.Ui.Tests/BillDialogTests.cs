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

        public Rig(string checkText = "", bool sale = false, int feeType = 1, bool load = true)
        {
            if (packs == null)
            {
                var d = DataSets.Dir();
                packs = TestData.Packs(d);
                src = TestData.Movies(packs);
            }
            var model = new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true };
            Data = new BillData
            {
                Answer = (r, c) => Answers.Add((r, c)), Category = "cat", Rows = new() { ("a", "1"), ("b", "2") },
                ShopKind = 1, FeeType = feeType, Price = 1000, CheckText = checkText, Warning = "warn", Checked = true,
            };
            C.Data = Data;
            C.HasPlayer = () => true;
            C.PriceText = (t, i, a, tag) => { Texts.Add((t, i, a, tag)); return "p" + a; };
            C.ShopSale = (k, price, lv) => { Sales.Add((k, price)); return sale ? (price / 2, 3) : null; };
            C.Wallet = () => new long[] { 100, 100, 100, 100 };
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
}
