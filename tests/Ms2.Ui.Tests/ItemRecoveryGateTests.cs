using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// An item skill whose additional effect recovers hp, sp or ep is refused at the cast while that stat is already full
/// (CSkillSlot item check, skillslot.cpp:3053-3082: refusal 8 / 9 / 10 from the effect's &lt;Recovery&gt; block, additionalactionadditional.cpp:1266;
/// GMS2's RecoveryProperty). The gate is the total reaching the current value (FUN_141670a30 &lt;= FUN_141670a00).
/// </summary>
[NonParallelizable]   // GameTables hooks are process-wide
[DataFixture]
public class ItemRecoveryGateTests
{
    static SkillTables Skills(string skill) =>
        new(JobTable.Empty, new SkillDataTable(() => new[] { XDocument.Parse("<ms2>" + skill + "</ms2>") }, (e, name, _) => e.Elements(name).ToList()));

    // main type 3 is an item kind; the effect id 7000 is looked up through SlotWorld.AdditionalLevel
    const string ItemSkill = "<skill id=\"700\"><basic mainType=\"3\"/><level value=\"1\"><motion sequenceName=\"Use\"/><actionAdditional additionalID=\"7000\" level=\"1\"/></level></skill>";

    static AdditionalData Effect(string recovery) => AdditionalData.Load(XElement.Parse(
        "<additional id=\"7000\"><level level=\"1\"><Basic durationTick=\"0\"/>" + recovery + "</level></additional>"), _ => true);

    static SlotWorld World(SkillTables t, AdditionalData effect, long hp, long sp, long ep) => new()
    {
        Tables = t, Jobs = new JobSystem(t), Level = 10, Field = new SlotField(),
        Hp = hp, Sp = sp, Ep = ep, MaxHp = 100, MaxSp = 100, MaxEp = 100,
        AdditionalLevel = (id, lv) => id == 7000 ? effect.GetLevel(lv) : null,
    };

    static int Why(SlotWorld w) => SkillCast.ItemRequest(w, new CastWorld(), new CastRequest(0, 0, 77, 5000), 700, 0x99).Why;

    [TestCase("<Recovery epValue=\"30\"/>", 100, 100, 99, 10)]
    [TestCase("<Recovery epRate=\"0.3\"/>", 100, 100, 99, 10)]
    [TestCase("<Recovery spValue=\"30\"/>", 100, 99, 100, 9)]
    [TestCase("<Recovery spRate=\"0.3\"/>", 100, 99, 100, 9)]
    [TestCase("<Recovery hpValue=\"30\"/>", 99, 100, 100, 8)]
    [TestCase("<Recovery hpRate=\"0.3\"/>", 99, 100, 100, 8)]
    public void ARecoveryItemIsRefusedAtFullAndCastBelow(string recovery, long hp, long sp, long ep, int why)
    {
        // the stat under test is one short of its total: casts; the same stat at its total: refused with 8 / 9 / 10
        var t = Skills(ItemSkill);
        var effect = Effect(recovery);
        var below = SkillCast.ItemRequest(World(t, effect, hp, sp, ep), new CastWorld(), new CastRequest(0, 0, 77, 5000), 700, 0x99);
        Assert.That((below.Why, below.Record != null), Is.EqualTo((0, true)), "one short of the total casts");
        var full = World(t, effect, why == 8 ? 100 : hp, why == 9 ? 100 : sp, why == 10 ? 100 : ep);
        Assert.That(Why(full), Is.EqualTo(why), "at the total");
        full.Hp = full.MaxHp + 5; full.Sp = full.MaxSp + 5; full.Ep = full.MaxEp + 5;
        Assert.That(Why(full), Is.EqualTo(why), "above the total (the total is not greater than the current value)");
    }

    [Test]
    public void OnlyTheRecoveredStatCountsAndOnlyForAnItemKind()
    {
        var t = Skills(ItemSkill);
        // an ep recovery with hp and sp full: casts
        Assert.That(Why(World(t, Effect("<Recovery epValue=\"30\"/>"), 100, 100, 50)), Is.Zero);
        // an effect without a recovery block never refuses
        Assert.That(Why(World(t, Effect(""), 100, 100, 100)), Is.Zero);
        // the same effect on a skill that is not an item kind is not checked
        var plain = Skills(ItemSkill.Replace("mainType=\"3\"", "mainType=\"1\""));
        Assert.That(SkillCast.Request(World(plain, Effect("<Recovery epValue=\"30\"/>"), 100, 100, 100), new CastWorld(),
            new CastRequest(700, 1, 77, 5000) { HasSequence = true }, _ => 100).Why, Is.Zero);
        // an unknown effect is skipped
        var w = World(t, Effect("<Recovery epValue=\"30\"/>"), 100, 100, 100);
        w.AdditionalLevel = (_, _) => null;
        Assert.That(Why(w), Is.Zero);
    }

    [Test]
    public void TheRecoveryBlockIsReadInBothForms()
    {
        var kms = Effect("<Recovery hpValue=\"5\" hpRate=\"0.5\" spValue=\"6\" spRate=\"0.25\" epValue=\"7\" epRate=\"0.125\"/>").GetLevel(1);
        Assert.That((kms.RecoveryHpValue, kms.RecoveryHpRate, kms.RecoverySpValue, kms.RecoverySpRate, kms.RecoveryEpValue, kms.RecoveryEpRate),
            Is.EqualTo((5L, 0.5f, 6L, 0.25f, 7L, 0.125f)));
        Assert.That((kms.RecoversHp, kms.RecoversSp, kms.RecoversEp), Is.EqualTo((true, true, true)));
        var gms2 = AdditionalData.Load(AdditionalTable.FromGms2(8, XElement.Parse(
            "<ms2><level><BasicProperty level=\"1\" buffType=\"2\"/><RecoveryProperty epValue=\"9\"/></level></ms2>")), _ => true).GetLevel(1);
        Assert.That((gms2.RecoveryEpValue, gms2.RecoversEp, gms2.RecoversHp, gms2.RecoversSp), Is.EqualTo((9L, true, false, false)));
        Assert.That(Effect("").GetLevel(1).RecoversEp, Is.False);
    }

    [Test]
    public void TheRecoveryFlagsAndTheDotGateAreRead()
    {
        // the defaults of RecoveryProperty (additionalactionadditional.h:435): the text shows, criticals are not disabled
        var plain = Effect("<Recovery hpValue=\"5\"/>").GetLevel(1);
        Assert.That((plain.RecoveryShowUiText, plain.RecoveryRate, plain.RecoveryDisableCriticalRecovery), Is.EqualTo((true, 0f, false)));
        var flags = Effect("<Recovery showUIText=\"false\" RecoveryRate=\"0.25\" disableCriticalRecovery=\"true\"/>").GetLevel(1);
        Assert.That((flags.RecoveryShowUiText, flags.RecoveryRate, flags.RecoveryDisableCriticalRecovery), Is.EqualTo((false, 0.25f, true)));
        Assert.That(flags.RecoversHp || flags.RecoversSp || flags.RecoversEp, Is.False, "the shared rate is not one pool's value");
        Assert.That(flags.IsRecovery, Is.True, "IsRecovery counts the shared rate (@0x140174f20)");
        // IsRecovery: positive numbers only; a dot condition needs an interval
        Assert.That(Effect("").GetLevel(1).IsRecovery, Is.False);
        Assert.That(Effect("<Recovery hpValue=\"-5\"/>").GetLevel(1).IsRecovery, Is.False);
        Assert.That(plain.IsRecovery, Is.True);
        AdditionalLevelData Dot(string basic) => AdditionalData.Load(XElement.Parse("<additional id=\"7000\"><level level=\"1\"><Basic " + basic
            + "/><Recovery epValue=\"3\"/></level></additional>"), _ => true).GetLevel(1);
        Assert.That(Dot("dotCondition=\"1\" intervalTick=\"0\"").IsRecovery, Is.False, "a dot without an interval");
        Assert.That(Dot("dotCondition=\"1\" intervalTick=\"1000\"").IsRecovery, Is.True);
        Assert.That(Dot("intervalTick=\"0\"").IsRecovery, Is.True, "no dot condition: the interval is not tested");
        // the GMS2 files carry the same attribute names in RecoveryProperty
        var gms2 = AdditionalData.Load(AdditionalTable.FromGms2(8, XElement.Parse(
            "<ms2><level><BasicProperty level=\"1\" buffType=\"2\"/><RecoveryProperty showUIText=\"false\" disableCriticalRecovery=\"true\" hpRate=\"0.5\"/></level></ms2>")), _ => true).GetLevel(1);
        Assert.That((gms2.RecoveryShowUiText, gms2.RecoveryDisableCriticalRecovery, gms2.IsRecovery), Is.EqualTo((false, true, true)));
    }

    [Test]
    public void TheSkillLevelsEffectLinksAreReadInBothForms()
    {
        var kms = Skills(ItemSkill).Skills.GetSkillLevelData(700, 1);
        Assert.That(kms.Additional, Is.EqualTo(new[] { (7000u, (ushort)1) }));
        // the GMS2 files: the level's own <conditionSkill> rows (all splash 0 in the data); a motion's nested splash row is not one
        var gms2 = new SkillDataTable(() => new[] { XDocument.Parse("<ms2><skill id=\"701\"><basic mainType=\"3\"/><level value=\"1\">"
            + "<conditionSkill splash=\"0\" level=\"2\" skillID=\"7001\"/><motion><attack><conditionSkill splash=\"1\" level=\"1\" skillID=\"9\"/></attack></motion></level></skill></ms2>") },
            (e, name, _) => e.Elements(name).ToList(), gms2Rows: true);
        Assert.That(gms2.GetSkillLevelData(701, 1).Additional, Is.EqualTo(new[] { (7001u, (ushort)2) }), "the level's own links only");
    }

    /// <summary>Every effect level of the data set: the recovery flags agree with the row's own attributes, and the numbers say how many levels use each.</summary>
    [Test, GameData]
    public void EveryRecoveryRowOfTheDataKeepsItsFlags()
    {
        using var packs = new PackSet(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        var add = tables.Additional;
        var ids = tables.Skills.Skills.Values.SelectMany(s => s.Levels).SelectMany(l => l.Additional).Select(a => a.Id).Distinct().ToList();
        int rows = 0, hidden = 0, shared = 0, noCrit = 0, notRecovery = 0, dotGated = 0;
        foreach (uint id in ids)
            for (ushort lv = 1; lv <= 30; lv++)
            {
                var l = add.GetLevel(id, lv);
                if (l == null) continue;
                bool any = l.RecoversHp || l.RecoversSp || l.RecoversEp || l.RecoveryRate != 0f;
                if (!any) { Assert.That((l.RecoveryShowUiText, l.RecoveryDisableCriticalRecovery), Is.EqualTo((true, false)), $"effect {id} level {lv} without a recovery row keeps the defaults"); continue; }
                rows++;
                if (!l.RecoveryShowUiText) hidden++;
                if (l.RecoveryRate != 0f) shared++;
                if (l.RecoveryDisableCriticalRecovery) noCrit++;
                if (!l.IsRecovery) notRecovery++;
                if (l.DotCondition != 0) dotGated++;
            }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {rows} recovery effect levels; {hidden} hide the text, {shared} use the shared rate, {noCrit} disable criticals, {notRecovery} not IsRecovery, {dotGated} with a dot condition");
        Assert.That(rows, Is.GreaterThan(0));
    }

    /// <summary>Every item kind skill level of the data set that links a recovery effect: each refuses at the full stat and casts one short.</summary>
    [Test, GameData]
    public void EveryRecoveryItemSkillOfTheDataRefusesAtFull()
    {
        using var packs = new PackSet(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        var add = tables.Additional;
        int levels = 0, hp = 0, sp = 0, ep = 0;
        var bad = new List<string>();
        foreach (var s in tables.Skills.Skills.Values.Where(s => s.IsItemKind))
            foreach (var l in s.Levels)
            {
                var recover = l.Additional.Select(a => (a, e: add.GetLevel(a.Id, a.Level))).Where(x => x.e != null).ToList();
                if (!recover.Any(x => x.e.RecoversHp || x.e.RecoversSp || x.e.RecoversEp)) continue;
                levels++;
                var first = recover.First(x => x.e.RecoversHp || x.e.RecoversSp || x.e.RecoversEp).e;
                int want = first.RecoversHp ? 8 : first.RecoversSp ? 9 : 10;
                if (want == 8) hp++; else if (want == 9) sp++; else ep++;
                var w = new SlotWorld { Tables = tables.Skills, Jobs = new JobSystem(tables.Skills), Level = 60, Field = new SlotField(),
                    MaxHp = 100, MaxSp = 100, MaxEp = 100, AdditionalLevel = add.GetLevel };
                w.Hp = w.Sp = w.Ep = 100;
                int got = SkillCast.Check(w, new CastWorld { GameTime = 1000 }, l, new CastRequest(s.Id, 1, 1, 1) { HasSequence = l.HasSequenceName });
                if (got != want) bad.Add($"skill {s.Id} level {l.Level}: want {want}, got {got}");
            }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {levels} recovery item skill levels (hp {hp}, sp {sp}, ep {ep}); {bad.Count} wrong");
        Assert.That(levels, Is.GreaterThan(0));
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(20)));
    }
}
