using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// GMS2 wire item tag normalization (GMS2_64 @0x14035a260, +4 shift for tags 14..218) across every remaining dialog
/// that reads an item tag from a wire packet: ShopController (CurrencyItemTag), BeautyShopDialogController
/// (SaleCouponTag), ItemColoringDialogController (SaleCouponTag), and ItemExchangeScrollDialogController
/// (ItemExchangePacket.Ingredients[].Tag).
/// Companion KMS tests: ShopTests, BeautyShopDialogTests, ItemColoringDialogTests, ItemExchangeScrollCheckTests.
/// </summary>
[DataFixture]
public sealed class Gms2WireItemTagsTests
{
    static readonly PerDataSet<PackSet> packsBySet = new();
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables()
    {
        if (tablesBySet.Value != null) return tablesBySet.Value;
        packsBySet.Value ??= TestData.Packs(DataSets.Dir());
        return tablesBySet.Value = GameTables.Shared(packsBySet.Value, "en");
    }

    [Test]
    [GameData("gms2")]
    public void ShopControllerMaxAffordableCountNormalizesGms2CurrencyItemTag()
    {
        var tables = Tables();
        int canonOnix = ItemTags.ByName("Onix");
        int wireOnix = 101;
        Assert.That(ItemTags.NameOf(wireOnix, isGms2: true), Is.EqualTo("Onix"));
        var bag = new[] { new EquipItem { Id = 40100023, Uid = 1, Rarity = 1, Amount = 50 } };
        var asked = new List<int>();
        var shop = new ShopController
        {
            IsGms2 = true,
            ItemTagCount = t =>
            {
                asked.Add(t);
                return ShopController.CountItemsByTag(bag, tables.Items, t);
            },
        };
        var item = Item.Create(tables.Items, 40100023, 1);
        Assert.That(item, Is.Not.Null);
        var prod = new ShopController.Product
        {
            Record = new ShopProduct { Currency = 1, CurrencyItemTag = wireOnix, Price = 10 },
            Item = item,
        };

        int canBuy = shop.MaxAffordableCount(prod);
        Assert.That(asked, Is.EqualTo(new[] { canonOnix }));
        Assert.That(canBuy, Is.EqualTo(5));
    }

    [Test]
    [GameData("gms2")]
    public void BeautyShopCouponSaleNormalizesGms2SaleCouponTag()
    {
        var tables = Tables();
        int canonOnix = ItemTags.ByName("Onix");
        int wireOnix = 101;
        var bag = new[] { new EquipItem { Id = 40100023, Uid = 1, Rarity = 1, Amount = 2 } };
        var asked = new List<int>();
        var beauty = new BeautyShopDialogController
        {
            IsGms2 = true,
            Shop = new BeautyShopData(1, 1, 0, false, 0, wireOnix, false, null, null),
            HasItemWithTag = t =>
            {
                asked.Add(t);
                return ShopController.CountItemsByTag(bag, tables.Items, t) > 0;
            },
        };

        bool active = beauty.IsCouponSaleActive(true);
        Assert.That(asked, Is.EqualTo(new[] { canonOnix }));
        Assert.That(active, Is.True);
    }

    [Test]
    [GameData("gms2")]
    public void ItemColoringCouponCountNormalizesGms2SaleCouponTag()
    {
        var tables = Tables();
        int canonOnix = ItemTags.ByName("Onix");
        int wireOnix = 101;
        var bag = new[] { new EquipItem { Id = 40100023, Uid = 1, Rarity = 1, Amount = 3 } };
        var asked = new List<int>();
        var coloring = new ItemColoringDialogController
        {
            IsGms2 = true,
            Shop = new BeautyShopData(1, 5, 0, false, 0, wireOnix, false, null, null),
            CouponCountOfTag = t =>
            {
                asked.Add(t);
                return (int)ShopController.CountItemsByTag(bag, tables.Items, t);
            },
        };

        int count = coloring.GetCouponCount(true);
        Assert.That(asked, Is.EqualTo(new[] { canonOnix }));
        Assert.That(count, Is.EqualTo(3));
    }

    [Test]
    [GameData("gms2")]
    public void ItemExchangeScrollTargetNormalizesGms2WireIngredientTags()
    {
        var tables = Tables();
        int canonOnix = ItemTags.ByName("Onix");
        int canonChaos = ItemTags.ByName("ChaosOnix");
        var ctrl = new ItemExchangeScrollDialogController { IsGms2 = true };
        var pkt = new ItemExchangePacket(0)
        {
            ScrollUid = 1,
            TargetUid = 2,
            Ingredients = new[]
            {
                new ExchangeIngredient(0, 101, 50),
                new ExchangeIngredient(0, 102, 4),
            },
        };

        ctrl.OnPacket(pkt);

        Assert.That(ctrl.Ingredients, Is.Not.Null.And.Count.EqualTo(2));
        Assert.That(ctrl.Ingredients[0].Tag, Is.EqualTo(canonOnix));
        Assert.That(ctrl.Ingredients[1].Tag, Is.EqualTo(canonChaos));
        Assert.That(tables.Items.TagItemId(ctrl.Ingredients[0].Tag), Is.EqualTo(40100023));
        Assert.That(tables.Items.TagItemId(ctrl.Ingredients[1].Tag), Is.EqualTo(40100024));
    }
}
