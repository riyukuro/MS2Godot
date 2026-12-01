using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using NUnit.Framework;
using static Ms2.Net.Tests.SkillSequenceSweepTests;

namespace Ms2.Net.Tests;

/// <summary>
/// Every skill motion with an attack pause (SkillPause, skillattackdata.cpp:423-433) whose sequence a PC body plays: the hit
/// arms StateSkill's pause and the sequence's "pauseEvent" text key starts it (TextKeyEvent :1046-1047, kTextKey == "pauseEvent",
/// case sensitive). The own key walk (<see cref="SkillTagEffects.Keys"/>) holds each such key at its time. Counted: the motions,
/// those whose sequence has the key, the keys of another case (never a start), and the sequences with the key but no pause
/// attack in their motion (the key waits, m_fPending, for an arm that a later motion's hit could give).
/// </summary>
[DataFixture]
public class SkillPauseKeySweepTests
{
    [Test, GameData]
    public void EveryPauseMotionsKeyIsWalked()
    {
        var spec = new NifSpec(NifXml());
        using var packs = new PackSet(DataSets.Dir());
        var tables = new Ms2.Ui.GameTables(packs, "en");
        var rows = new SkillTable(packs);
        var bodies = Bodies.Select(b => new BodyKfs(packs, spec, b)).ToList();
        int motions = 0, onBody = 0, keyed = 0, otherCase = 0, keyNoPause = 0, walked = 0;
        var skills = new HashSet<uint>();
        var noKey = new SortedSet<string>();
        var bad = new List<string>();
        var seen = new HashSet<string>();
        foreach (var d in tables.Skills.Skills.Values)
            foreach (var lv in d.Levels)
                for (int m = 0; m < lv.Motions.Count; m++)
                {
                    var mo = lv.Motions[m];
                    bool pause = mo.Attacks.Any(a => a.Pause.Has);
                    if (string.IsNullOrEmpty(mo.SequenceName)) continue;
                    var kf = bodies.Select(b => b.Get(mo.SequenceName)).FirstOrDefault(k => k != null);
                    bool hasKey = kf != null && kf.TextKeys.Any(k => SkillTagEffects.IsPauseEventKey(k.text));
                    if (!pause)
                    {
                        if (hasKey && seen.Add("k|" + mo.SequenceName)) keyNoPause++;
                        continue;
                    }
                    motions++;
                    skills.Add(d.Id);
                    if (kf == null) continue;
                    onBody++;
                    if (kf.TextKeys.Any(k => !SkillTagEffects.IsPauseEventKey(k.text)
                            && string.Equals(k.text, "pauseEvent", StringComparison.OrdinalIgnoreCase))) otherCase++;
                    if (!hasKey) { noKey.Add($"{d.Id} {mo.SequenceName}"); continue; }
                    keyed++;
                    var walk = new SkillTagEffects.Keys();
                    walk.Set(kf.TextKeys, rows.Motion((int)d.Id, lv.Level, m)?.TagEffects);
                    var want = kf.TextKeys.Where(k => SkillTagEffects.IsPauseEventKey(k.text)).Select(k => k.time).ToList();
                    var held = Enumerable.Range(0, walk.Count).Select(i => walk[i])
                        .Where(e => e.path == null && SkillTagEffects.IsPauseEventKey(e.key)).Select(e => e.time).ToList();
                    if (!held.SequenceEqual(want)) bad.Add($"{d.Id} level {lv.Level} motion {m} {mo.SequenceName}: keys {string.Join(",", want)} walked {string.Join(",", held)}");
                    else walked++;
                }
        TestContext.Progress.WriteLine($"pause keys ({DataSets.Name}): {motions} level motions with a pause attack in {skills.Count} skills, "
            + $"{onBody} on a PC body, {keyed} with \"pauseEvent\" ({walked} walked), {otherCase} with another case, "
            + $"{keyNoPause} sequences with the key and no pause attack in their motion; without the key: {noKey.Count} "
            + string.Join("; ", noKey.Take(10)));
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
        Assert.That(keyed, Is.GreaterThan(0));
    }
}
