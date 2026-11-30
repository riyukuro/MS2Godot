using Ms2.Formats.World;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every skill motion of the data, as an npc's StateSkill plays it (StateSkill::FUN_1417f0940, stateskill.cpp:2206-2251):
/// GetMotionSpeedScale (stateskill.cpp:1241-1256) is the motion's sequenceSpeed (1 without it) through CalcNpcAsiR
/// (calc_npc_asiR: max(asp / 100 * seq, 0.1)) of the npc's attack speed, or the sequence speed as is for move type 3; the
/// motion's doesPlayIdleOnSkillEnd (true without it) and startNoneBlendDelay, and the skill's immediateActive, are read.
/// The rule is written here from the chunk and compared with <see cref="AttackSpeedRate"/> at three attack speeds.
/// </summary>
[DataFixture]
public class NpcCastSpeedSweepTests
{
    [Test, GameData]
    public void EveryMotionPlaysAtTheClientsNpcSpeed()
    {
        var t = SkillTable.For(TestData.Packs(DataSets.Dir()));
        int skills = 0, motions = 0, fast = 0, slow = 0, type3 = 0, idleOff = 0, noBlend = 0, immediate = 0, bad = 0, lastIdleOff = 0;
        var bads = new List<string>();
        foreach (int id in t.Ids)
        {
            skills++;
            if (t.ImmediateActive(id)) immediate++;
            foreach (var row in t.Levels(id))
            {
                // the level's last motion without doesPlayIdleOnSkillEnd: an npc holds the skill state to the 5 s check
                if (row.Motions.Count > 0 && !row.Motions[^1].DoesPlayIdleOnSkillEnd) lastIdleOff++;
                foreach (var m in row.Motions)
                {
                    motions++;
                    if (m.SequenceSpeed > 1f) fast++; else if (m.SequenceSpeed < 1f) slow++;
                    if (m.MoveType == 3) type3++;
                    if (!m.DoesPlayIdleOnSkillEnd) idleOff++;
                    if (m.StartNoneBlendDelay != 0) noBlend++;
                    if (!(m.SequenceSpeed >= 0f) || float.IsInfinity(m.SequenceSpeed)) { bad++; bads.Add($"{id} level {row.Level}: sequenceSpeed {m.SequenceSpeed}"); continue; }
                    foreach (long asp in new long[] { 100, 130, 0 })
                    {
                        float want = m.MoveType == 3 ? m.SequenceSpeed : (float)Math.Max(asp / 100.0 * m.SequenceSpeed, 0.1);
                        float got = AttackSpeedRate.NpcMotion(asp, m.SequenceSpeed, m.MoveType);
                        if (got != want) { bad++; bads.Add($"{id} level {row.Level} asp {asp}: {got}, want {want}"); }
                    }
                }
            }
        }
        TestContext.WriteLine($"{DataSets.Var}: skills {skills} (immediateActive {immediate}), motions {motions}: sequenceSpeed above 1 {fast}, below 1 {slow}, " +
            $"move type 3 {type3}, doesPlayIdleOnSkillEnd off {idleOff} (a level's last motion {lastIdleOff}), startNoneBlendDelay {noBlend}; failing {bad}");
        foreach (var b in bads.Take(30)) TestContext.WriteLine("  BAD " + b);
        Assert.That(fast + slow, Is.GreaterThan(100), "sequenceSpeed read");
        Assert.That(idleOff, Is.GreaterThan(100), "doesPlayIdleOnSkillEnd read");
        Assert.That(bad, Is.Zero);
    }
}
