using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// An npc's StateRegen (0x17, statemanager.cpp:949-1056): the entry without Regen_A goes to idle, the entry with it hides the
/// npc for the object id's delay, the show comes once at the delay's end, and only a REGEN sequence's end leaves the state.
/// </summary>
public class NpcRegenStateTests
{
    [Test]
    public void ABodyWithoutRegenAGoesToIdleAtOnce()
    {
        var s = new NpcRegenState();
        Assert.That(s.Enter(1234, false, 0), Is.EqualTo(NpcRegenState.Entry.Idle));
        Assert.That(s.Active, Is.False);
        Assert.That(s.Update(10_000), Is.EqualTo(NpcRegenState.Step.None));
    }

    [Test]
    public void TheNpcIsHiddenForTheObjectIdsDelayThenShownOnce()
    {
        foreach (int id in new[] { 1, 1234, 4_000_017, int.MaxValue })
        {
            var s = new NpcRegenState();
            Assert.That(s.Enter(id, true, 5000), Is.EqualTo(NpcRegenState.Entry.Hide));
            Assert.That(s.Active, Is.True);
            Assert.That(s.ObjectId, Is.EqualTo(id));
            Assert.That(s.Delay, Is.EqualTo(NpcSpawnState.DelayMs(id)).And.InRange(100, 399));
            Assert.That(s.Update(5000 + s.Delay - 1), Is.EqualTo(NpcRegenState.Step.None), "the timer runs");
            Assert.That(s.Started, Is.False);
            Assert.That(s.Update(5000 + s.Delay), Is.EqualTo(NpcRegenState.Step.Show));
            Assert.That(s.Started, Is.True);
            Assert.That(s.Update(5000 + s.Delay + 16), Is.EqualTo(NpcRegenState.Step.None), "m_nStarted: once");
            Assert.That(s.Active, Is.True, "the state stays until a REGEN sequence ends or another state comes");
            // a new entry starts again
            s.Leave();
            Assert.That(s.Active, Is.False);
            s.Enter(id, true, 9000);
            Assert.That(s.Started, Is.False);
            Assert.That(s.Update(9000 + s.Delay), Is.EqualTo(NpcRegenState.Step.Show));
        }
    }

    [Test]
    public void OnlyARegenSequencesEndLeavesTheState()
    {
        var names = new[] { "Regen_A", "Regen_B" };
        Assert.That(NpcRegenState.EndsState("Regen_A", names), Is.True);
        Assert.That(NpcRegenState.EndsState("regen_b", names), Is.True);
        Assert.That(NpcRegenState.EndsState("Idle_A", names), Is.False);
        Assert.That(NpcRegenState.EndsState(null, names), Is.False);
        Assert.That(NpcRegenState.EndsState("Regen_A", Array.Empty<string>()), Is.False);
        Assert.That(NpcRegenState.State, Is.EqualTo(0x17));
        Assert.That(NpcRegenState.HideReason, Is.EqualTo(9));
        Assert.That(NpcRegenState.LineKind, Is.EqualTo(2));
    }
}
