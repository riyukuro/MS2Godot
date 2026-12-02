using System;
using System.Collections.Generic;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// CLiftableObject::UpdateConditions (@0x141447de0, liftableobject.cpp:356-368): Enabled is the player's check of mask A (the
/// Liftable packet's first two strings, ParseQuestMask); the quest effect runs while the flag, mask B (the last two strings)
/// and CanLift hold, and only on a lift with an entity (SetEffectEnabled @0x141447910, :242-263). The lift runs it at
/// SetState (:309) and, for every lift, when a quest changed (WorldService::UpdateLiftConditions @0x141bd3a40).
/// </summary>
public class LiftableQuestMaskTests
{
    const int Quest = 20002276;

    static LiftableUpdate List(params LiftableEntry[] e) => new(LiftableUpdate.ModeList, e);

    static (LiftableObjects l, Dictionary<int, QuestMaskTable.QuestStatus> q, List<(string, bool)> fx) Make(
        string a = null, string b = null, string c = null, string d = null, bool flag = true, int state = 0)
    {
        var q = new Dictionary<int, QuestMaskTable.QuestStatus>();
        var l = new LiftableObjects { QuestStatus = id => q.GetValueOrDefault(id) };
        var fx = new List<(string, bool)>();
        l.QuestEffectSet = (n, on) => fx.Add((n, on));
        l.AddFieldLift("lift", 1);
        l.Apply(List(new LiftableEntry("lift", true, 1, (byte)state, a, b, c, d, flag)));
        return (l, q, fx);
    }

    [Test]
    public void MaskAEnablesTheLiftWhileTheQuestIsTaken()
    {
        var (l, q, _) = Make(a: Quest.ToString(), b: "1");
        Assert.That(l.Find("lift").Enabled, Is.False, "the quest is not taken");
        q[Quest] = QuestMaskTable.QuestStatus.Active;
        l.UpdateLiftConditions();
        Assert.That(l.Find("lift").Enabled, Is.True, "a quest change reruns UpdateConditions on every lift");
        q[Quest] = QuestMaskTable.QuestStatus.Absent;
        l.UpdateLiftConditions();
        Assert.That(l.Find("lift").Enabled, Is.False);
    }

    [Test]
    public void AnEmptyMaskPassesAndTheListsEnabledByteIsOverwritten()
    {
        var l = new LiftableObjects();
        l.AddFieldLift("lift", 1);
        l.Apply(List(new LiftableEntry("lift", false, 1, 0, Flag: true)));
        Assert.That(l.Find("lift").Enabled, Is.True, "SetState ends in UpdateConditions: the empty mask A passes, whatever the packet's byte");
        Assert.That(l.Find("lift").EffectOn, Is.True, "an empty mask B passes with the flag and CanLift");
    }

    [Test]
    public void TheQuestEffectNeedsTheFlagMaskBAndCanLift()
    {
        var (l, q, fx) = Make(c: Quest.ToString(), d: "1");
        Assert.That(l.Find("lift").EffectOn, Is.False);
        q[Quest] = QuestMaskTable.QuestStatus.Active;
        l.UpdateLiftConditions();
        Assert.That(l.Find("lift").EffectOn, Is.True);
        l.UpdateLiftConditions();
        Assert.That(fx, Is.EqualTo(new[] { ("lift", true) }), "the effect is only set on a change");
        // picked up (state 1): CanLift is false
        l.Apply(new LiftableUpdate(LiftableUpdate.ModeUpdate, new[] { new LiftableEntry("lift", true, 1, 1) }));
        Assert.That(l.Find("lift").EffectOn, Is.False);
        Assert.That(fx[^1], Is.EqualTo(("lift", false)));
        // the flag off
        var (l2, q2, fx2) = Make(c: Quest.ToString(), d: "1", flag: false);
        q2[Quest] = QuestMaskTable.QuestStatus.Active;
        l2.UpdateLiftConditions();
        Assert.That((l2.Find("lift").EffectOn, fx2), Is.EqualTo((false, new List<(string, bool)>())));
    }

    [Test]
    public void AModeThreeLiftHasNoEntityAndNoEffect()
    {
        // mode 3 (WorldService::FUN_141bc5420, worldservice_1.cpp:4429-4447) makes a lift without an entity: UpdateConditions
        // does not run at creation and SetEffectEnabled needs an entity
        var q = new Dictionary<int, QuestMaskTable.QuestStatus>();
        var l = new LiftableObjects { QuestStatus = id => q.GetValueOrDefault(id) };
        var fx = new List<(string, bool)>();
        l.QuestEffectSet = (n, on) => fx.Add((n, on));
        l.Apply(new LiftableUpdate(LiftableUpdate.ModeAdd, new[] { new LiftableEntry("loose", false, 1, 0, "", "", "", "", true) }));
        Assert.That(l.Find("loose").Enabled, Is.False);
        l.UpdateLiftConditions();
        Assert.That(fx, Is.Empty);
        Assert.That(l.Find("loose").EffectOn, Is.False);
    }

    [Test]
    public void ADestroyedLiftTurnsItsQuestEffectOff()
    {
        var (l, _, fx) = Make();
        Assert.That(fx, Is.EqualTo(new[] { ("lift", true) }));
        l.Apply(new LiftableUpdate(LiftableUpdate.ModeRemove, null, "lift"));
        Assert.That(fx, Is.EqualTo(new[] { ("lift", true), ("lift", false) }));
        Assert.That(l.Find("lift"), Is.Null);
    }
}
