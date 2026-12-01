using Ms2.Quest;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>The own pc's state test of the talk start (UITalkManager::FUN_141b1fcf0, uitalkcinematic.cpp:1411-1415).</summary>
public class TalkGateTests
{
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(0xb)]
    [TestCase(0xf)]
    [TestCase(0x21)]
    public void IdleWalkEmotionAndRideStartATalk(int state) => Assert.That(TalkGate.StateAllows(state), Is.True);

    [Test]
    public void EveryOtherStateRefusesIt()
    {
        var allowed = new[] { 1, 2, 0xb, 0xf, 0x21 };
        for (int s = 0; s < 0x80; s++)
            Assert.That(TalkGate.StateAllows(s), Is.EqualTo(System.Array.IndexOf(allowed, s) >= 0), $"state {s:x}");
    }

    [Test]
    public void JumpHoldAndSkillAreRefused()
    {
        Assert.That(TalkGate.StateAllows(6), Is.False);      // jump
        Assert.That(TalkGate.StateAllows(0x20), Is.False);   // hold
        Assert.That(TalkGate.StateAllows(0x10), Is.False);   // skill
    }

    [Test]
    public void WithoutALocalPlayerTheGateDoesNotApply() => Assert.That(TalkGate.StateAllows(-1), Is.True);
}
