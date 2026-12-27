using System.Linq;
using Ms2.Net.Replay;
using NUnit.Framework;
using Ms2.Tests;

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
        Assert.That((s.Played, s.Plays, s.Kind, s.Force), Is.EqualTo(("Stun_A", 1, 2, false)));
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
    /// <summary>NpcLayer.StunStep's frames: the layer time, the body's clock armed by each Play that starts a sequence (Play),
    /// <see cref="StunState.Step"/>, and the buff's entry after the state frame (RemoteLayer). Returns the times of the
    /// state's exits to StateIdleNPC and of the stun's plays.</summary>
    static (List<double> Exits, List<double> Plays) NpcFrames(StunState s, ref SequenceEndClock body, ref double now, double seconds,
        Func<string, (double End, double Len, bool Loops)?> seqs, int stun, int sub, string anim)
    {
        const double Dt = 1 / 60.0;
        var exits = new List<double>(); var plays = new List<double>();
        bool inStun = true; int shown = s.Plays;
        for (int f = 1; f * Dt <= seconds + 1e-9; f++)
        {
            double from = now; now += Dt;
            if (inStun)
            {
                var step = s.Step(true, body.Thrown(from, now), anim);
                if (step == StunState.StepResult.Leaves) { inStun = false; exits.Add(f * Dt); }
            }
            if (s.BuffEnter(inStun, stun, sub, anim)) inStun = true;
            if (s.Plays != shown)
            {
                shown = s.Plays;
                // PlayNamed: a name the model lacks plays nothing; without force the one playing goes on
                if (seqs(s.Played) is { } q) { body = SequenceEndClock.Start(now, q.End, q.Len, q.Loops); plays.Add(f * Dt); }
            }
        }
        return (exits, plays);
    }

    [Test]
    public void AnNpcsLoopingStunAnimationStartsOverEachPass()
    {
        // sub 0x46 on an npc: no npc-specific branch (CNpc::vfunc_53 calls PCBase::vfunc_53, unit_14108e1e0 :2349-2352); the
        // buff's animation (a looping Idle_A here, cycle 0, "end" at 2.2) is played again with bForce at each "end" key
        var s = new StunState { Rand = () => 0 };
        var body = default(SequenceEndClock); double now = 0;
        Assert.That(s.BuffEnter(false, 99, StunState.SubOwnAnimation, "Idle_A"), Is.True);
        body = SequenceEndClock.Start(now, 2.2, 2.2, true);
        var (exits, plays) = NpcFrames(s, ref body, ref now, 5, n => n == "Idle_A" ? (2.2, 2.2, true) : null, 99, StunState.SubOwnAnimation, "Idle_A");
        Assert.That(exits, Is.Empty);
        Assert.That(plays, Has.Count.EqualTo(2));
        Assert.That(plays[0], Is.EqualTo(2.2).Within(1 / 60.0));
        Assert.That(plays[1], Is.EqualTo(4.4).Within(2 / 60.0));
        Assert.That(s.Force, Is.True);
    }

    [Test]
    public void AnNpcsSnareWithoutTheSequenceEndsAtThePlayingSequencesEnd()
    {
        // no npc model has Snare_A: PlayAnimation plays nothing (animationmanager.cpp:238-245) and the sequence playing on (an
        // idle, looping) throws its "end" key into StateStun (CStateManager::OnEndOfSequence, statemanager.cpp:510-514): 0x42
        // enters StateIdleNPC (statestun.cpp:166-171), and the buff enters it again in the same frame
        var s = new StunState { Rand = () => 0 };
        double now = 0.5;
        var body = SequenceEndClock.Start(0, 2.0, 2.0, true);   // the idle started before the stun
        Assert.That(s.BuffEnter(false, 4, StunState.SubSnare, ""), Is.True);
        Assert.That(s.Played, Is.EqualTo("Snare_A"));
        var (exits, plays) = NpcFrames(s, ref body, ref now, 4, _ => null, 4, StunState.SubSnare, "");
        Assert.That(exits, Has.Count.EqualTo(2), "the idle's ends at 2.0 and 4.0");
        Assert.That(exits[0], Is.EqualTo(1.5).Within(1 / 60.0));
        Assert.That(exits[1], Is.EqualTo(3.5).Within(2 / 60.0));
        Assert.That(plays, Is.Empty);
    }
}
