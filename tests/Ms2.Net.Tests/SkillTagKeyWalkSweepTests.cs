using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using NUnit.Framework;
using static Ms2.Net.Tests.SkillSequenceSweepTests;

namespace Ms2.Net.Tests;

/// <summary>
/// Every skill motion whose sequence a PC body plays and that names tag effects: the own cast's tag key walk
/// (<see cref="SkillTagEffects.Keys"/>, HudScene OwnKeys) over the sequence's keys as the client joins them, the kf's then
/// the companion xml's, unsorted (NiTextKeyExtraData.cpp:69-72), reaches every tag, EventSound, loop keep and pause key time
/// once, as NiControllerSequence::ThrowTextKeysBetween (NiControllerSequence.cpp:587-622) throws every key of the window.
/// One window from the start to past the end holds them all, so a walk that passes a later-listed key of an earlier time
/// misses it. Counted: the motions walked and those whose joined keys are out of time order.
/// </summary>
[DataFixture]
public class SkillTagKeyWalkSweepTests
{
    [Test, GameData]
    public void EveryTagKeyOfAJoinedSequenceIsWalked()
    {
        var spec = new NifSpec(NifXml());
        using var packs = new PackSet(DataSets.Dir());
        var tables = new Ms2.Ui.GameTables(packs, "en");
        var rows = new SkillTable(packs);
        var bodies = Bodies.Select(b => new BodyKfs(packs, spec, b)).ToList();
        var seen = new HashSet<string>();
        int walked = 0, unsorted = 0;
        var bad = new List<string>();
        foreach (var d in tables.Skills.Skills.Values)
            foreach (var lv in d.Levels)
                for (int m = 0; m < lv.Motions.Count; m++)
                {
                    var seq = lv.Motions[m].SequenceName;
                    var tags = rows.Motion((int)d.Id, lv.Level, m)?.TagEffects;
                    if (string.IsNullOrEmpty(seq) || tags == null || tags.Count == 0) continue;
                    foreach (var body in bodies)
                    {
                        var keys = body.Joined(seq);
                        if (keys == null) continue;
                        if (!seen.Add(seq + "|" + string.Join(",", tags.OrderBy(t => t.Key).Select(t => t.Key + "=" + t.Value)))) break;
                        var want = keys.Where(k => k.text != null && (tags.ContainsKey(k.text) || SkillTagEffects.IsEventSoundKey(k.text)
                                || SkillTagEffects.LoopKeepKey(k.text) != 0 || SkillTagEffects.IsPauseEventKey(k.text)))
                            .Select(k => k.time).Distinct().OrderBy(t => t).ToList();
                        if (want.Count == 0) break;
                        if (keys.Zip(keys.Skip(1)).Any(p => p.Second.time < p.First.time)) unsorted++;
                        var walk = new SkillTagEffects.Keys();
                        walk.Set(keys, tags);
                        var got = new List<double>();
                        for (double prev = Ms2.Net.Replay.SkillMotion.KeysFromStart, t; (t = walk.Next(prev, 1e9)) >= 0; prev = t) got.Add(t);
                        if (!got.SequenceEqual(want))
                            bad.Add($"{d.Id} level {lv.Level} motion {m} {seq}: keys {string.Join(",", want)} walked {string.Join(",", got)}");
                        else walked++;
                        break;
                    }
                }
        TestContext.Progress.WriteLine($"tag key walk ({DataSets.Name}): {walked} motions walked, {unsorted} with joined keys out of time order, "
            + $"{bad.Count} missing a key");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
        Assert.That(walked, Is.GreaterThan(0));
    }
}
