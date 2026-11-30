using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The cast skill's super armor: &lt;basic&gt;&lt;stateAttr superArmor superArmorApplyFieldType&gt; (SkillData::Load,
/// skilloverlapcompare.cpp:856-857), CSkillRecord::GetSuperArmor's field test (skillrecord.cpp:410-415 through
/// AdditionalCliList::FUN_1409726e0, additionalcli_2.cpp:1008-1016) and AdditionalCliList::GetSuperArmor's larger of the cast's
/// in StateSkill and the buffs' (additionalcli_2.cpp:599-612), over every skill of both data sets.
/// </summary>
[DataFixture]
public class SkillSuperArmorTests
{
    static SkillData Load(string stateAttr) => SkillData.Load(XElement.Parse("<skill id=\"10100021\"><basic>" + stateAttr
        + "</basic><level value=\"1\"/></skill>"), (_, _, _) => new System.Collections.Generic.List<XElement>());

    static SkillAttackDamage PushAttack() => new() { Push = 1, PushDistance = 100f, PushDuration = 0.3f };

    [Test]
    public void TheCastsArmorCountsInTheFieldsItsTypeNames()
    {
        var everywhere = Load("<stateAttr superArmor=\"3\"/>");
        var offType9 = Load("<stateAttr superArmor=\"3\" superArmorApplyFieldType=\"1\"/>");
        var onType9 = Load("<stateAttr superArmor=\"3\" superArmorApplyFieldType=\"2\"/>");
        var none = Load("<stateAttr battle=\"1\"/>");
        Assert.That((everywhere.SuperArmor, everywhere.SuperArmorApplyFieldType, offType9.SuperArmorApplyFieldType, none.SuperArmor),
            Is.EqualTo((3u, 0, 1, 0u)));
        Assert.That((everywhere.CastSuperArmor(false), everywhere.CastSuperArmor(true)), Is.EqualTo((3u, 3u)), "type 0 counts everywhere");
        Assert.That((offType9.CastSuperArmor(false), offType9.CastSuperArmor(true)), Is.EqualTo((3u, 0u)), "type 1 counts off map type 9");
        Assert.That((onType9.CastSuperArmor(false), onType9.CastSuperArmor(true)), Is.EqualTo((0u, 3u)), "type 2 counts on map type 9 only");
        Assert.That(none.CastSuperArmor(false), Is.EqualTo(0u));
        // GetSuperArmor: in StateSkill the cast's 3 holds a push the buffs' 1 lets through; outside it only the buffs' counts
        var push = PushAttack();
        uint inSkill = HitReaction.SuperArmor(HitReaction.StateSkill, everywhere.CastSuperArmor(false), 1);
        uint idle = HitReaction.SuperArmor(HitReaction.StateIdle, everywhere.CastSuperArmor(false), 1);
        Assert.That((inSkill, idle), Is.EqualTo((3u, 1u)));
        Assert.That((HitReaction.SuperArmorHolds(push, inSkill, false, true, false), HitReaction.SuperArmorHolds(push, idle, false, true, false)),
            Is.EqualTo((true, false)));
        var breaker = PushAttack(); breaker.SuperArmorBreak = 1;
        Assert.That(HitReaction.SuperArmorHolds(breaker, inSkill, false, true, false), Is.False, "superArmorBreak passes the cast's armor");
    }

    /// <summary>
    /// Every &lt;skill&gt; of the data's skill files (SkillDataTable::LoadSkillData's list): the row's super armor and field type
    /// are the stateAttr's, and in StateSkill a push of no superArmorBreak is held by the cast exactly when the client's
    /// FUN_140970c10 holds it for that armor (1: never against a push; 3: always) in the fields the type names.
    /// </summary>
    [Test]
    [GameData]
    public void EverySkillsStateAttrArmorIsReadAndHoldsByItsLevel()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var table = GameTables.Shared(packs, "en").Skills.Skills;
        var raw = new System.Collections.Generic.Dictionary<uint, (uint Armor, int Field)>();
        int skills = 0;
        foreach (var f in GameTables.SkillFiles(packs))
        {
            string text = PerSkillFile.Wrap(f, Ms2.Formats.Text.PackXml.Text(packs.Read("Xml", f)));
            foreach (var e in XDocument.Parse(text).Descendants("skill"))
            {
                if (!uint.TryParse((string)e.Attribute("id"), out uint id)) continue;
                skills++;
                var st = e.Element("basic")?.Element("stateAttr");
                uint armor = uint.TryParse((string)st?.Attribute("superArmor"), out uint a) ? a : 0;
                int field = int.TryParse((string)st?.Attribute("superArmorApplyFieldType"), out int t) ? t : 0;
                if (armor != 0) raw[id] = (armor, field);
            }
        }
        Assert.That(skills, Is.GreaterThan(1000), "the skill files were not read");
        Assert.That(raw, Is.Not.Empty, "no skill with a stateAttr superArmor");
        Assert.That(raw[10100021].Armor, Is.EqualTo(3u), "10100021's armor");
        Assert.That(raw[10100171], Is.EqualTo((3u, 1)), "10100171's armor and field type");

        var push = PushAttack();
        var bad = new System.Collections.Generic.List<string>();
        var byKind = new System.Collections.Generic.SortedDictionary<string, int>();
        int rowsWithArmor = 0;
        foreach (var row in table.Values) if (row.SuperArmor != 0) rowsWithArmor++;
        foreach (var (id, (armor, field)) in raw)
        {
            string kind = $"armor {armor} field {field}";
            byKind[kind] = byKind.TryGetValue(kind, out int n) ? n + 1 : 1;
            var row = table.GetSkillData(id);
            if (row == null) { bad.Add($"{id}: no row"); continue; }
            if (row.SuperArmor != armor || row.SuperArmorApplyFieldType != field)
            {
                bad.Add($"{id}: row {row.SuperArmor}/{row.SuperArmorApplyFieldType}, data {armor}/{field}");
                continue;
            }
            foreach (bool type9 in new[] { false, true })
            {
                bool counts = field == 0 || (field == 2) == type9;
                uint got = HitReaction.SuperArmor(HitReaction.StateSkill, row.CastSuperArmor(type9), 0);
                bool holds = HitReaction.SuperArmorHolds(push, got, false, true, false);
                bool want = counts && armor == 3;
                if (got != (counts ? armor : 0u) || holds != want)
                    bad.Add($"{id} on map type 9 {type9}: armor {got}, holds a push {holds}");
                if (HitReaction.SuperArmor(HitReaction.StateIdle, row.CastSuperArmor(type9), 0) != 0)
                    bad.Add($"{id}: the cast's armor counted outside StateSkill");
            }
        }
        TestContext.Out.WriteLine($"{DataSets.Name}: {skills} skills, {raw.Count} with a super armor ({string.Join(", ", byKind.Select(k => $"{k.Key}: {k.Value}"))}), "
            + $"{rowsWithArmor} rows with one, {bad.Count} bad");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(20)));
        Assert.That(rowsWithArmor, Is.EqualTo(raw.Count), "a row has a super armor its skill's stateAttr lacks");
    }
}
