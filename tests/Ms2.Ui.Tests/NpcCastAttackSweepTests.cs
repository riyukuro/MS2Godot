using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every npc's skill motion with attacks, with the npc's own body: the cast sequence's keys (the kf's and the companion
/// xml's) walked by <see cref="NpcCastLoop"/> at the motion's npc speed (sequenceSpeed and moveType at attack speed 100) up
/// to the sequence's end, as StateSkill::TextKeyEvent throws them (stateskill.cpp:776-1050). Each round (the first, then
/// one per repeat taken at "loopend", which sets m_nAttack back to 0, :926, and throws the keys from 0 again) fires, in key
/// order, the current attack at its point's key and the next ones of the same point with it (FireAttacksAtPoint,
/// :2272-2292); the first round fires each at its key's time over the speed, within a frame. The counts are exact for a
/// motion that is not a charging skill's; a charging skill's attacks must fire. Proof rows: npcs 22000038 and 25022801
/// cast skill 60077148 (sequenceSpeed 1.2), whose attacks fire at their key time / 1.2, not at the key time.
/// </summary>
[DataFixture]
public class NpcCastAttackSweepTests
{
    const double Dt = 1.0 / 60;
    static readonly int[] ProofNpcs = { 22000038, 25022801 };
    const int ProofSkill = 60077148;

    sealed class Shots : NpcCastLoop.IKeys
    {
        public double Now;
        public readonly List<(int attack, double at)> Fired = new();
        public void TagEffect(int owner, string key) { }
        public void LoopEffect(int owner, bool start) { }
        public void LoopKeep(int owner, int key) { }
        public void Attack(int owner, int attack) => Fired.Add((attack, Now));
    }

    [Test, GameData]
    public void EveryNpcMotionsAttacksFireAtTheirPointsAtTheCastsSpeed()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var skills = SkillTable.For(packs);
        var npcs = NpcTable.For(packs);
        var bodies = new NpcCastSequences(packs);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int rows = 0, charging = 0, noBody = 0, noSequence = 0, noKey = 0, fired = 0, refired = 0, notSpeed1 = 0, unended = 0,
            proofRows = 0, proofFired = 0, loopPastEnd = 0;
        var bad = new List<string>();
        var proof = new List<string>();
        foreach (var row in npcs.Rows)
        {
            if (row.SkillIds.Length == 0 || string.IsNullOrEmpty(row.Kfm)) continue;
            bool isProof = Array.IndexOf(ProofNpcs, row.Id) >= 0;
            foreach (int skillId in row.SkillIds)
            foreach (var level in skills.Levels(skillId))
            {
                bool chargingSkill = skills.ChargingSkill(skillId, level.Level);
                foreach (var m in level.Motions)
                {
                    if (m.AttackPoints.Count == 0 || string.IsNullOrEmpty(m.SequenceName)) continue;
                    bool proofRow = isProof && skillId == ProofSkill;
                    if (!seen.Add($"{row.Kfm}|{m.SequenceName}|{m.LoopCount}|{chargingSkill}|{m.SequenceSpeed}|{m.MoveType}|{string.Join(",", m.AttackPoints)}")
                        && !proofRow) continue;
                    rows++;
                    if (chargingSkill) charging++;
                    var found = bodies.Get(row.Kfm, m.SequenceName, out var keys, out var kf, out double endKey, out float ls, out float le);
                    if (found == NpcCastSequences.Found.NoBody) { noBody++; continue; }
                    if (found == NpcCastSequences.Found.NoSequence) { noSequence++; continue; }

                    float speed = AttackSpeedRate.NpcMotion(100, m.SequenceSpeed, m.MoveType);
                    if (Math.Abs(speed - 1f) > 1e-6) notSpeed1++;
                    var shots = new Shots();
                    var loop = new NpcCastLoop();
                    // the keys up to the kf's length, as NpcLayer.BeginCast hands them (a CLAMP sequence throws none past it)
                    loop.Begin(m.LoopCount, chargingSkill, 0, 0f, speed, ls, le, keys, kf.Duration, null, m.AttackPoints, shots, 1);
                    // a "loopend" past the kf's length is never thrown: its repeats hold the end until the next state
                    bool pastEnd = le > kf.Duration;
                    if (pastEnd) loopPastEnd++;
                    bool open = ls < 0 || le < 0 || le <= ls || pastEnd;
                    int rounds = Run(loop, shots, speed, endKey, open);
                    string where = $"npc {row.Id} {row.Kfm} skill {skillId} {m.SequenceName} x{speed} ({rounds} rounds)";
                    if (rounds < 0) { unended++; bad.Add($"{where}: the sequence never ended (loopCount {m.LoopCount}, loop {ls}-{le}, end {endKey}, keys {string.Join(" ", keys.Select(k => $"{k.time:0.###}:{k.text}"))})"); continue; }

                    // the oracle: each round throws the keys in order from 0, up to "loopend" while a repeat is left, else
                    // up to the sequence's end; the current attack starts at 0 each round
                    var want = new List<(int attack, double at)>();
                    for (int r = 0; r <= rounds; r++)
                    {
                        int attack = 0;
                        foreach (var (seconds, text) in keys)
                        {
                            if (seconds > endKey) break;
                            if (attack < m.AttackPoints.Count && m.AttackPoints[attack].Length > 0
                                && string.Equals(text, m.AttackPoints[attack], StringComparison.Ordinal))
                            {
                                string point = m.AttackPoints[attack];
                                while (attack < m.AttackPoints.Count && string.Equals(m.AttackPoints[attack], point, StringComparison.Ordinal))
                                    want.Add((attack++, r == 0 ? (float)seconds / speed : -1));
                            }
                            if (r < rounds && text == NpcCastLoop.LoopEndKey) break;
                        }
                    }
                    if (want.Count == 0) noKey++;
                    fired += shots.Fired.Count;
                    if (rounds > 0 && want.Count > m.AttackPoints.Count) refired++;
                    if (chargingSkill)
                    {
                        if ((want.Count > 0) != (shots.Fired.Count > 0)) bad.Add($"{where}: fired {shots.Fired.Count}, want {want.Count}");
                    }
                    else if (!shots.Fired.Select(f => f.attack).SequenceEqual(want.Select(w => w.attack)))
                        bad.Add($"{where}: fired [{string.Join(",", shots.Fired.Select(f => f.attack))}], want [{string.Join(",", want.Select(w => w.attack))}]");
                    else
                        for (int k = 0; k < want.Count; k++)
                            if (want[k].at >= 0 && (shots.Fired[k].at < want[k].at - 1e-6 || shots.Fired[k].at > want[k].at + Dt + 1e-6))
                            {
                                bad.Add($"{where}: attack {want[k].attack} fired at {shots.Fired[k].at:0.000}s, want {want[k].at:0.000}s");
                                break;
                            }
                    if (proofRow)
                    {
                        proofRows++;
                        proof.Add($"{where}: speed {speed}, points [{string.Join(",", m.AttackPoints)}], fired " +
                            (shots.Fired.Count == 0 ? "none (no point key)" : string.Join(" ", shots.Fired.Select(f => $"{f.attack}@{f.at:0.000}s"))));
                        if (Math.Abs(speed - 1.2f) > 1e-6) bad.Add($"{where}: the proof skill's speed is {speed}, want 1.2");
                        if (shots.Fired.Count > 0) proofFired++;
                    }
                }
            }
        }
        TestContext.WriteLine($"{DataSets.Var}: npc skill motions with attacks {rows} (charging skill {charging}); no body {noBody}, " +
            $"no sequence {noSequence}; no point key in the sequence {noKey}; attacks fired {fired}; motions whose loop fires its " +
            $"attacks again {refired}; at a speed other than 1 {notSpeed1}; loopend past the sequence's length (held) {loopPastEnd}; never ended {unended}; failing {bad.Count}");
        foreach (var p in proof) TestContext.WriteLine("  PROOF " + p);
        foreach (var b in bad.Take(40)) TestContext.WriteLine("  BAD " + b);
        Assert.That(rows, Is.GreaterThan(100), "npc motions with attacks read");
        Assert.That(fired, Is.GreaterThan(100), "attacks fired from the npc sequences");
        if (ProofNpcs.Any(id => npcs.Rows.Any(r => r.Id == id && r.SkillIds.Contains(ProofSkill))))
            Assert.That(proofFired, Is.GreaterThan(0), "the proof npcs' motions fired at their points");
        Assert.That(bad, Is.Empty);
    }

    // the walk from 0 at 60 frames a second until the sequence passes its end with no repeat left (or, without a loop
    // to take them, with its repeats held): the rounds, -1 if never
    static int Run(NpcCastLoop loop, Shots shots, float speed, double endKey, bool open)
    {
        int rounds = 0;
        double seqStart = 0;
        for (double now = Dt; now < 3600; now += Dt)
        {
            shots.Now = now;
            float to = loop.Step(now, (uint)(long)(now * 1000));
            if (to >= 0) { rounds++; seqStart = now - to / speed; continue; }
            if ((now - seqStart) * speed >= endKey && (open || !loop.HoldsEnd)) return rounds;
        }
        return -1;
    }
}
