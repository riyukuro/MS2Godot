using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// <see cref="NpcCastLoop"/>: an npc's StateSkill repeats (FUN_1417f0940, stateskill.cpp:2226-2238), its "loopstart" /
/// "loopend" keys (TextKeyEvent :844-944) and the sequence end held while a repeat is left (EndOfSequence :1056-1060).
/// </summary>
public class NpcCastLoopTests
{
    const double Dt = 1.0 / 60;

    /// <summary>Runs the loop from 0 at 60 frames a second: the clock time the sequence passes <paramref name="endKey"/> with no
    /// repeat left, and the rounds it played.</summary>
    static (double end, int rounds) Run(NpcCastLoop loop, float speed, float endKey)
    {
        int rounds = 0;
        double seqStart = 0;
        for (double now = Dt; now < 60; now += Dt)
        {
            float to = loop.Step(now, (uint)(long)(now * 1000));
            if (to >= 0) { rounds++; seqStart = now - to / speed; continue; }
            if ((now - seqStart) * speed >= endKey && !loop.HoldsEnd) return (now, rounds);
        }
        return (-1, rounds);
    }

    [Test] public void TheLoopCountPlaysTheLoopThatManyTimesMore()
    {
        var l = new NpcCastLoop();
        l.Begin(2, false, 0, 0f, 1f, 0.2f, 0.6f);
        Assert.That(l.HoldsEnd, Is.True);
        var (end, rounds) = Run(l, 1f, 1f);
        Assert.That(rounds, Is.EqualTo(2));
        Assert.That(end, Is.EqualTo(1.0 + 2 * 0.4).Within(3 * Dt), "the end key after two more passes of the loop");
        Assert.That(l.HoldsEnd, Is.False);
    }

    [Test] public void TheSpeedScalesTheLoop()
    {
        var l = new NpcCastLoop();
        l.Begin(1, false, 0, 0f, 2f, 0.2f, 0.6f);
        var (end, rounds) = Run(l, 2f, 1f);
        Assert.That(rounds, Is.EqualTo(1));
        Assert.That(end, Is.EqualTo((1.0 + 0.4) / 2).Within(3 * Dt));
    }

    [Test] public void ANextRoundTakesTheSpeedOfThatTime()
    {
        // stateskill.cpp:902: the loopend branch reads GetMotionSpeedScale again; the attack speed doubled since the entry
        var l = new NpcCastLoop();
        l.Begin(1, false, 0, 0f, 1f, 0.2f, 0.6f);
        float to = -1f; double now = 0;
        while (to < 0f && now < 2) { now += Dt; to = l.Step(now, (uint)(long)(now * 1000), 2f); }
        Assert.That(to, Is.GreaterThanOrEqualTo(0.2f), "the next round");
        Assert.That(l.Speed, Is.EqualTo(2f), "the new round plays at the speed read at its loopend");
        Assert.That(l.Loop.LoopMs, Is.InRange(199u, 200u), "the loop's length at the new speed");
        // no repeat left: the speed stays
        double t2 = now;
        while (now < t2 + 1) { now += Dt; l.Step(now, (uint)(long)(now * 1000), 4f); }
        Assert.That(l.Speed, Is.EqualTo(2f), "a loopend without a repeat changes nothing");
    }

    [Test] public void AChargingSkillLoopsTwentyTimesMoreForAnNpc()
    {
        var l = new NpcCastLoop();
        l.Begin(0, true, 0, 0f, 1f, 0.2f, 0.6f);
        Assert.That(l.Loop.Repeat, Is.EqualTo(0x14));
        Assert.That(Run(l, 1f, 1f).rounds, Is.EqualTo(0x14));
    }

    [Test] public void NoLoopCountPlaysTheLoopOnce()
    {
        var l = new NpcCastLoop();
        l.Begin(0, false, 0, 0f, 1f, 0.2f, 0.6f);
        Assert.That(l.HoldsEnd, Is.False);
        var (end, rounds) = Run(l, 1f, 1f);
        Assert.That(rounds, Is.Zero);
        Assert.That(end, Is.EqualTo(1.0).Within(Dt));
    }

    [Test] public void ASequenceWithoutTheKeysHoldsTheEndWhileARepeatIsLeft()
    {
        var l = new NpcCastLoop();
        l.Begin(3, false, 0, 0f, 1f, -1f, -1f);
        Assert.That(Run(l, 1f, 1f).end, Is.EqualTo(-1), "the repeats are never used");
        l.Begin(3, false);
        Assert.That(l.HoldsEnd, Is.True, "a cast whose sequence did not play keeps its repeats");
    }

    [Test] public void ALateLoopEndStartsTheNextRoundThatFarIn()
    {
        var l = new NpcCastLoop();
        l.Begin(1, false, 0, 0f, 1f, 0.2f, 0.6f);
        Assert.That(l.Step(0.21, 210), Is.EqualTo(-1f), "loopstart");
        Assert.That(l.Loop.InLoop, Is.True);
        float to = l.Step(0.64, 640);
        // the loop is 400 ms (399 or 400 by the float sum, truncated); the loopend came 430 ms after the loopstart's tick:
        // that much late, less 16
        Assert.That(l.Loop.LoopMs, Is.InRange(399u, 400u));
        Assert.That(to, Is.EqualTo(0.2f + (430 - l.Loop.LoopMs - 16) * 0.001f).Within(1e-5));
        Assert.That(l.HoldsEnd, Is.False);
    }

    [Test] public void APlayThatWentOnDoesNotThrowTheKeysItPassed()
    {
        var l = new NpcCastLoop();
        l.Begin(1, false, 10, 0.3f, 1f, 0.2f, 0.6f);
        l.Step(10.1, 10100);
        Assert.That(l.Loop.InLoop, Is.False, "loopstart was before the position the play went on from");
    }

    [Test] public void KeyTimesByName()
    {
        var keys = new List<(double, string)> { (0, "start"), (0.2, "loopstart"), (0.6, "loopend"), (1, "end") };
        Assert.That(NpcCastLoop.KeyTime(keys, NpcCastLoop.LoopStartKey), Is.EqualTo(0.2f).Within(1e-6));
        Assert.That(NpcCastLoop.KeyTime(keys, NpcCastLoop.LoopEndKey), Is.EqualTo(0.6f).Within(1e-6));
        Assert.That(NpcCastLoop.KeyTime(keys, "charging_attack"), Is.EqualTo(-1f));
    }

    /// <summary>The effects a walk hands out, in order ("tag:key", "loop:start", "loop:end", "keep:1", "keep:2").</summary>
    sealed class Rec : NpcCastLoop.IKeys
    {
        public readonly List<string> Got = new();
        public void TagEffect(int owner, string key) => Got.Add($"{owner} tag:{key}");
        public void LoopEffect(int owner, bool start) => Got.Add($"{owner} loop:{(start ? "start" : "end")}");
        public void LoopKeep(int owner, int key) => Got.Add($"{owner} keep:{key}");
    }

    static readonly List<(double time, string text)> Seq = new()
    {
        (0.1, "fx_a"), (0.2, "loopstart"), (0.25, "startLoopKeepEffect"), (0.3, "fx_b"), (0.35, "endLoopKeepEffect"),
        (0.4, "loopend"), (0.5, "fx_c"), (0.6, "end"),
    };
    static readonly Dictionary<string, string> Tags = new(StringComparer.Ordinal) { ["fx_a"] = "a.xml", ["fx_b"] = "b.xml", ["fx_c"] = "c.xml" };

    static List<string> Walk(int loopCount, float position, double duration, float speed = 1f)
    {
        var rec = new Rec();
        var l = new NpcCastLoop();
        l.Begin(loopCount, false, 0, position, speed, NpcCastLoop.KeyTime(Seq, "loopstart"), NpcCastLoop.KeyTime(Seq, "loopend"),
            Seq, duration, Tags, rec, 7);
        Run(l, speed, 0.6f);
        return rec.Got;
    }

    [Test] public void TheKeysPlayTheTagLoopAndLoopKeepEffectsInOrder()
    {
        Assert.That(Walk(0, 0f, 1.0), Is.EqualTo(new[]
        {
            "7 tag:fx_a", "7 loop:start", "7 keep:1", "7 tag:fx_b", "7 keep:2", "7 loop:end", "7 tag:fx_c",
        }));
    }

    [Test] public void ANextRoundPlaysOnlyTheLoopsTagEffectsAgain()
    {
        // a next round throws the keys from 0 again (inside the loop: a tag key before loopstart plays nothing), and
        // the loop effect starts again at each loopstart (m_bLoop stays off for an npc that does not charge)
        var round = new[] { "7 loop:start", "7 keep:1", "7 tag:fx_b", "7 keep:2", "7 loop:end" };
        var want = new List<string> { "7 tag:fx_a" };
        for (int r = 0; r < 3; r++) want.AddRange(round);
        want.Add("7 tag:fx_c");
        Assert.That(Walk(2, 0f, 1.0), Is.EqualTo(want));
    }

    [Test] public void TheSpeedDoesNotChangeTheKeys() =>
        Assert.That(Walk(1, 0f, 1.0, 1.7f), Is.EqualTo(Walk(1, 0f, 1.0, 1f)));

    [Test] public void NoKeyPastTheSequencesDurationPlays() =>
        Assert.That(Walk(0, 0f, 0.45), Does.Not.Contain("7 tag:fx_c"));

    [Test] public void ASequencePlayedFromLaterPlaysOnlyTheKeysAfterIt() =>
        Assert.That(Walk(0, 0.32f, 1.0), Is.EqualTo(new[] { "7 keep:2", "7 loop:end", "7 tag:fx_c" }));

    [Test] public void NoSinkOrNoKeysStillLoops()
    {
        var l = new NpcCastLoop();
        l.Begin(1, false, 0, 0f, 1f, 0.2f, 0.4f, Seq, 1.0, Tags, null, 7);
        var (_, rounds) = Run(l, 1f, 0.6f);
        Assert.That(rounds, Is.EqualTo(1));
    }
}
