using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every npc's skill motion with tag effects ("strTagEffects"), a loop effect or a loop keep effect, with the npc's own body:
/// the cast sequence's keys (the kf's and the companion xml's) walked by <see cref="NpcCastLoop"/> at the motion's npc speed
/// up to the sequence's end, as StateSkill::TextKeyEvent throws them (stateskill.cpp:776-1050); a next round throws the
/// keys from 0 again. Each tag key the motion names plays its effect once before "loopstart" or after "loopend", once a
/// round between them (rounds + 1), and none after a "loopstart" without a "loopend"; each "loopstart" / "loopend" starts
/// and stops the loop effect; each "startLoopKeepEffect" / "endLoopKeepEffect" reaches the loop keep effect, once a round
/// up to "loopend". The counts are exact for a
/// motion that is not a charging skill's (a charging skill's attack keys open m_bLoop, which the attack walk follows); a
/// charging skill's keys must play at least once.
/// </summary>
[DataFixture]
public class NpcCastKeyEffectSweepTests
{
    const double Dt = 1.0 / 60;

    sealed class Rec : NpcCastLoop.IKeys
    {
        public readonly Dictionary<string, int> Tags = new(StringComparer.Ordinal);
        public int LoopStarts, LoopEnds, KeepStarts, KeepEnds;
        public void TagEffect(int owner, string key) => Tags[key] = Tags.GetValueOrDefault(key) + 1;
        public void LoopEffect(int owner, bool start) { if (start) LoopStarts++; else LoopEnds++; }
        public void LoopKeep(int owner, int key) { if (key == 1) KeepStarts++; else KeepEnds++; }
        public void Attack(int owner, int attack) { }
    }

    [Test, GameData]
    public void EveryNpcMotionsKeysPlayItsTagLoopAndLoopKeepEffects()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var skills = SkillTable.For(packs);
        var npcs = NpcTable.For(packs);
        var bodies = new NpcCastSequences(packs);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int rows = 0, withTags = 0, withLoopFx = 0, withKeep = 0, charging = 0, noBody = 0, noSequence = 0, tagKeys = 0, tagsNoKey = 0,
            tagsAfterOpenLoop = 0, loopKeyed = 0, keepKeyed = 0, unended = 0, held = 0;
        var bad = new List<string>();
        foreach (var row in npcs.Rows)
        {
            if (row.SkillIds.Length == 0 || string.IsNullOrEmpty(row.Kfm)) continue;
            foreach (int skillId in row.SkillIds)
            foreach (var level in skills.Levels(skillId))
            {
                bool chargingSkill = skills.ChargingSkill(skillId, level.Level);
                foreach (var m in level.Motions)
                {
                    bool tags = m.TagEffects is { Count: > 0 }, loopFx = !string.IsNullOrEmpty(m.LoopEffect),
                        keep = !string.IsNullOrEmpty(m.LoopKeepEffect) || !string.IsNullOrEmpty(m.LoopEndEffect);
                    if (!tags && !loopFx && !keep) continue;
                    string tagSet = tags ? string.Join(",", m.TagEffects.Keys.OrderBy(k => k, StringComparer.Ordinal)) : "";
                    if (!seen.Add($"{row.Kfm}|{m.SequenceName}|{m.LoopCount}|{chargingSkill}|{m.SequenceSpeed}|{m.MoveType}|{tagSet}|{loopFx}|{keep}")) continue;
                    rows++;
                    if (tags) withTags++;
                    if (loopFx) withLoopFx++;
                    if (keep) withKeep++;
                    if (chargingSkill) charging++;
                    var found = bodies.Get(row.Kfm, m.SequenceName, out var keys, out _, out double endKey, out float ls, out float le);
                    if (found == NpcCastSequences.Found.NoBody) { noBody++; continue; }
                    if (found == NpcCastSequences.Found.NoSequence) { noSequence++; continue; }

                    float speed = AttackSpeedRate.NpcMotion(100, m.SequenceSpeed, m.MoveType);
                    var rec = new Rec();
                    var loop = new NpcCastLoop();
                    loop.Begin(m.LoopCount, chargingSkill, 0, 0f, speed, ls, le, keys, endKey, m.TagEffects, m.AttackPoints, rec, 1);
                    bool open = ls < 0 || le < 0 || le <= ls;
                    int rounds = Run(loop, speed, endKey, open);
                    if (open && loop.HoldsEnd) held++;
                    if (rounds < 0) { unended++; bad.Add($"npc {row.Id} {row.Kfm} skill {skillId} {m.SequenceName}: the sequence never ended"); continue; }
                    string where = $"npc {row.Id} {row.Kfm} skill {skillId} {m.SequenceName} ({rounds} rounds)";

                    // the plays each key earns: once outside the loop, once a round inside it, none after an open loopstart
                    var want = new Dictionary<string, int>(StringComparer.Ordinal);
                    int wantLoopStarts = 0, wantLoopEnds = 0, wantKeepStarts = 0, wantKeepEnds = 0;
                    foreach (var (seconds, text) in keys)
                    {
                        if (seconds > endKey) continue;
                        float time = (float)seconds;   // the walk throws the key at its float time, the loop keys' times
                        // a next round plays the sequence again from loopstart with its keys thrown from 0 (stateskill.cpp:930-942),
                        // so every key up to "loopend" is thrown once a round, the rest once; a tag key thrown inside the loop
                        // (m_b117: from loopstart on, and every later round) plays only when its name's first key is between them
                        bool closed = ls >= 0 && le >= ls;
                        int n = closed && time <= le ? rounds + 1 : 1;
                        if (tags && m.TagEffects.ContainsKey(text))
                        {
                            float first = NpcCastLoop.KeyTime(keys, text);
                            bool between = closed && first >= ls && first <= le;
                            if (ls >= 0 && time < ls) n = 1;
                            else if (ls >= 0 && (!closed || time <= le)) n = between ? rounds + 1 : 0;
                            if (n == 0) tagsAfterOpenLoop++;
                            want[text] = want.GetValueOrDefault(text) + n;
                        }
                        if (text == NpcCastLoop.LoopStartKey) wantLoopStarts += n;
                        else if (text == NpcCastLoop.LoopEndKey) wantLoopEnds += n;
                        else if (SkillTagEffects.LoopKeepKey(text) == 1) wantKeepStarts += n;
                        else if (SkillTagEffects.LoopKeepKey(text) == 2) wantKeepEnds += n;
                    }
                    if (tags)
                        foreach (var k in m.TagEffects.Keys)
                        {
                            if (want.ContainsKey(k)) tagKeys++; else tagsNoKey++;
                            int got = rec.Tags.GetValueOrDefault(k), w = want.GetValueOrDefault(k);
                            if (chargingSkill ? (w > 0) != (got > 0) : got != w) bad.Add($"{where}: tag {k} played {got}, want {w}");
                        }
                    if (wantLoopStarts > 0) loopKeyed++;
                    if (wantKeepStarts + wantKeepEnds > 0) keepKeyed++;
                    if (chargingSkill ? (rec.LoopStarts > 0) != (wantLoopStarts > 0) || (rec.LoopEnds > 0) != (wantLoopEnds > 0)
                        : rec.LoopStarts != wantLoopStarts || rec.LoopEnds != wantLoopEnds)
                        bad.Add($"{where}: loop effect started {rec.LoopStarts} / stopped {rec.LoopEnds}, want {wantLoopStarts} / {wantLoopEnds}");
                    if (chargingSkill ? (rec.KeepStarts > 0) != (wantKeepStarts > 0) || (rec.KeepEnds > 0) != (wantKeepEnds > 0)
                        : rec.KeepStarts != wantKeepStarts || rec.KeepEnds != wantKeepEnds)
                        bad.Add($"{where}: loop keep started {rec.KeepStarts} / ended {rec.KeepEnds}, want {wantKeepStarts} / {wantKeepEnds}");
                }
            }
        }
        TestContext.WriteLine($"{DataSets.Var}: npc skill motions with key effects {rows} (tag effects {withTags}, loop effect {withLoopFx}, " +
            $"loop keep {withKeep}, charging skill {charging}); no body {noBody}, no sequence {noSequence}; tag keys in the sequence {tagKeys}, " +
            $"tag names without a key {tagsNoKey}, tag keys the loop test holds back {tagsAfterOpenLoop}; sequences with loop keys {loopKeyed}, " +
            $"with loop keep keys {keepKeyed}; repeats held at the end without a loop (until the next state) {held}; never ended {unended}; failing {bad.Count}");
        foreach (var b in bad.Take(40)) TestContext.WriteLine("  BAD " + b);
        Assert.That(withTags, Is.GreaterThan(50), "npc motions with tag effects read");
        Assert.That(tagKeys, Is.GreaterThan(50), "tag keys found in the npc sequences");
        Assert.That(bad, Is.Empty);
    }

    // the walk from 0 at 60 frames a second until the sequence passes its end with no repeat left (or, without a loop
    // to take them, with its repeats held: the client holds the end until another state's entry): the rounds, -1 if never
    static int Run(NpcCastLoop loop, float speed, double endKey, bool open)
    {
        int rounds = 0;
        double seqStart = 0;
        for (double now = Dt; now < 3600; now += Dt)
        {
            float to = loop.Step(now, (uint)(long)(now * 1000));
            if (to >= 0) { rounds++; seqStart = now - to / speed; continue; }
            if ((now - seqStart) * speed >= endKey && (open || !loop.HoldsEnd)) return rounds;
        }
        return -1;
    }
}
