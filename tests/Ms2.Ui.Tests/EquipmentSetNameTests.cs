using System.Xml.Linq;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>EquipmentSetName (CEquipment::FUN_1411ec480, equipment.cpp:2681-2792) on made-up set rows: the animation prefix of
/// a complete set part per layer, the show-effect flag, the effect gate that keeps the old name, set id order and the marks.</summary>
public class EquipmentSetNameTests
{
    static SetItemTable Table(string sets) => new(XDocument.Parse(sets), (p, c, k) => p.Elements(c), _ => true, _ => "", _ => "", null);

    // set 1: items 10, 11; two pieces give the prefix A_ with an effect, shown. Set 2: item 20, 21; B_ with an effect, not
    // shown. Set 3: items 30, 31; C_ without an effect. Item 40 is in no set.
    static readonly SetItemTable Sets = Table("<ms2>"
        + "<set id=\"1\" itemIDs=\"10,11\" showEffectIfItsSetItemMotion=\"1\"><part count=\"1\" str=\"1\"/>"
        + "<part count=\"2\" animationPrefix=\"A_\" setEffect=\"Eff_A.xml\" groundAttribute=\"A\"/></set>"
        + "<set id=\"2\" itemIDs=\"20,21\"><part count=\"2\" animationPrefix=\"B_\" setEffect=\"Eff_B.xml\"/></set>"
        + "<set id=\"3\" itemIDs=\"30,31\"><part count=\"2\" animationPrefix=\"C_\"/></set>"
        + "</ms2>");

    static EquipmentSetName.Piece P(int id, long uid, int layer = 1, bool expired = false) => new(id, uid, layer, expired);

    static EquipmentSetName Worn(EquipmentSetName s, params EquipmentSetName.Piece[] worn)
    {
        foreach (var w in worn) s.ItemChanged(Sets, w.SetItemId, w.Layer);
        s.RefreshIfDirty(Sets, worn);
        return s;
    }

    [Test]
    public void TheReaderKeepsThePartsPrefixEffectAndGround()
    {
        var part = Sets.Get(1).Parts[2];
        Assert.That((part.AnimationPrefix, part.SetEffect, part.GroundAttribute), Is.EqualTo(("A_", "Eff_A.xml", "A")));
        Assert.That(Sets.Get(1).Parts[1].AnimationPrefix, Is.Empty);
        Assert.That(Sets.IsShowEffect(1), Is.True);
        Assert.That(Sets.IsShowEffect(2), Is.False);
        Assert.That(Sets.IsShowEffect(99), Is.False);
    }

    [Test]
    public void TheCompleteSetPartGivesThePrefixAndTheShowFlag()
    {
        var s = new EquipmentSetName();
        Worn(s, P(10, 1));
        Assert.That(s.Name, Is.Empty, "one piece of two");
        Worn(s, P(10, 1), P(11, 2));
        Assert.That((s.Name, s.HasName), Is.EqualTo(("A_", true)));
        Worn(s, P(10, 1));
        Assert.That((s.Name, s.HasName), Is.EqualTo(("", false)), "a piece taken off");
    }

    [Test]
    public void PiecesCountPerLayerAndExpiredOnesNot()
    {
        Assert.That(Worn(new EquipmentSetName(), P(10, 1, 0), P(11, 2, 1)).Name, Is.Empty, "two layers");
        Assert.That(Worn(new EquipmentSetName(), P(10, 1, 2), P(11, 2, 2)).Name, Is.EqualTo("A_"), "the outfit layer");
        Assert.That(Worn(new EquipmentSetName(), P(10, 1, 3), P(11, 2, 3)).Name, Is.Empty, "layer 3 is not read");
        Assert.That(Worn(new EquipmentSetName(), P(10, 1), P(11, 2, expired: true)).Name, Is.Empty, "an expired piece");
    }

    [Test]
    public void TheLastSetInIdOrderNamesIt()
    {
        var s = Worn(new EquipmentSetName(), P(21, 4), P(10, 1), P(20, 3), P(11, 2));
        Assert.That((s.Name, s.HasName), Is.EqualTo(("B_", false)));
        // the later layer wins over a lower set id
        Assert.That(Worn(new EquipmentSetName(), P(20, 3, 0), P(21, 4, 0), P(10, 1, 2), P(11, 2, 2)).Name, Is.EqualTo("A_"));
    }

    [Test]
    public void ANameIsStoredOnlyWhenAnEffectChangesOrForced()
    {
        var s = Worn(new EquipmentSetName(), P(30, 5), P(31, 6));
        Assert.That(s.Name, Is.Empty, "no set effect, nothing changed");
        s.Refresh(Sets, new[] { P(30, 5), P(31, 6) }, true);
        Assert.That(s.Name, Is.EqualTo("C_"), "forced");
        Worn(s, P(30, 5));
        Assert.That(s.Name, Is.EqualTo("C_"), "taking off a piece changes no effect, the old name stays");
    }

    [Test]
    public void OnlySetItemsAndLayerThreeMarkTheRefresh()
    {
        var s = new EquipmentSetName();
        s.ItemChanged(Sets, 40, 1);
        Assert.That(s.RefreshIfDirty(Sets, new[] { P(10, 1), P(11, 2) }), Is.False);
        Assert.That(s.Name, Is.Empty);
        s.ItemChanged(Sets, 40, 3);
        Assert.That(s.RefreshIfDirty(Sets, new[] { P(10, 1), P(11, 2) }), Is.True);
        Assert.That(s.Name, Is.EqualTo("A_"));
        Assert.That(s.RefreshIfDirty(Sets, new[] { P(10, 1) }), Is.False, "the mark is cleared");
    }
}

/// <summary>EquipmentSetName on the data's sets (needs MS2_DATA / MS2_GMS2_DATA): every set with an animation prefix on a part
/// that also has a set effect names the equipment when all its items are worn on one layer.</summary>
[DataFixture]
public class EquipmentSetNameDataTests
{
    [Test, GameData]
    public void EveryCompleteMotionSetNamesTheEquipment()
    {
        var sets = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en").SetItems;
        var motion = sets.All.Where(s => s.Parts.Any(p => p.Key <= s.ItemIds.Count && p.Value.AnimationPrefix.Length > 0 && p.Value.SetEffect.Length > 0)).ToList();
        Assert.That(motion, Is.Not.Empty, "no set part with an animation prefix and a set effect");
        var unnamed = new List<int>();
        foreach (var set in motion)
        {
            var s = new EquipmentSetName();
            var worn = set.ItemIds.Select((id, i) => new EquipmentSetName.Piece(id, 1000 + i, 1, false)).ToList();
            foreach (var w in worn) s.ItemChanged(sets, w.SetItemId, w.Layer);
            s.RefreshIfDirty(sets, worn);
            if (s.Name.Length == 0) unnamed.Add(set.Id);
        }
        Assert.That(unnamed, Is.Empty, $"{motion.Count} motion sets");
    }
}
