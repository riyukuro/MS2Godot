using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// PCBase::vfunc_103 @0x1416738c0 (pcbase.cpp:2703): the record the combo output reads (SlotWorld.RunningLevel) is the kept
/// list's tail unless CSkillRecord::FUN_141759e40 (skillrecord.cpp:315) says it is done: its m_bEnd (the skill state left
/// with it, stateskill.cpp:515-516) or its motion plus m_nAttack (set at the motion's end, :2895, cleared by a queued
/// cooling press, mypc.cpp:1165) at the level's motion count.
/// </summary>
public sealed class CastRunningRecordTests
{
    static SkillLevelData TwoMotions() => new()
    {
        Combo = new SkillCombo { InputSkill = 200001, OutputSkill = 200002 },
        Motions = { new SkillMotionData { SequenceName = "Attack_01_A" }, new SkillMotionData { SequenceName = "Attack_01_B" } },
    };

    static CastRecord Record(SkillLevelData lv, byte motion) => new() { Level = lv, Motion = motion, CastId = 7, HasSequence = true };

    [Test]
    public void TheRunningRecordIsTheKeptTailUntilItsLastMotionIsDoneOrItsStateEnds()
    {
        var lv = TwoMotions();
        var kept = new KeptCastRecords();
        var w = new SlotWorld { RunningLevel = () => kept.Running()?.Level };
        Assert.That(kept.Running(), Is.Null, "nothing kept");

        var first = Record(lv, 0);
        kept.Keep(first);
        Assert.That(kept.Running(), Is.SameAs(first));
        first.MotionDone = true;   // the first motion's end step: 0 + 1 is below 2 motions
        Assert.That(kept.Running(), Is.SameAs(first), "a motion before the last is not done by its end step");

        var second = Record(lv, 1);
        kept.Keep(second);
        Assert.That(w.OutputSkill(200001), Is.EqualTo(200002u), "the last motion runs: the combo output");
        second.MotionDone = true;  // the last motion's end step, the body holding its last frame
        Assert.That(kept.Running(), Is.Null, "the last motion's end step makes the record done");
        Assert.That(w.OutputSkill(200001), Is.EqualTo(200001u), "no combo output in the end hold");
        second.MotionDone = false; // a cooling press queued behind it (mypc.cpp:1165)
        Assert.That(kept.Running(), Is.SameAs(second), "the queue takes the record back");
        second.Ended = true;       // the skill state left
        Assert.That(kept.Running(), Is.Null, "the record stays kept but is done once its state ends");
        Assert.That(kept.Count, Is.EqualTo(2));
    }

    [Test]
    public void ARecordPastItsMotionsOrWithoutALevelIsDone()
    {
        var lv = TwoMotions();
        Assert.That(Record(lv, 1).Done(), Is.False);
        Assert.That(Record(lv, 2).Done(), Is.True);
        Assert.That(new CastRecord().Done(), Is.True);
    }
}
