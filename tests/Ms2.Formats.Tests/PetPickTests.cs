using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The summoned pet's item pick: the loot flag filter FUN_14072fa70 and the nearest-drop choice WorldService::FUN_141bd1a50.</summary>
public class PetPickTests {
    const int Meso = 0x55d4a81, Merat = 0x55d4a84, Token = 90000006, Special = 0x55d4a89;   // 90000001-90000004 are the meso and merat ids
    static readonly PetLoot None = default;

    [Test] public void EachItemKindReadsItsOwnFlag() {
        // every branch of FUN_14072fa70: the kind is taken by its flag alone
        (PetLoot On, int Item, int Type, string Why)[] rows = {
            (None with { Meso = true }, Meso, 4, "a meso (type 4) reads m_0"),
            (None with { Merat = true }, Merat, 4, "a merat (type 4) reads m_4"),
            (None with { Token = true }, Token, 4, "a token (type 4) reads m_c"),
            (None with { Etc = true }, 30000001, 4, "another type 4 item reads m_8"),
            (None with { PetItem = true }, 50000001, 0xb, "a pet item reads m_1c"),
            (None with { GemStone = true }, 40000001, 0xd, "a gemstone (type 0xd) reads m_18"),
            (None with { GemStone = true }, 40000002, 0xe, "a gemstone (type 0xe) reads m_18"),
            (None with { Equip = true }, 11000001, 1, "an equip reads m_10"),
            (None with { Consume = true }, 20000001, 2, "a consumable reads m_14"),
            (None with { Etc = true }, 30000002, 9, "any other type reads m_8"),
        };
        foreach (var r in rows) {
            Assert.That(r.On.Takes(r.Item, r.Type, 3), Is.True, r.Why);
            Assert.That(None.Takes(r.Item, r.Type, 3), Is.False, r.Why + ", flag off");
        }
    }

    [Test] public void AMesoIdReadsTheMesoFlagOnlyByItsType4() {
        // FUN_14072fa70 reaches FUN_14053f8c0 (the meso id) only in case 4, so the drop must carry the meso item's real type
        var meso = None with { Meso = true };
        Assert.That(meso.Takes(Meso, 4, 0), Is.True, "type 4: m_0");
        Assert.That(meso.Takes(Meso, 0, 0), Is.False, "any other type falls to m_8");
        Assert.That((None with { Etc = true }).Takes(Meso, 4, 0), Is.False, "the etc flag does not take a meso");
    }

    [Test] public void AnEquipBelowTheRarityIsLeft() {
        var loot = None with { Equip = true, EquipRarity = 3 };
        Assert.That(loot.Takes(11000001, 1, 2), Is.False, "m_24 > rarity");
        Assert.That(loot.Takes(11000001, 1, 3), Is.True, "the rarity itself is taken");
    }

    [Test] public void ASpecialIdIsAlwaysTakenAndAnUnknownItemNever() {
        Assert.That(None.Takes(Special, 0, 0, known: false), Is.True, "FUN_14053f900 first");
        Assert.That((None with { Etc = true }).Takes(30000001, 4, 0, known: false), Is.False, "no item data");
    }

    [Test] public void ThePetPicksOnlyForTheLocalPlayerWithARowInBattle() {
        Assert.That(PetPick.Allowed(true, true, true), Is.True);
        Assert.That(PetPick.Allowed(false, true, true), Is.False, "another player's pet");
        Assert.That(PetPick.Allowed(true, false, true), Is.False, "no pet row");
        Assert.That(PetPick.Allowed(true, true, false), Is.False, "the pet is not in battle (vfunc_65)");
        Assert.That(PetPick.IntervalMs, Is.EqualTo(100u));
    }

    static PickupCandidate Drop(float dist, bool takes = true) => new() {
        State = DropMotion.Rest, Distance = dist, Owner = true, PetTakes = takes,
    };

    [Test] public void TheNearestTakenEligibleDropIsChosen() {
        var drops = new List<PickupCandidate> { Drop(80), Drop(40), Drop(20, takes: false), Drop(60) };
        Assert.That(PetPick.Nearest(drops, 5000, 0, 150, otherDrops: false), Is.EqualTo(1));
    }

    [Test] public void EachSkipHolds() {
        static int One(PickupCandidate c, bool otherDrops = false, uint global = 0) =>
            PetPick.Nearest(new List<PickupCandidate> { c }, 5000, global, 150, otherDrops);
        Assert.That(One(Drop(10)), Is.EqualTo(0));
        Assert.That(One(Drop(10) with { Requested = true }), Is.EqualTo(-1), "already requested (FUN_141533e40)");
        Assert.That(One(Drop(10) with { OtherDrop = true }), Is.EqualTo(-1), "a 0x3ed drop with the dropped flag off");
        Assert.That(One(Drop(10) with { OtherDrop = true }, otherDrops: true), Is.EqualTo(0), "a 0x3ed drop with the flag on");
        Assert.That(One(Drop(10) with { OtherDrop = true, FromSelf = true }, otherDrops: true), Is.EqualTo(-1), "a 0x3ed drop of the player");
        Assert.That(One(Drop(10) with { FromSelf = true }), Is.EqualTo(0), "the player's own non-0x3ed drop is not skipped");
        Assert.That(One(Drop(10) with { Owner = false }), Is.EqualTo(-1), "the owner rule (nB = 0)");
        Assert.That(One(Drop(10) with { State = DropMotion.FlyOut }), Is.EqualTo(-1), "not resting");
        Assert.That(One(Drop(10), global: 6000), Is.EqualTo(-1), "the shared pick timer");
        Assert.That(One(Drop(10) with { LastRequest = 4500 }), Is.EqualTo(-1), "asked less than 1000 ms ago");
        Assert.That(One(Drop(10) with { FadeUntil = 6000 }), Is.EqualTo(-1), "still fading");
    }

    [Test] public void TheRangeIsWidenedByTheDrift() {
        static int At(float dist, float drift, float own = 0) =>
            PetPick.Nearest(new List<PickupCandidate> { Drop(dist) with { Drift = drift, Range = own } }, 5000, 0, 150, false);
        Assert.That(At(150, 0), Is.EqualTo(0), "m_f21c");
        Assert.That(At(151, 0), Is.EqualTo(-1));
        Assert.That(At(210, 200), Is.EqualTo(0), "m_f27c = drift + 10 when larger");
        Assert.That(At(211, 200), Is.EqualTo(-1));
        Assert.That(At(300, 0, own: 300), Is.EqualTo(0), "the drop's own m_f21c (an orb)");
    }
}
