using System.Numerics;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The talk branch of CNpc::ApplySyncBlock and PCBase::LookAtPoint's yaw (NpcTalkFacing).</summary>
public class NpcTalkFacingTests
{
    const byte Talk = NpcTalkFacing.TalkState;

    [Test]
    public void ATalkBlockOnATalkingNpcLooksAtThePlayerOnlyWithTheFlag()
    {
        Assert.That(NpcTalkFacing.OnBlock(Talk, Talk, NpcTalkFacing.Talking, true, true), Is.EqualTo(NpcTalkFacing.Step.LookAtPlayer));
        Assert.That(NpcTalkFacing.OnBlock(Talk, Talk, NpcTalkFacing.Talking, true, false), Is.EqualTo(NpcTalkFacing.Step.Keep));
        // phase 0x49 without a talk returns; with a talk the state is entered again (its phase becomes 0x48)
        Assert.That(NpcTalkFacing.OnBlock(Talk, Talk, NpcTalkFacing.Idle, false, true), Is.EqualTo(NpcTalkFacing.Step.Keep));
        Assert.That(NpcTalkFacing.OnBlock(Talk, Talk, NpcTalkFacing.Idle, true, true), Is.EqualTo(NpcTalkFacing.Step.Enter));
        Assert.That(NpcTalkFacing.OnBlock(Talk, Talk, NpcTalkFacing.Talking, false, true), Is.EqualTo(NpcTalkFacing.Step.Enter));
        // an npc not yet in the talk state enters it; other states are not the talk branch
        Assert.That(NpcTalkFacing.OnBlock(Talk, 0x01, 0, true, true), Is.EqualTo(NpcTalkFacing.Step.Enter));
        Assert.That(NpcTalkFacing.OnBlock(0x01, Talk, NpcTalkFacing.Talking, true, true), Is.EqualTo(NpcTalkFacing.Step.Enter));
        Assert.That(NpcTalkFacing.EnterPhase(true), Is.EqualTo(NpcTalkFacing.Talking));
        Assert.That(NpcTalkFacing.EnterPhase(false), Is.EqualTo(NpcTalkFacing.Idle));
    }

    [Test]
    public void EnteringTheTalkStatePlaysTheTalkSequenceOrIdle()
    {
        var asked = new System.Collections.Generic.List<int>();
        string Name(int a) { asked.Add(a); return a == NpcTalkFacing.TalkIdleAction ? "Talk_A" : a == NpcTalkFacing.IdleAction ? "Idle_A" : ""; }
        // with a talk open: TALK_IDLE when the body has it
        Assert.That(NpcTalkFacing.EnterSequence(true, Name, n => true), Is.EqualTo("Talk_A"));
        Assert.That(asked, Is.EqualTo(new[] { NpcTalkFacing.TalkIdleAction }));
        // a body without it, or an empty name, falls back to IDLE (each name drawn anew)
        asked.Clear();
        Assert.That(NpcTalkFacing.EnterSequence(true, Name, n => n != "Talk_A"), Is.EqualTo("Idle_A"));
        Assert.That(asked, Is.EqualTo(new[] { NpcTalkFacing.TalkIdleAction, NpcTalkFacing.IdleAction }));
        Assert.That(NpcTalkFacing.EnterSequence(true, a => a == NpcTalkFacing.IdleAction ? "Idle_A" : "", n => true), Is.EqualTo("Idle_A"));
        // without a talk: IDLE, the talk action not drawn
        asked.Clear();
        Assert.That(NpcTalkFacing.EnterSequence(false, Name, n => true), Is.EqualTo("Idle_A"));
        Assert.That(asked, Is.EqualTo(new[] { NpcTalkFacing.IdleAction }));
    }

    [Test]
    public void TheLookYawFacesTheTarget()
    {
        // the client's yaw r faces (sin r, -cos r): -y is 0, +x is 90, +y is 180, -x is 270
        var at = new Vector3(100, 200, 50);
        Assert.That(NpcTalkFacing.LookYaw(at, at + new Vector3(0, -30, 9)), Is.EqualTo(0f).Within(1e-3));
        Assert.That(NpcTalkFacing.LookYaw(at, at + new Vector3(30, 0, 0)), Is.EqualTo(90f).Within(1e-3));
        Assert.That(NpcTalkFacing.LookYaw(at, at + new Vector3(0, 30, 0)), Is.EqualTo(180f).Within(1e-3));
        Assert.That(NpcTalkFacing.LookYaw(at, at + new Vector3(-30, 0, 0)), Is.EqualTo(270f).Within(1e-3));
        Assert.That(NpcTalkFacing.LookYaw(at, at + new Vector3(30, -30, 0)), Is.EqualTo(45f).Within(1e-3));
        Assert.That(NpcTalkFacing.LookYaw(at, at with { Z = 500 }), Is.EqualTo(0f));
    }

    [Test]
    public void TheTalkSequenceRunsByItsKfCycleTypeAndNeverFallsBackToIdle()
    {
        Assert.That(NpcTalkFacing.TalkRun(0), Is.EqualTo(NpcTalkFacing.Run.Loop));
        Assert.That(NpcTalkFacing.TalkRun(1), Is.EqualTo(NpcTalkFacing.Run.BackAndForth));
        Assert.That(NpcTalkFacing.TalkRun(2), Is.EqualTo(NpcTalkFacing.Run.HoldLast));
        Assert.That(NpcTalkFacing.IsTalkSequence("Talk_A"), Is.True);
        Assert.That(NpcTalkFacing.IsTalkSequence("talk_b"), Is.True);
        Assert.That(NpcTalkFacing.IsTalkSequence("Idle_A"), Is.False);
        Assert.That(NpcTalkFacing.IsTalkSequence("Walk_A"), Is.False);
        Assert.That(NpcTalkFacing.IsTalkSequence(null), Is.False);
    }
}
