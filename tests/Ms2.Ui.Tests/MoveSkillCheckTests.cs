using System.Xml.Linq;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// StateMoveSkill::FUN_1417df6a0 (statemanager.cpp:782-803), the check every move state with a skill (swim dash, climb) runs each
/// frame: once a second the owner's EP (stat 10) under the skill level's EP ends the state, and for the own pc the skill's use check
/// (CSkillSystem::FUN_141765b80, skillslot.cpp:2200-2216) ends it too. The rider's EP comes from the stat, not the HUD gauge.
/// </summary>
[NonParallelizable]   // GameTables hooks are process-wide
public class MoveSkillCheckTests
{
    static SkillTables Skills() =>
        new(JobTable.Empty, new SkillDataTable(() => new[] { XDocument.Parse(
            "<ms2><skill id=\"800\"><basic mainType=\"1\"/><level value=\"1\"><motion sequenceName=\"Dash\"/></level></skill></ms2>") },
            (e, name, _) => e.Elements(name).ToList()));

    static SlotWorld World(long hp = 100) { var t = Skills(); return new SlotWorld { Tables = t, Jobs = new JobSystem(t), Level = 10, Field = new SlotField(), Hp = hp }; }

    [Test]
    public void TheEpIsReadOnTheSecondsTickAndTheStateEndsBelowTheLevelsEp()
    {
        var c = new MoveSkillCheck();
        c.Init();
        long ep = 19, reads = 0;
        System.Func<long> read = () => { reads++; return ep; };
        Assert.That(c.Update(0.4f, 20, read, null), Is.EqualTo(MoveSkillCheck.Result.Continue), "inside the first second");
        Assert.That(c.Update(0.4f, 20, read, null), Is.EqualTo(MoveSkillCheck.Result.Continue));
        Assert.That(reads, Is.Zero, "no read before the tick");
        Assert.That(c.Update(0.4f, 20, read, null), Is.EqualTo(MoveSkillCheck.Result.LowEp), "the tick: 19 < 20");
        Assert.That(reads, Is.EqualTo(1));
        c.Init(); ep = 20;
        Assert.That(c.Update(1f, 20, read, null), Is.EqualTo(MoveSkillCheck.Result.Continue), "20 is not under 20");
        Assert.That(c.Update(1f, 20, read, null), Is.EqualTo(MoveSkillCheck.Result.Continue), "the tick restarts");
    }

    [Test]
    public void TheOwnPcsUseCheckEndsTheStateEveryFrameAndAnotherBodyHasNone()
    {
        var c = new MoveSkillCheck();
        c.Init();
        Assert.That(c.Update(0.1f, 0, () => 99, () => false), Is.EqualTo(MoveSkillCheck.Result.OwnUseRefused), "refused on any frame, not only the tick");
        Assert.That(c.Update(0.1f, 0, () => 99, () => true), Is.EqualTo(MoveSkillCheck.Result.Continue));
        Assert.That(c.Update(0.1f, 0, () => 99, null), Is.EqualTo(MoveSkillCheck.Result.Continue), "a body that is not MyPC");
        // not the own pc (FUN_1417b8560 false, statemanager.cpp:785-786): neither the EP nor the use check runs
        Assert.That(c.Update(1f, 50, null, () => false), Is.EqualTo(MoveSkillCheck.Result.Continue), "a body that is not MyPC: no EP check");
        // the EP check comes first: a low EP is reported as that even when the use check would refuse too
        Assert.That(c.Update(1f, 50, () => 1, () => false), Is.EqualTo(MoveSkillCheck.Result.LowEp));
    }

    [Test]
    public void TheOwnUseCheckRefusesAnUnknownSkillAnUnusableOneAndPassesAUsableOne()
    {
        Assert.That(MoveSkillCheck.OwnUse(World(), 800), Is.True);
        Assert.That(MoveSkillCheck.OwnUse(World(), 801), Is.False, "no row");
        Assert.That(MoveSkillCheck.OwnUse(World(hp: 0), 800), Is.False, "the owner is dead (condition 5)");
        var noField = World(); noField.Field = null;
        Assert.That(MoveSkillCheck.OwnUse(noField, 800), Is.False, "no field (condition 0xd)");
    }
}
