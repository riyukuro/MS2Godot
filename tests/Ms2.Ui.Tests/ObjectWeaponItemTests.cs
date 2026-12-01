using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The object weapons (the items a weapon cube puts in the hand, groups 180..183): the skill of the held item
/// (CItemData::FUN_14053dc90, itemdata.cpp:1142-1150), its cast flag (PC::m_n1050) and the skill state's release
/// (StateSkill vfunc_4 / vfunc_5 / vfunc_7, FUN_1417ebc00), and every object weapon item of the data.
/// </summary>
[DataFixture]
public class ObjectWeaponItemTests
{
    static ItemData Item(int id, int skill) => new() { Id = id, Type = 1, Subtype = 0x51, Param1 = skill };

    [Test]
    public void TheItemSkillIsParam1OfAnEquipOfSubtype80To83Only()
    {
        Assert.That(new ItemData { Type = 1, Subtype = 0x50, Param1 = 7 }.ObjectWeaponSkillId, Is.EqualTo(7));
        Assert.That(new ItemData { Type = 1, Subtype = 0x53, Param1 = 7 }.ObjectWeaponSkillId, Is.EqualTo(7));
        Assert.That(new ItemData { Type = 1, Subtype = 0x54, Param1 = 7 }.ObjectWeaponSkillId, Is.EqualTo(0), "subtype past 0x53");
        Assert.That(new ItemData { Type = 1, Subtype = 0x4f, Param1 = 7 }.ObjectWeaponSkillId, Is.EqualTo(0));
        Assert.That(new ItemData { Type = 2, Subtype = 0x50, Param1 = 7 }.ObjectWeaponSkillId, Is.EqualTo(0), "not an equip");
    }

    [Test]
    public void TheGms2ObjectWeaponSkillFillsParam1()
    {
        var env = XElement.Parse("<environment><property type=\"1\" subtype=\"0\" /><objectWeaponSkill skillID=\"99900011\" /></environment>");
        var d = ItemData.Load(18100005, env, false);
        d.FillEquipSubtype();
        Assert.That(d.EquipSubtype, Is.EqualTo(81), "the 181 group on a subtype 0 file");
        Assert.That(d.ObjectWeaponSkillId, Is.EqualTo(99900011));
        var kms = XElement.Parse("<environment><property type=\"1\" subtype=\"81\" param1=\"99900021\" /><objectWeaponSkill skillID=\"5\" /></environment>");
        Assert.That(ItemData.Load(18100008, kms, false).ObjectWeaponSkillId, Is.EqualTo(99900021), "a param1 on the property wins");
    }

    [Test]
    public void HoldSetsTheCastFlagAndTheEquipAndReleaseClearsThem()
    {
        var h = new HeldItem();
        int changed = 0;
        h.Changed += () => changed++;
        h.Release();
        Assert.That(changed, Is.EqualTo(0), "nothing held: FUN_14165f1f0(0, 0) changes nothing");
        Assert.That(h.Hold(18100005, true), Is.True);
        Assert.That(h.CastFlag, Is.True);
        Assert.That(h.Equip, Is.Not.Null);
        Assert.That(h.Equip.Id, Is.EqualTo(18100005));
        Assert.That(h.Equip.Slot, Is.EqualTo(EquipSlot.RH));
        Assert.That(changed, Is.EqualTo(1), "the quick slot refresh on hold");
        h.Release();
        Assert.That(h.CastFlag, Is.False);
        Assert.That(h.Equip, Is.Null);
        Assert.That(changed, Is.EqualTo(2), "and on release");
        Assert.That(h.Hold(18100005, false), Is.False);
        Assert.That(changed, Is.EqualTo(2), "no item data: nothing held, no refresh");
    }

    [Test]
    public void TheHeldSkillIsCastOnlyWhileTheFlagIsSet()
    {
        var items = new Dictionary<int, ItemData> { [18100005] = Item(18100005, 99900011) };
        Func<int, ItemData> get = id => items.GetValueOrDefault(id);
        var h = new HeldItem();
        Assert.That(h.Skill(get), Is.EqualTo(0));
        h.Hold(18100005, true);
        Assert.That(h.Skill(get), Is.EqualTo(99900011));
        Assert.That(h.CastSkill(get), Is.EqualTo(99900011));
        Assert.That(h.CastSent(1, 99900011, 99900011), Is.False, "main type 1 keeps the flag");
        Assert.That(h.CastSent(4, 99900012, 99900011), Is.False, "another skill keeps it");
        Assert.That(h.CastSent(4, 99900011, 99900011), Is.True);
        Assert.That(h.CastFlag, Is.False);
        Assert.That(h.CastSkill(get), Is.EqualTo(0), "sent: the key and the slots no longer give the item's skill");
        Assert.That(h.Skill(get), Is.EqualTo(99900011), "the item is still held");
        Assert.That(h.Held, Is.True);
    }

    [Test]
    public void TheSkillStateLetsTheItemGoOnEnterByItsFlagAndOnLeaveByItsSkill()
    {
        var sent = new List<IOutPacket>();
        var h = new HeldItem();
        h.Hold(18100005, true);
        Assert.That(h.EnterSkill(false), Is.False, "releaseObjectWeapon 0 keeps the item");
        Assert.That(h.Held, Is.True);
        Assert.That(h.LeaveSkill(99900012, 99900011, sent.Add), Is.False, "leaving another skill's state keeps it");
        Assert.That(sent, Is.Empty);
        Assert.That(h.LeaveSkill(99900011, 99900011, sent.Add), Is.True);
        Assert.That(h.Held, Is.False);
        Assert.That(sent, Has.Count.EqualTo(1));
        Assert.That(sent[0], Is.InstanceOf<HeldItemReleaseRequest>(), "RequestCube 0x12");
        Assert.That(h.LeaveSkill(99900011, 99900011, sent.Add), Is.False, "nothing held");

        h.Hold(18100005, true);
        Assert.That(h.EnterSkill(true), Is.True);
        Assert.That(h.Held, Is.False);
        Assert.That(sent, Has.Count.EqualTo(1), "the enter release sends nothing (FUN_14165f1f0(0, 0))");
    }

    [Test]
    public void TheAttackKeyGivesTheRightHandItemSkillOnARowWithoutNormalAttack()
    {
        var table = WeaponActionTable.Load(XDocument.Parse("<ms2><weapon rh=\"0\" lh=\"0\" normalAttack=\"1\" actionprefix=\"\" />"
            + "<weapon rh=\"81\" lh=\"0\" normalAttack=\"0\" actionprefix=\"ObjectWeapon_TypeB_\" /></ms2>"));
        var items = new Dictionary<int, ItemData> { [18100005] = Item(18100005, 99900011) };
        items[18100005].FillEquipSubtype();
        var h = new HeldItem();
        h.Hold(18100005, true);
        var held = table.HeldAction(h.Equip, h.Equip, items.GetValueOrDefault, _ => true);
        Assert.That(held?.Prefix, Is.EqualTo("ObjectWeapon_TypeB_"), "the same item in both hands: the left counts 0");
        Assert.That(SkillCast.NormalAttackSkillId(held, table, h.Skill(items.GetValueOrDefault)), Is.EqualTo(99900011));
    }

    [Test]
    public void ReleaseObjectWeaponDefaultsToOn()
    {
        var doc = XDocument.Parse("<ms2>"
            + "<skill id=\"99900011\"><basic><kinds type=\"0\" subType=\"0\" /></basic></skill>"
            + "<skill id=\"99900901\"><basic><kinds type=\"0\" subType=\"0\" releaseObjectWeapon=\"0\" /></basic></skill></ms2>");
        var t = new SkillDataTable(() => new[] { doc }, (e, n, _) => e.Elements(n).ToList());
        Assert.That(t.GetSkillData(99900011).ReleaseObjectWeapon, Is.True);
        Assert.That(t.GetSkillData(99900901).ReleaseObjectWeapon, Is.False);
    }

    /// <summary>Every object weapon item id of the data: the KMS itemdata/180..183.xml rows, the GMS2 item/1/8x/ files.</summary>
    static List<int> ObjectWeaponIds(PackSet packs)
    {
        var ids = new SortedSet<int>();
        for (int file = 180; file <= 183; file++)
            if (packs.Exists("Xml", $"itemdata/{file}.xml") && GameStrings.Parse(packs.Read("Xml", $"itemdata/{file}.xml"))?.Root is { } root)
                foreach (var e in root.Elements("item")) ids.Add(Xml.Int(e, "id"));
        foreach (var id in ItemDataTable.PerItemIndex(packs.List("Xml")).Keys)
            if (id / 100000 is >= 180 and <= 183) ids.Add(id);
        return ids.ToList();
    }

    [Test]
    [GameData]
    public void EveryObjectWeaponItemHasItsSkillItsKindAndItsStance()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var tables = new GameTables(packs, "en");
        var items = tables.Items;
        var actions = WeaponActionTable.Load(packs);
        bool gms2 = DataSets.Name == "gms2";
        var ids = ObjectWeaponIds(packs);
        Assert.That(ids, Has.Count.EqualTo(gms2 ? 114 : 101));
        var noSkill = new List<int>();
        var unknownSkill = new List<int>();
        var gated = new List<int>();
        int keeps = 0;
        foreach (int id in ids)
        {
            var d = items.Get(id);
            // a file whose environment's feature is off is not an item of the data (FeatureElements.SelectEnvironment)
            if (d == null) { gated.Add(id); continue; }
            int kind = 80 + id / 100000 - 180;
            Assert.That(d.EquipSubtype, Is.EqualTo(kind), $"{id}: the kind of its group");
            // PC::UpdateWeaponAction with the held item in both hands (layer 5 first): the left counts 0, the row of its kind
            var equip = new EquipItem { Id = id, Slot = EquipSlot.RH, Amount = 1 };
            var held = actions.HeldAction(equip, equip, items.Get, _ => true);
            Assert.That(held, Is.Not.Null, $"{id}: a weapon action row");
            Assert.That(held.Prefix, Is.EqualTo($"ObjectWeapon_Type{(char)('A' + kind - 80)}_"), $"{id}: the stance prefix");
            int skill = d.ObjectWeaponSkillId;
            if (skill == 0) { noSkill.Add(id); continue; }
            // PC::GetNormalAttackSkillId: the row's normalAttack is 0, so the attack key casts the item's skill
            Assert.That(SkillCast.NormalAttackSkillId(held, actions, skill), Is.EqualTo(skill), $"{id}: the attack key");
            var s = tables.Skills.GetSkillData((uint)skill);
            if (s == null) { unknownSkill.Add(id); continue; }
            if (!s.ReleaseObjectWeapon) keeps++;
        }
        TestContext.Progress.WriteLine($"{DataSets.Name}: {ids.Count} object weapons, behind an off feature [{string.Join(' ', gated)}], no skill [{string.Join(' ', noSkill)}], "
            + $"skill not in the data [{string.Join(' ', unknownSkill)}], {keeps} skills keep the item on cast");
        Assert.That(gated, Is.EqualTo(gms2 ? new[] { 18000101, 18100101, 18100102, 18100103 } : Array.Empty<int>()), "GMS2 items behind an off feature");
        // GMS2 has four items the KMS data lacks with no objectWeaponSkill; the KMS item 18000016's skill 99901010 has no row
        Assert.That(noSkill, Is.EqualTo(gms2 ? new[] { 18000001, 18100001, 18100002, 18100003 } : Array.Empty<int>()));
        Assert.That(unknownSkill, Is.EqualTo(gms2 ? Array.Empty<int>() : new[] { 18000016 }));
        Assert.That(keeps, Is.EqualTo(22), "releaseObjectWeapon 0: the 180 and 183 groups and two of 181");
    }
}
