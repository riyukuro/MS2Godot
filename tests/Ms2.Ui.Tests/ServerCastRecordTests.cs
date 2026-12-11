using System.Numerics;
using System.Xml.Linq;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// <see cref="SkillCast.FromServer"/>: the record OnSkillUse / OnSkillSync make of a server cast (CSkillRecord::Init of the
/// packet's request, scenestategame.cpp:3322-3339, 3384-3391), which the own skill state then runs as its own cast's.
/// </summary>
public class ServerCastRecordTests
{
    static List<XElement> Levels(XElement e, string name, string attr) => e.Elements(name).ToList();
    static SkillDataTable Table() => new(() => new[] { XDocument.Parse("<ms2><skill id=\"100\"><basic mainType=\"1\"/>"
        + "<level value=\"2\"><motion sequenceName=\"Attack_01_A\"><attack point=\"Hit\"/></motion></level></skill></ms2>") }, Levels);

    [Test]
    public void AServerCastsRecordTakesThePacketsCastAndItsSpeedInTheTargetDistance()
    {
        var skill = Table().GetSkillData(100);
        var r = SkillCast.FromServer(skill, 2, 77, 0, new Vector3(1, 2, 3), new Vector3(0, -1, 0), 90f, 1.5f, 1234);
        Assert.That(r, Is.Not.Null);
        Assert.That((r.Skill.Id, r.Level.Level, r.CastId, r.Motion), Is.EqualTo((100u, (ushort)2, 77L, (byte)0)));
        Assert.That((r.Position, r.Direction, r.Rotation), Is.EqualTo((new Vector3(1, 2, 3), new Vector3(0, -1, 0), new Vector3(0, 0, 90))));
        Assert.That((r.Tick, r.SendTick, r.TargetDistance, r.HasSequence, r.Flag, r.Key), Is.EqualTo((1234, 1234, 1.5f, true, false, 0)));
        Assert.That(SkillCast.FromServer(skill, 3, 77, 0, default, default, 0, 1, 0), Is.Null, "no such level: Init fails");
        Assert.That(SkillCast.FromServer(null, 2, 77, 0, default, default, 0, 1, 0), Is.Null, "no such skill");
    }
}

/// <summary>
/// Every skill level of each data set as a server cast's record at motion 0: the record is made, and a level with a sequence
/// whose first attack has a point now fires its attacks from the own skill state (before, a server cast had no record and
/// fired none).
/// </summary>
[DataFixture]
public class ServerCastRecordDataTests
{
    [Test, GameData]
    public void EverySkillLevelMakesAServerCastRecord()
    {
        var table = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en").Skills.Skills;
        int levels = 0, missing = 0, sequence = 0, attacks = 0;
        foreach (var s in table.Values)
            foreach (var lv in s.Levels)
            {
                levels++;
                var r = SkillCast.FromServer(s, (short)lv.Level, 1, 0, default, default, 0, 1f, 0);
                if (r == null || r.Level != lv) { missing++; continue; }
                if (!lv.HasSequenceName) continue;
                sequence++;
                if (SkillAttackFire.AttacksAtPoint(r, 0) > 0) attacks++;
            }
        TestContext.WriteLine($"{DataSets.Dir()}: {levels} skill levels, {missing} without a record, {sequence} with a sequence, {attacks} of them fire attacks at their first point");
        Assert.That(missing, Is.EqualTo(0));
        Assert.That(levels, Is.GreaterThan(10000));
        Assert.That(attacks, Is.GreaterThan(1000));
    }
}
