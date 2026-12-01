using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every npc's skill motion that loops (a loopCount, or a charging skill, which gets 0x14 more repeats on an npc:
/// FUN_1417f0940, stateskill.cpp:2226-2238), with the npc's own body: the cast sequence's "loopstart" / "loopend" keys (the kf's and the kfm's companion xml's) run
/// through <see cref="NpcCastLoop"/> at the motion's npc speed (attack speed 100), and the sequence's end comes after the
/// repeats, the loop played that many times more. A sequence without the keys never uses its repeats, so its end is held
/// until another state's entry, as the client's is: those are counted.
/// </summary>
[DataFixture]
public class NpcCastLoopSweepTests
{
    const double Dt = 1.0 / 60;

    [Test, GameData]
    public void EveryNpcLoopingMotionPlaysItsRepeats()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var skills = SkillTable.For(packs);
        var npcs = NpcTable.For(packs);
        var bodies = new NpcCastSequences(packs);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int npcsWithSkills = 0, looping = 0, charging = 0, noBody = 0, noSequence = 0, keyed = 0, noKeys = 0;
        var bad = new List<string>();
        foreach (var row in npcs.Rows)
        {
            if (row.SkillIds.Length == 0 || string.IsNullOrEmpty(row.Kfm)) continue;
            npcsWithSkills++;
            foreach (int skillId in row.SkillIds)
            {
                foreach (var level in skills.Levels(skillId))
                {
                    bool chargingSkill = skills.ChargingSkill(skillId, level.Level);
                    foreach (var m in level.Motions)
                    {
                        if (m.LoopCount <= 0 && !chargingSkill) continue;
                        if (!seen.Add($"{row.Kfm}|{m.SequenceName}|{m.LoopCount}|{chargingSkill}|{m.SequenceSpeed}|{m.MoveType}")) continue;
                        looping++;
                        if (chargingSkill) charging++;
                        var found = bodies.Get(row.Kfm, m.SequenceName, out _, out _, out double endKey, out float ls, out float le);
                        if (found == NpcCastSequences.Found.NoBody) { noBody++; continue; }
                        if (found == NpcCastSequences.Found.NoSequence) { noSequence++; continue; }
                        if (ls < 0 || le < 0 || le <= ls) { noKeys++; continue; }
                        keyed++;
                        float speed = AttackSpeedRate.NpcMotion(100, m.SequenceSpeed, m.MoveType);
                        int want = m.LoopCount + (chargingSkill ? 0x14 : 0);
                        var (end, rounds) = Run(m.LoopCount, chargingSkill, speed, ls, le, endKey);
                        double wantEnd = (endKey + want * (le - ls)) / speed;
                        // each round starts up to a frame late plus the charge tick it carries (at most 50 ms)
                        if (rounds != want || end < wantEnd - 1e-4 || end > wantEnd + (want + 1) * (2 * Dt + 0.05))
                            bad.Add($"npc {row.Id} {row.Kfm} skill {skillId} {m.SequenceName}: {rounds} rounds ending at {end:0.###}, want {want} ending at {wantEnd:0.###}");
                    }
                }
            }
        }
        TestContext.WriteLine($"{DataSets.Var}: npcs with skills {npcsWithSkills}; looping npc motions {looping} (charging skill {charging}): " +
            $"loop keys {keyed}, no loop keys {noKeys} (held until the next state), no body {noBody}, no sequence {noSequence}; failing {bad.Count}");
        foreach (var b in bad.Take(40)) TestContext.WriteLine("  BAD " + b);
        Assert.That(npcsWithSkills, Is.GreaterThan(500), "npc skill ids read");
        Assert.That(looping, Is.GreaterThan(50), "looping npc motions read");
        Assert.That(bad, Is.Empty);
    }

    static (double end, int rounds) Run(int loopCount, bool chargingSkill, float speed, float ls, float le, double endKey)
    {
        var loop = new NpcCastLoop();
        loop.Begin(loopCount, chargingSkill, 0, 0f, speed, ls, le);
        int rounds = 0;
        double seqStart = 0;
        for (double now = Dt; now < 3600; now += Dt)
        {
            float to = loop.Step(now, (uint)(long)(now * 1000));
            if (to >= 0) { rounds++; seqStart = now - to / speed; continue; }
            if ((now - seqStart) * speed >= endKey && !loop.HoldsEnd) return (now, rounds);
        }
        return (-1, rounds);
    }
}
