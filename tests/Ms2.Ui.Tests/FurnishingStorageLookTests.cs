using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CUgcManager::OnItemLookChanged mode 0xe (ugcmanager_4.cpp:3655-3662): the furnishing storage item takes the look.</summary>
public class FurnishingStorageLookTests
{
    static FurnishingStock StockWith(long uid, bool hasUgc)
    {
        var s = new FurnishingStock();
        var item = new EquipItem { Id = 50100001, Uid = uid, Rarity = 1, Amount = 1, HasUgc = hasUgc, Ugc = hasUgc ? new UgcLook { Uid = 7 } : null };
        s.Apply(new FurnishingStorage(3, 1, item.Id, uid, 1, 0, item, 0));
        return s;
    }

    [Test]
    public void TheStoredItemOfTheUidTakesTheLook()
    {
        var s = StockWith(0x55, true);
        var look = new UgcLook { Uid = 9, FileName = "a" };
        var item = s.SetUgcLook(0x55, look);
        Assert.That(item, Is.SameAs(s.FindStored(0x55).Item));
        Assert.That(s.FindStored(0x55).Look, Is.SameAs(look));
    }

    [Test]
    public void AnUnknownUidFindsNothingAndAnItemWithoutItsUgcPartKeepsNoLook()
    {
        var s = StockWith(0x55, false);
        Assert.That(s.SetUgcLook(0x56, new UgcLook { Uid = 9 }), Is.Null);
        // SetUgcLook writes only through m_spUgc (item.cpp:1996): the item is still found for the rename box
        Assert.That(s.SetUgcLook(0x55, new UgcLook { Uid = 9 }), Is.Not.Null);
        Assert.That(s.FindStored(0x55).Look, Is.Null);
    }
}
