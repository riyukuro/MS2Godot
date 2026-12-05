using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The socket scroll row (CItemSocketScrollTable::Load, itemsocketscrolldata.cpp:136) and its item check FUN_140627450
/// (itemsocketsystemutil.cpp:295), one case per code in the client's order, with CItem::FUN_140529560 (item.cpp:2085), the open
/// slot count (itemsocket.cpp:370) and CanExpandSlotsTo (itemsocket.cpp:641).</summary>
[DataFixture]
public class ItemSocketScrollCheckTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables()
    {
        if (tables != null) return tables;
        packs = TestData.Packs(DataSets.Dir());
        return tables = new GameTables(packs, "en");
    }

    static readonly Func<int, bool> On = id => id == Feature.ItemSocketSystem, Off = _ => false;

    /// <summary>A level 50 earring (equip subtype 0xc, a socket kind) of rarity 4 with a socket of <paramref name="max"/> slots,
    /// <paramref name="open"/> of them open.</summary>
    static Item Earring(int max = 3, int open = 1, int level = 50, int rarity = 4, int subtype = 0xc, int skin = 0, bool socket = true)
    {
        var d = new ItemData { Id = 11200001, Type = 1, Subtype = subtype, LevelLimit = level, SkinType = skin };
        var it = Item.Create(d, rarity);
        it.Rarity = rarity;
        var e = new EquipItem { Id = d.Id };
        if (socket)
        {
            e.Socket = new ItemSocket { MaxSlot = max };
            for (int i = 0; i < open; i++) e.Socket.Gems.Add(null);
        }
        it.Record = e;
        return it;
    }

    static ItemSocketScrollData Row(uint[] slots = null, uint[] ranks = null, int min = 50, int max = 50) =>
        new(ItemSocketScroll.TypeUnlock, min, max, slots ?? new uint[] { 0xc }, ranks ?? new uint[] { 4 }, false);

    [Test]
    public void EveryCodeInTheClientsOrder()
    {
        Assert.That(ItemSocketScroll.Check(null, Row(), On), Is.EqualTo(ItemSocketScroll.InvalidTarget));
        Assert.That(ItemSocketScroll.Check(Earring(), null, On), Is.EqualTo(ItemSocketScroll.InvalidScroll));
        // usePart 1: a skin item fails first, before its slot (0x13 is not in the row) and rank
        Assert.That(ItemSocketScroll.Check(Earring(skin: 1, subtype: 0x13, rarity: 1), Row(), On), Is.EqualTo(ItemSocketScroll.WrongPart));
        Assert.That(ItemSocketScroll.Check(Earring(subtype: 0x13, rarity: 1, level: 1), Row(), On), Is.EqualTo(ItemSocketScroll.WrongSlot));
        Assert.That(ItemSocketScroll.Check(Earring(rarity: 5, level: 1), Row(), On), Is.EqualTo(ItemSocketScroll.WrongRank));
        Assert.That(ItemSocketScroll.Check(Earring(level: 49, socket: false), Row(), On), Is.EqualTo(ItemSocketScroll.WrongLevel));
        Assert.That(ItemSocketScroll.Check(Earring(level: 51), Row(), On), Is.EqualTo(ItemSocketScroll.WrongLevel));
        Assert.That(ItemSocketScroll.Check(Earring(level: 90), Row(min: 50, max: 0), On), Is.EqualTo(ItemSocketScroll.Ok), "max 0: no upper bound");
        Assert.That(ItemSocketScroll.Check(Earring(socket: false), Row(), On), Is.EqualTo(ItemSocketScroll.Disabled));
        Assert.That(ItemSocketScroll.Check(Earring(), Row(), Off), Is.EqualTo(ItemSocketScroll.Disabled), "feature off");
        Assert.That(ItemSocketScroll.Check(Earring(max: 0, open: 0), Row(), On), Is.EqualTo(ItemSocketScroll.Disabled));
        Assert.That(ItemSocketScroll.Check(Earring(max: 2, open: 2), Row(), On), Is.EqualTo(ItemSocketScroll.AllOpen));
        Assert.That(ItemSocketScroll.Check(Earring(), Row(), On), Is.EqualTo(ItemSocketScroll.Ok));
    }

    [Test]
    public void CanUseSocketKinds()
    {
        // FUN_140529560: plain {0xc, 0x13, 0x14}; skin {0xc..0x12, 0x14, 0x16}; a timed item needs a socket data id
        foreach (int s in new[] { 0xc, 0x13, 0x14 })
            Assert.That(ItemSocketScroll.CanUseSocket(Earring(subtype: s), On), Is.True, "plain " + s);
        foreach (int s in new[] { 0xd, 0x12, 0x15, 0x16 })
            Assert.That(ItemSocketScroll.CanUseSocket(Earring(subtype: s), On), Is.False, "plain " + s);
        foreach (int s in new[] { 0xc, 0xf, 0x12, 0x14, 0x16 })
            Assert.That(ItemSocketScroll.CanUseSocket(Earring(subtype: s, skin: 1), On), Is.True, "skin " + s);
        foreach (int s in new[] { 0x13, 0x15 })
            Assert.That(ItemSocketScroll.CanUseSocket(Earring(subtype: s, skin: 1), On), Is.False, "skin " + s);
        var timed = Earring();
        timed.ExpiryTime = 100;
        Assert.That(ItemSocketScroll.CanUseSocket(timed, On), Is.False);
        timed.Data.SocketDataId = 7;
        Assert.That(ItemSocketScroll.CanUseSocket(timed, On), Is.True);
        var notEquip = Earring();
        notEquip.Data.Type = 2;
        Assert.That(ItemSocketScroll.CanUseSocket(notEquip, On), Is.False);
    }

    [Test]
    public void OpenSlotsAndExpansion()
    {
        var so = new ItemSocket { MaxSlot = 3 };
        so.Gems.Add(null);
        Assert.That(ItemSocketScroll.LockedSlotCount(so), Is.EqualTo(2));
        Assert.That((ItemSocketScroll.CanExpandSlotsTo(so, 1), ItemSocketScroll.CanExpandSlotsTo(so, 2), ItemSocketScroll.CanExpandSlotsTo(so, 9)),
            Is.EqualTo((false, true, true)));
        so.Gems.Add(null); so.Gems.Add(null); so.Gems.Add(null);
        Assert.That(ItemSocketScroll.LockedSlotCount(so), Is.EqualTo(0), "more open than the most: none locked");
        Assert.That(ItemSocketScroll.CanExpandSlotsTo(new ItemSocket(), 3), Is.False, "no slots at all");
    }

    [Test]
    [GameData]
    public void TheTableReadsEveryRow()
    {
        var t = Tables();
        var path = TablePath.Resolve(packs, "itemsocketscroll.xml");
        Assert.That(path, Is.Not.Null, "itemsocketscroll.xml");
        var root = GameStrings.Parse(packs.Read("Xml", path)).Root!;
        var kept = root.Elements("scroll").Where(e => FeatureElements.IsAvailable(packs, e)
            && ItemData.Atoi((string)e.Attribute("id") ?? "") != 0).ToList();
        Assert.That(kept, Is.Not.Empty);
        int deduction = 0;
        foreach (var e in kept)
        {
            int id = ItemData.Atoi((string)e.Attribute("id"));
            var last = kept.Last(x => ItemData.Atoi((string)x.Attribute("id")) == id);
            var r = t.SocketScroll(id);
            Assert.That(r, Is.Not.Null, "row " + id);
            Assert.That((r.Type, r.LevelMin, r.LevelMax), Is.EqualTo((ItemData.Atoi((string)last.Attribute("type") ?? ""),
                ItemData.Atoi((string)last.Attribute("minLv") ?? ""), ItemData.Atoi((string)last.Attribute("maxLv") ?? ""))), "row " + id);
            Assert.That(string.Join(",", r.Slots), Is.EqualTo(((string)last.Attribute("slot") ?? "").Replace(" ", "")), "slots " + id);
            Assert.That(string.Join(",", r.Ranks), Is.EqualTo(((string)last.Attribute("rank") ?? "").Replace(" ", "")), "ranks " + id);
            if (r.TradableCountDeduction) deduction++;
        }
        Assert.That(deduction, Is.EqualTo(kept.Select(e => (string)e.Attribute("id")).Distinct().Count(id =>
            ((string)kept.Last(x => (string)x.Attribute("id") == id).Attribute("tradableCountDeduction"))?.ToLowerInvariant() is "true" or "yes" or "1")));
        Assert.That(t.SocketScroll(0), Is.Null);
        Assert.That(t.SocketScroll(-5), Is.Null);
    }
}
