using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The combo block (Unk_SkillBlockA4::Load @0x140802ef0, skillleveldata.cpp:493) and the changeSkill block
/// (Unk_SkillBlockB0::Load @0x1408034a0, :600) a cast reads through its level: the KMS client loads both from &lt;basic&gt;
/// (SkillData::Load, skilloverlapcompare.cpp:874-875), the GMS2 per-skill files write them in every &lt;level&gt;. The output skill
/// (CSkillSystem::FUN_141764be0, skillslot.cpp:2057, through GetOutputSkill :508) is what walks the basic attack's combo.
/// </summary>
[DataFixture]
public class SkillLevelBlockTests
{
    static readonly Func<XElement, string, string, List<XElement>> Levels = (e, name, _) => e.Elements(name).ToList();

    /// <summary>A GMS2-shaped row: no combo or changeSkill in basic, a different one in each level.</summary>
    const string Gms2Row = "<skill id=\"5\"><basic><kinds type=\"0\" subType=\"1\"/></basic>"
        + "<level value=\"1\"><combo comboSkill=\"1\" comboOriginSkill=\"4\" inputSkill=\"5\" outputSkill=\"6\"/>"
        + "<changeSkill changeSkillCheckEffectID=\"\" changeSkillID=\"\" originSkillID=\"0\"/></level>"
        + "<level value=\"2\"><combo chargingSkill=\"1\" disableChargingAttackSkipFrame=\"1\" comboOriginSkill=\"4\" inputSkill=\"5\" outputSkill=\"7\"/>"
        + "<changeSkill changeSkillCheckEffectID=\"100\" changeSkillCheckEffectLevel=\"1\" changeSkillCheckEffectOverlapCount=\"1\""
        + " changeSkillID=\"9\" autoChange=\"1\" originSkillID=\"0\"/></level></skill>";

    /// <summary>A KMS-shaped row: the blocks in basic; a stray level block is not read.</summary>
    const string KmsRow = "<skill id=\"8\" originID=\"3\"><basic mainType=\"1\"><combo inputSkill=\"8\" outputSkill=\"10\" chargingSkill=\"1\"/>"
        + "<changeSkill changeSkillCheckEffectID=\"100\" changeSkillCheckEffectLevel=\"1\" changeSkillCheckEffectOverlapCount=\"1\" changeSkillID=\"11\"/></basic>"
        + "<level value=\"1\"/><level value=\"2\"><combo inputSkill=\"8\" outputSkill=\"12\"/><changeSkill changeSkillID=\"13\"/></level></skill>";

    [Test]
    public void AGms2LevelReadsItsOwnComboAndChangeBlocks()
    {
        var s = SkillData.Load(XElement.Parse(Gms2Row), Levels, gms2Row: true);
        var one = s.GetLevelData(1);
        var two = s.GetLevelData(2);
        Assert.That(s.Combo, Is.SameAs(SkillCombo.None), "basic holds no combo");
        Assert.That((one.Combo.Output(5), one.Combo.ComboSkill, one.Combo.ChargingSkill), Is.EqualTo((6u, true, false)));
        Assert.That((two.Combo.Output(5), two.Combo.ComboSkill, two.Combo.ChargingSkill, two.Combo.DisableChargingAttackSkipFrame),
            Is.EqualTo((7u, false, true, true)));
        Assert.That(SkillFollow.IsOutputSkill(one, 6) && !SkillFollow.IsOutputSkill(one, 7) && SkillFollow.IsOutputSkill(two, 7), Is.True);
        Assert.That(one.Change.ChangeSkillId, Is.Empty);
        Assert.That((two.Change.ChangeSkillAt(0), two.Change.AutoChange, two.Change.CheckEffectCompareFunc.Single()), Is.EqualTo((9u, 1, 1)));
        Assert.That(s.OriginId, Is.EqualTo(4u), "comboOriginSkill stands for the root originID");
    }

    /// <summary>The push block (Unk_SkillBlock170::LoadPush): from &lt;basic&gt; on a KMS row for every level, the level's own on a
    /// GMS2 row; none is 0 (CNpc::MakeDeadPhysXActor then ends before the body).</summary>
    [Test]
    public void TheKillsPushComesFromBasicOnKmsAndFromTheLevelOnGms2()
    {
        var kms = SkillData.Load(XElement.Parse("<skill id='8'><basic><push up='50' back='300' /></basic><level value='1' />"
            + "<level value='2'><push up='1' back='1' /></level></skill>"), Levels);
        Assert.That((kms.GetLevelData(1).Push, kms.GetLevelData(2).Push), Is.EqualTo((new SkillPush(50, 300), new SkillPush(50, 300))));
        var gms2 = SkillData.Load(XElement.Parse("<skill id='5'><basic /><level value='1'><push up='0' back='200' /></level>"
            + "<level value='2'><push up='20' back='400' /></level><level value='3' /></skill>"), Levels, gms2Row: true);
        Assert.That(gms2.Push, Is.EqualTo(default(SkillPush)));
        Assert.That((gms2.GetLevelData(1).Push, gms2.GetLevelData(2).Push, gms2.GetLevelData(3).Push),
            Is.EqualTo((new SkillPush(0, 200), new SkillPush(20, 400), default(SkillPush))));
        Assert.That(new SkillLevelData().Push, Is.EqualTo(default(SkillPush)));
    }

    [Test]
    public void AKmsRowsLevelsShareItsBasicBlocks()
    {
        var s = SkillData.Load(XElement.Parse(KmsRow), Levels);
        foreach (var level in new[] { 1, 2 })
        {
            var lv = s.GetLevelData(level);
            Assert.That(lv.Combo, Is.SameAs(s.Combo), $"level {level}");
            Assert.That(lv.Change, Is.SameAs(s.Change), $"level {level}");
        }
        Assert.That((s.Combo.Output(8), s.Combo.ChargingSkill, s.Change.ChangeSkillAt(0), s.OriginId), Is.EqualTo((10u, true, 11u, 3u)));
        // a level made without the load (the tests' hand-made records) reads its skill's blocks
        Assert.That(new SkillLevelData { Skill = s }.Combo, Is.SameAs(s.Combo));
        Assert.That(new SkillLevelData().Combo, Is.SameAs(SkillCombo.None));
    }

    /// <summary>A GMS2 changeSkill block's changeSkillLevel is the swapped-in skill's level (GMS2 10300191 levels 2-12 swap to
    /// 10300198 level 1, its only level); a block without the list (every KMS one) keeps the cast's level (MyPC::FUN_141526c80,
    /// mypc.cpp:2633).</summary>
    [Test]
    public void ASwapLandsOnTheLevelItsBlockNames()
    {
        const string Check = "changeSkillCheckEffectID=\"900\" changeSkillCheckEffectLevel=\"1\" changeSkillCheckEffectOverlapCount=\"1\"";
        var doc = XDocument.Parse("<ms2><skill id=\"40\"><basic/>"
            + $"<level value=\"1\"><changeSkill {Check} changeSkillID=\"41\" changeSkillLevel=\"1\"/></level>"
            + $"<level value=\"5\"><changeSkill {Check} changeSkillID=\"41\" changeSkillLevel=\"1\"/></level></skill>"
            + "<skill id=\"41\"><basic/><level value=\"1\"/></skill>"
            + $"<skill id=\"42\"><basic mainType=\"1\"><changeSkill {Check} changeSkillID=\"43\"/></basic><level value=\"5\"/></skill>"
            + "<skill id=\"43\"><basic mainType=\"1\"/><level value=\"5\"/></skill></ms2>");
        var t = new SkillTables(JobTable.Empty, new SkillDataTable(() => new[] { doc }, Levels));
        var w = new SlotWorld { Tables = t, HasEffect = (_, _, _, _) => true };
        uint id = 40;
        ushort level = 5;
        Assert.That(SkillCast.ChangeSkill(w, ref id, ref level), Is.True);
        Assert.That((id, level), Is.EqualTo((41u, (ushort)1)), "the named level");
        Assert.That(t.Skills.GetSkillLevelData(id, level), Is.Not.Null);
        id = 42;
        level = 5;
        Assert.That(SkillCast.ChangeSkill(w, ref id, ref level), Is.True);
        Assert.That((id, level), Is.EqualTo((43u, (ushort)5)), "no list: the cast's level");
        // the running-combo branch takes the named level too
        w.RunningLevel = () => new SkillLevelData { Combo = new SkillCombo { InputSkill = 41, OutputSkill = 44 } };
        id = 40;
        level = 5;
        Assert.That(SkillCast.ChangeSkill(w, ref id, ref level), Is.True);
        Assert.That((id, level), Is.EqualTo((41u, (ushort)1)));
    }

    /// <summary>The autoTargeting block (Unk_SkillBlock160::Load @0x140803140, skillleveldata.cpp:551) a cast reads through its
    /// level: the KMS one from &lt;basic&gt; (skilloverlapcompare.cpp:877), a GMS2 level's own (GMS2 10200171: autoTargetUseMove
    /// 0 at level 1, 1 from level 2). The targeting key of the cooldown key (GetMotionKey) reads the level's.</summary>
    [Test]
    public void ALevelReadsItsOwnAutoTargetingBlock()
    {
        var e = XElement.Parse("<skill id=\"50\"><basic><stateAttr autoTargeting=\"1\" autoTargetingType=\"2\"/></basic>"
            + "<level value=\"1\"><motion sequenceName=\"Attack_01_A\"/>"
            + "<autoTargeting autoTargetingMaxDegree=\"90\" autoTargetingMaxDistance=\"600\" autoTargetingMaxHeight=\"0\" autoTargetUseMove=\"0\"/></level>"
            + "<level value=\"2\"><motion sequenceName=\"Attack_01_A\"/>"
            + "<autoTargeting autoTargetingMaxDegree=\"90\" autoTargetingMaxDistance=\"600\" autoTargetingMaxHeight=\"0\" autoTargetUseMove=\"1\"/></level></skill>");
        var s = SkillData.Load(e, Levels, gms2Row: true);
        Assert.That(s.AutoTarget, Is.SameAs(SkillAutoTargeting.None), "basic holds none");
        var one = s.GetLevelData(1);
        var two = s.GetLevelData(2);
        Assert.That((one.AutoTarget.MaxDegree, one.AutoTarget.MaxDistance, one.AutoTarget.UseMove), Is.EqualTo((90f, 600f, 0)));
        Assert.That((two.AutoTarget.MaxDegree, two.AutoTarget.MaxDistance, two.AutoTarget.UseMove), Is.EqualTo((90f, 600f, 1)));
        Assert.That(s.TargetingKeyOf(two.AutoTarget) - s.TargetingKeyOf(one.AutoTarget), Is.EqualTo(1UL), "useMove is the key's low bit");
        Assert.That(one.MotionKey(0), Is.Not.EqualTo(two.MotionKey(0)));
        var k = SkillData.Load(XElement.Parse("<skill id=\"51\"><basic mainType=\"1\"><autoTargeting autoTargetingMaxDegree=\"60\"/></basic>"
            + "<level value=\"1\"><autoTargeting autoTargetingMaxDegree=\"10\"/></level></skill>"), Levels);
        Assert.That(k.GetLevelData(1).AutoTarget, Is.SameAs(k.AutoTarget), "a KMS row's levels share the basic block");
        Assert.That((k.AutoTarget.MaxDegree, k.TargetingKey), Is.EqualTo((60f, k.TargetingKeyOf(k.AutoTarget))));
        Assert.That(new SkillLevelData().AutoTarget, Is.SameAs(SkillAutoTargeting.None));
    }

    [Test]
    public void TheGms2OriginIsTheChangeBlocksOriginBeforeTheCombos()
    {
        // GMS2 10900062: combo comboOriginSkill 10900161, changeSkill originSkillID 10900061 (the KMS row's originID); a level
        // without an origin does not clear the one an earlier level named (GMS2 11000262 names it in levels 1-7 only)
        var e = XElement.Parse("<skill id=\"20\"><basic/><level value=\"1\"><combo comboOriginSkill=\"31\"/><changeSkill originSkillID=\"30\"/></level>"
            + "<level value=\"2\"><combo comboOriginSkill=\"0\"/><changeSkill originSkillID=\"0\"/></level></skill>");
        Assert.That(SkillData.Load(e, Levels, gms2Row: true).OriginId, Is.EqualTo(30u));
        e = XElement.Parse("<skill id=\"21\"><basic/><level value=\"1\"><combo/><changeSkill/></level></skill>");
        Assert.That(SkillData.Load(e, Levels, gms2Row: true).OriginId, Is.EqualTo(21u), "no origin: the id");
    }

    [Test]
    public void TheRemoteCastsChargingFlagIsThePlayedLevels()
    {
        // RemoteLayer.PlayCast: the motion row of the cast's level, its chargingSkill (CStateManager::FUN_1417db550)
        var rows = new Ms2.Formats.World.SkillTable();
        rows.Add(5, XElement.Parse(Gms2Row.Replace("<combo ", "<motion sequenceName=\"Attack_01_A\"/><combo ")));
        rows.Add(8, XElement.Parse(KmsRow));
        Assert.That((rows.ChargingSkill(5, 1), rows.ChargingSkill(5, 2), rows.ChargingSkill(5, 3)), Is.EqualTo((false, true, true)),
            "level 3 plays level 2's row");
        Assert.That((rows.ChargingSkill(8, 1), rows.ChargingSkill(8, 2)), Is.EqualTo((true, true)), "the KMS basic block, whatever the level");
        Assert.That(rows.ChargingSkill(99, 1), Is.False);
    }

    /// <summary>The basic attack 1 of the one-handed sword (200001): each press while the last one runs turns into the running
    /// level's output skill, so the held attack goes 200001, 200002, 200003 and back to 200001 on both data sets.</summary>
    [DataCase("MS2_GMS2_DATA")]
    [DataCase("MS2_DATA")]
    [GameData]
    public void TheSwordBasicAttackCyclesThroughItsCombo(string env)
    {
        using var packs = new PackSet(DataSets.Dir());
        var t = GameTables.Shared(packs, "en").Skills;
        var w = new SlotWorld { Tables = t };
        uint running = 200001;
        foreach (uint expected in new uint[] { 200002, 200003, 200001 })
        {
            var lv = t.Skills.GetSkillLevelData(running, 1);
            Assert.That(lv, Is.Not.Null, $"{running}");
            w.RunningLevel = () => lv;
            Assert.That(w.OutputSkill(200001), Is.EqualTo(expected), $"a press of 200001 while {running} runs");
            Assert.That(SkillFollow.IsOutputSkill(lv, expected), Is.True);
            running = expected;
        }
        w.RunningLevel = () => null;
        Assert.That(w.OutputSkill(200001), Is.EqualTo(200001u), "no running cast: the press itself");
        Assert.That(t.GetSkillData(200002).OriginId, Is.EqualTo(200001u));
        Assert.That(t.GetSkillData(200003).GetLevelData(1).Combo.ComboSkill, Is.True);
        // the other players' casts read the same block
        var rows = Ms2.Formats.World.SkillTable.For(packs);
        Assert.That(rows.ChargingSkill(200001, 1), Is.False);
        Assert.That((rows.ChargingSkill(10500101, 1), rows.ChargingSkill(10500102, 1)), Is.EqualTo((true, true)),
            "the Wizard's charging skill (Unk_SkillBlockA4 chargingSkill)");
    }

    /// <summary>
    /// Whole list: every level of every skill file reads the combo and changeSkill blocks the file holds for it (basic when it
    /// has them, else the level's), into the record's level data (SkillDataTable) and the other players' cast rows (SkillTable).
    /// The counts are the report's census.
    /// </summary>
    [DataCase("MS2_GMS2_DATA")]
    [DataCase("MS2_DATA")]
    [GameData]
    public void EveryLevelReadsTheBlocksItsFileHolds(string env)
    {
        using var packs = new PackSet(DataSets.Dir());
        var t = GameTables.Shared(packs, "en").Skills.Skills;
        var rows = Ms2.Formats.World.SkillTable.For(packs);
        var elements = new Dictionary<uint, XElement>();
        foreach (var entry in GameTables.SkillFiles(packs))
        {
            var doc = XDocument.Parse(PerSkillFile.Wrap(entry, Ms2.Formats.Text.PackXml.Text(packs.Read("Xml", entry))));
            foreach (var e in doc.Root!.Elements("skill")) elements[(uint)Xml.Atoi((string)e.Attribute("id"))] = e;   // a later row replaces
        }
        int skills = 0, levels = 0, basicCombo = 0, levelCombo = 0, basicChange = 0, levelChange = 0, readBefore = 0, readAfter = 0,
            changeBefore = 0, changeAfter = 0, origins = 0, targeted = 0, pushed = 0;
        var bad = new List<string>();
        foreach (var (id, e) in elements)
        {
            var s = t.GetSkillData(id);
            if (s == null) continue;
            skills++;
            var basic = e.Element("basic");
            if (basic?.Element("combo") is { } bc && Busy(bc)) basicCombo++;
            if (basic?.Element("changeSkill") is { } bh && Ids(bh)) basicChange++;
            if (Busy(s.Combo)) readBefore++;
            if (s.Change.ChangeSkillId.Count != 0) changeBefore++;
            if (s.OriginIdRaw == 0 && s.Gms2OriginSkill != 0) origins++;
            bool lc = false, lh = false, ra = false, ca = false;
            foreach (var l in Ms2.Ui.FeatureElements.Collect(packs, e, "level", "value"))
            {
                var lv = s.GetLevelData(Xml.Int(l, "value"));
                if (lv == null) continue;
                levels++;
                if (basic?.Element("combo") == null && l.Element("combo") is { } c && Busy(c)) lc = true;
                if (basic?.Element("changeSkill") == null && l.Element("changeSkill") is { } h && Ids(h)) lh = true;
                ra |= Busy(lv.Combo);
                ca |= lv.Change.ChangeSkillId.Count != 0;
                var file = Ms2.Formats.World.SkillTable.BlockParent(e, l, "combo")?.Element("combo") ?? new XElement("combo");
                var want = (Xml.UInt(file, "inputSkill"), Xml.UInt(file, "outputSkill"), Xml.Bool(file, "comboSkill"),
                    Xml.Bool(file, "chargingSkill"), Xml.Bool(file, "disableChargingAttackSkipFrame"));
                var got = (lv.Combo.InputSkill, lv.Combo.OutputSkill, lv.Combo.ComboSkill, lv.Combo.ChargingSkill, lv.Combo.DisableChargingAttackSkipFrame);
                if (want != got) bad.Add($"{id} level {lv.Level} combo: file {want}, read {got}");
                var changeFile = Ms2.Formats.World.SkillTable.BlockParent(e, l, "changeSkill");
                var wantChange = SkillChange.Load(changeFile ?? new XElement("none"));
                if (!wantChange.ChangeSkillId.SequenceEqual(lv.Change.ChangeSkillId) || !wantChange.CheckEffectId.SequenceEqual(lv.Change.CheckEffectId)
                    || !wantChange.CheckEffectLevel.SequenceEqual(lv.Change.CheckEffectLevel) || wantChange.AutoChange != lv.Change.AutoChange
                    || !wantChange.ChangeSkillLevel.SequenceEqual(lv.Change.ChangeSkillLevel))
                    bad.Add($"{id} level {lv.Level} changeSkill: file [{string.Join(",", wantChange.ChangeSkillId)}] auto {wantChange.AutoChange}, "
                        + $"read [{string.Join(",", lv.Change.ChangeSkillId)}] auto {lv.Change.AutoChange}");
                var targetFile = Ms2.Formats.World.SkillTable.BlockParent(e, l, "autoTargeting")?.Element("autoTargeting") ?? new XElement("autoTargeting");
                // an absent block or max degree is the ctor's 210 (skillleveldata.cpp:532-538)
                float wantDegree = targetFile.Attribute("autoTargetingMaxDegree") != null ? Xml.Float(targetFile, "autoTargetingMaxDegree") : 210f;
                var wantTarget = (wantDegree, Xml.Float(targetFile, "autoTargetingMaxDistance"),
                    Xml.Float(targetFile, "autoTargetingMaxHeight"), Xml.Int(targetFile, "autoTargetUseMove"));
                var gotTarget = (lv.AutoTarget.MaxDegree, lv.AutoTarget.MaxDistance, lv.AutoTarget.MaxHeight, lv.AutoTarget.UseMove);
                if (wantTarget != gotTarget) bad.Add($"{id} level {lv.Level} autoTargeting: file {wantTarget}, read {gotTarget}");
                if (targetFile.Parent != null) targeted++;
                // the push block a kill reads (CNpc::MakeDeadPhysXActor, the record's level's m_block170)
                var pushFile = Ms2.Formats.World.SkillTable.BlockParent(e, l, "push")?.Element("push");
                var wantPush = pushFile == null ? default : new SkillPush(Xml.Float(pushFile, "up"), Xml.Float(pushFile, "back"));
                if (wantPush != lv.Push) bad.Add($"{id} level {lv.Level} push: file {wantPush}, read {lv.Push}");
                if (pushFile != null) pushed++;
                if (rows.Levels((int)id).Any(r => r.Level == lv.Level && r.Motions.Count != 0) && rows.ChargingSkill((int)id, lv.Level) != lv.Combo.ChargingSkill)
                    bad.Add($"{id} level {lv.Level}: the cast rows' chargingSkill {rows.ChargingSkill((int)id, lv.Level)}, the level's {lv.Combo.ChargingSkill}");
            }
            if (lc) levelCombo++;
            if (lh) levelChange++;
            if (ra) readAfter++;
            if (ca) changeAfter++;
        }
        TestContext.Progress.WriteLine($"{env}: {skills} skills, {levels} levels; a busy combo block: basic {basicCombo}, level {levelCombo}; "
            + $"read per skill (before) {readBefore}, by some level (now) {readAfter}; a changeSkill list: basic {basicChange}, level {levelChange}; "
            + $"read per skill (before) {changeBefore}, by some level (now) {changeAfter}; an origin from the levels {origins}; "
            + $"levels with an autoTargeting block {targeted}, with a push block {pushed}");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(20)));
        Assert.That(readAfter, Is.EqualTo(basicCombo + levelCombo), "every busy block is read");
        Assert.That(changeAfter, Is.EqualTo(basicChange + levelChange));
        Assert.That(readAfter, Is.GreaterThan(100));
        Assert.That(targeted, Is.GreaterThan(1000), "the autoTargeting blocks are read (basic on KMS, per level on GMS2)");
        Assert.That(pushed, Is.GreaterThan(500), "the push blocks are read (basic on KMS, per level on GMS2)");
    }

    static bool Busy(XElement c) => Xml.UInt(c, "inputSkill") != 0 || Xml.UInt(c, "outputSkill") != 0 || Xml.Bool(c, "comboSkill")
        || Xml.Bool(c, "chargingSkill") || Xml.Bool(c, "disableChargingAttackSkipFrame");
    static bool Busy(SkillCombo c) => c.InputSkill != 0 || c.OutputSkill != 0 || c.ComboSkill || c.ChargingSkill || c.DisableChargingAttackSkipFrame;
    static bool Ids(XElement h) => SkillChange.Load(new XElement("p", new XElement(h))).ChangeSkillId.Count != 0;

    /// <summary>GMS2 skills whose levels hold different blocks keep each level's: 11000028 has no combo output in levels 1-3 and
    /// turns 11000026 into 11000029 from level 4; 10200252 swaps by its levels' blocks. Companion on KMS, where every level shares the basic block: <see cref="AKmsSkillsLevelsShareTheBasicBlock"/>.</summary>
    [Test]
    [GameData("gms2")]
    public void Gms2LevelsThatDifferKeepTheirOwnBlocks()
    {
        using var packs = new PackSet(DataSets.Dir());
        var t = GameTables.Shared(packs, "en").Skills.Skills;
        var s = t.GetSkillData(11000028);
        Assert.That(s.GetLevelData(1).Combo.Output(11000026), Is.EqualTo(11000026u));
        Assert.That(s.GetLevelData(4).Combo.Output(11000026), Is.EqualTo(11000029u));
        Assert.That(s.OriginId, Is.EqualTo(11000026u));
        // the swap of 10300191 at level 5 lands on 10300198 level 1 (its only level); the autoTargeting of 10200171 per level
        var w = new SlotWorld { Tables = GameTables.Shared(packs, "en").Skills, HasEffect = (_, _, _, _) => true };
        uint id = 10300191;
        ushort level = 5;
        Assert.That(SkillCast.ChangeSkill(w, ref id, ref level), Is.True);
        Assert.That((id, level), Is.EqualTo((10300198u, (ushort)1)));
        Assert.That(t.GetSkillLevelData(id, level), Is.Not.Null);
        var at = t.GetSkillData(10200171);
        Assert.That((at.GetLevelData(1).AutoTarget.MaxDegree, at.GetLevelData(1).AutoTarget.MaxDistance, at.GetLevelData(1).AutoTarget.UseMove,
            at.GetLevelData(2).AutoTarget.UseMove), Is.EqualTo((90f, 600f, 0, 1)));
        var swap = t.GetSkillData(10200252);
        Assert.That(swap.Change.ChangeSkillId, Is.Empty, "no basic block");
        foreach (var lv in swap.Levels)
            Assert.That((string.Join(",", lv.Change.ChangeSkillId), string.Join(",", lv.Change.CheckEffectId)),
                Is.EqualTo(("10200257,10200255", "10200032,10200221")), $"level {lv.Level}");
    }

    /// <summary>The KMS companion of <see cref="Gms2LevelsThatDifferKeepTheirOwnBlocks"/>: one block per skill.</summary>
    [Test]
    [GameData("kms")]
    public void AKmsSkillsLevelsShareTheBasicBlock()
    {
        // the KMS skill table's form (one block per skill): GMS2 data is the per-level form, which the test above covers, so a run
        // whose MS2_DATA is GMS2 data takes MS2_KMS_DATA or is inconclusive
        using var packs = new PackSet(RcGap.KmsData());
        var t = GameTables.Shared(packs, "en").Skills.Skills;
        foreach (uint id in new uint[] { 200001, 10200252, 10500101 })
        {
            var s = t.GetSkillData(id);
            Assert.That(s, Is.Not.Null, $"{id}");
            Assert.That(s.Levels.All(l => ReferenceEquals(l.Combo, s.Combo) && ReferenceEquals(l.Change, s.Change)), Is.True, $"{id}");
        }
    }
}
