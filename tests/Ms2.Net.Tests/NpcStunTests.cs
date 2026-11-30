using System.Linq;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// StateStun on an npc and the npc sync block's two stun tests (CNpc::ApplySyncBlock @0x1410918e0,
/// unit_14108e1e0_npcactorandvibrate.cpp:953 and :1025): <see cref="NpcStates"/> and <see cref="StunState"/>.
/// </summary>
public class NpcStunTests
{
    static readonly byte[] States = Enumerable.Range(0, 0x40).Select(i => (byte)i).Where(NpcStates.Registered).ToArray();

    [Test]
    public void StunnedNpcTakesOnlyTheFourBranchStates()
    {
        // :1025: "nState == 0x12 || FUN_1409709b0() != 0" returns before the change, after the spawn, talk, summon portal and
        // hit branches; not stunned, the test is the plain one
        foreach (byte s in States)
        {
            Assert.That(NpcStates.BlockEnters(s, false), Is.EqualTo(NpcStates.BlockEnters(s)), $"state 0x{s:x} not stunned");
            bool expected = s is 0x11 or 0x16 or 0x38 or 0xd;
            Assert.That(NpcStates.BlockEnters(s, true), Is.EqualTo(expected), $"state 0x{s:x} stunned");
        }
        Assert.That(NpcStates.BlockEnters(0x12, false), Is.False);
    }

    [Test]
    public void StunnedNpcPlaysNoBlockSequence()
    {
        // :953: "FUN_1409709b0() == 0 && nState != 0x11" before FUN_141092d40 and PlayAnimation
        foreach (byte s in States)
        {
            Assert.That(NpcStates.BlockPlays(s, true), Is.False, $"state 0x{s:x} stunned");
            Assert.That(NpcStates.BlockPlays(s, false), Is.EqualTo(s != 0x11), $"state 0x{s:x}");
        }
    }

    [Test]
    public void NpcBuffEntryPlaysThePlainSetUntilTheListLetsGo()
    {
        // an npc's stun of 2 takes the plain set (additionalcli_2.cpp:806-815, no PC): Stun_A (statestun.cpp:85-87, 107-110);
        // a running StateStun only takes the sub (State::vfunc_25); its frame waits while stunned, then 0x40 leaves (:131-137)
        int sub = StunState.BuffSub(2, false, false);
        Assert.That(sub, Is.EqualTo(StunState.SubPlain));
        var s = new StunState { Rand = () => 0 };
        Assert.That(s.BuffEnter(false, 2, sub, ""), Is.True);
        Assert.That((s.Played, s.Plays, s.Kind, s.Loops), Is.EqualTo(("Stun_A", 1, 2, false)));
        Assert.That(s.BuffEnter(true, 2, sub, ""), Is.False);
        Assert.That(s.Plays, Is.EqualTo(1), "the running state plays nothing again");
        Assert.That(s.Frame(true), Is.False);
        Assert.That(s.SequenceEnd(""), Is.False, "0x40's sequence end does nothing");
        Assert.That(s.Frame(false), Is.True, "the list let go: StateIdleNPC");
    }

    [Test]
    public void PcBuffEntryLiesDownLiesAndStandsUp()
    {
        // a PC's stun of 2: 0x3d (Down), its end 0x3e (Down_Idle, :172-187), the list lets go: 0x3f (Stnd_Up, :143-156), its end
        // StateIdle (:167-170); rand() % 2 != 0 takes set A (:93-96); kind 6 lies on the C phases (FUN_1417f7140, :212-240)
        var s = new StunState { Rand = () => 1 };
        Assert.That(s.BuffEnter(false, 2, StunState.BuffSub(2, true, false), ""), Is.True);
        Assert.That(s.Played, Is.EqualTo("Down_A"));
        Assert.That(s.SequenceEnd(""), Is.False);
        Assert.That((s.Sub, s.Played), Is.EqualTo((StunState.SubLie, "Down_Idle_A")));
        Assert.That(s.Frame(false), Is.False);
        Assert.That((s.Sub, s.Played), Is.EqualTo((StunState.SubStandUp, "Stnd_Up_A")));
        Assert.That(s.SequenceEnd(""), Is.True);
        var c = new StunState { Rand = () => 0 };
        c.BuffEnter(false, 6, StunState.BuffSub(6, true, false), "");
        Assert.That(c.Played, Is.EqualTo("Down_C"));
    }

    [Test]
    public void SetSequencesAreTheThreeTables()
    {
        // statestun.cpp:56-58; the buff's own stun animation (sub 0x46) is not one of them
        foreach (var n in StunState.SetA.Concat(StunState.SetB).Concat(StunState.SetPlain))
            Assert.That(StunState.IsSetSequence(n), Is.True, n);
        Assert.That(StunState.IsSetSequence("stun_a"), Is.True);
        Assert.That(StunState.IsSetSequence("Idle_A"), Is.False);
        Assert.That(StunState.IsSetSequence(null), Is.False);
    }
}
