using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The enchant glow rows of table/itemdata.xml and the effect a worn weapon's enchant and limit break levels pick
/// (CItemDataTable::GetEnchantNif, itemdatatable.cpp:528-567; LoadEnchant / LoadUnlimitedEnchant, :1073-1104) and which items
/// carry the glow (CItemData::FUN_14053d2f0, itemdata.cpp:853-921).
/// </summary>
[DataFixture]
public class EnchantEffectTableTests
{
    const string Table = """
        <ms2>
          <enchant weapon="30"><effect level="0" name="Effect/Enchant/LongSword_Level0.xml"/><effect level="1" name="Effect/Enchant/LongSword_Level1.xml"/>
            <effect level="2" name="Effect/Enchant/LongSword_Level2.xml"/><effect level="3" name=""/></enchant>
          <unlimitedenchant weapon="30" name="Effect/Enchant/LongSword_Unlimited.xml"/>
        </ms2>
        """;

    [Test] public void GradesFollowTheEnchantRanges() {
        Assert.That(new[] { 0, 4, 5, 9, 10, 12, 13, 14, 15, 16 }.Select(EnchantEffectTable.Grade),
            Is.EqualTo(new[] { -1, -1, 0, 0, 1, 1, 2, 2, 3, -1 }));
    }

    [Test] public void TheNameTakesTheShapeAndALimitBreakTakesTheUnlimitedRow() {
        var t = new EnchantEffectTable(XElement.Parse(Table));
        Assert.That((t.EnchantRows, t.UnlimitedRows), Is.EqualTo((3, 1)), "the empty name is skipped");
        Assert.That(t.Nif(30, 13, 0, 1), Is.EqualTo("Effect/Enchant/LongSword_Level2_Type1.xml"));
        Assert.That(t.Nif(30, 7, 0, 102), Is.EqualTo("Effect/Enchant/LongSword_Level0_Type102.xml"), "a skin's shape");
        Assert.That(t.Nif(30, 3, 2, 1), Is.EqualTo("Effect/Enchant/LongSword_Unlimited_Type1.xml"), "limit break wins over the grade");
        Assert.That(t.Nif(30, 3, 0, 1), Is.Empty, "below 5: no glow");
        Assert.That(t.Nif(30, 15, 0, 1), Is.Empty, "an empty row name: no glow");
        Assert.That(t.Nif(31, 13, 0, 1), Is.Empty, "a kind without rows");
    }

    [Test] public void OnlyWeaponsShieldsAndModelGroupedItemsGlow() {
        Assert.That(EnchantEffectTable.CanGlow(1, 30), Is.True);
        Assert.That(EnchantEffectTable.CanGlow(1, 0x53), Is.True);
        Assert.That(EnchantEffectTable.CanGlow(1, 0x23), Is.False);
        Assert.That(EnchantEffectTable.CanGlow(1, 0x10), Is.False, "armour");
        Assert.That(EnchantEffectTable.CanGlow(8, 0), Is.True);
        Assert.That(EnchantEffectTable.CanGlow(0x17, 0), Is.False);
        Assert.That(EnchantEffectTable.CanGlow(0x17, 0, modelGroup5: true), Is.True);
    }

    [Test, GameData]
    public void TheDataRowsNameEffectsThatExist() {
        using var packs = new PackSet(DataSets.Dir());
        var t = new EnchantEffectTable(packs);
        Assert.That(t.EnchantRows, Is.GreaterThan(0));
        var fx = new EffectTable(packs);
        int found = 0, missing = 0;
        var miss = new List<string>();
        foreach (int weapon in Enumerable.Range(0x1e, 0x54 - 0x1e).Where(s => EnchantEffectTable.CanGlow(1, s)))
            foreach (int level in new[] { 5, 10, 13, 15 })
            {
                string nif = t.Nif(weapon, level, 0, 1);
                if (nif.Length == 0) continue;
                if (fx.Get(nif) is { Count: > 0 }) found++; else { missing++; miss.Add(nif); }
            }
        TestContext.Out.WriteLine($"enchant glows: {t.EnchantRows} rows, {t.UnlimitedRows} limit break rows; type 1 files found {found}, missing {missing}: {string.Join(" ", miss.Take(8))}");
        Assert.That(found, Is.GreaterThan(0));
        Assert.That(missing, Is.Zero);
    }
}
