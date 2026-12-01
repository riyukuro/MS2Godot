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
    const string Npc = "Resource/Model/Npc";
    const double Dt = 1.0 / 60;

    [Test, GameData]
    public void EveryNpcLoopingMotionPlaysItsRepeats()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var skills = SkillTable.For(packs);
        var npcs = NpcTable.For(packs);
        var spec = new NifSpec(NifXml());
        var kfms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in packs.List(Npc))
            if (e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)) kfms.TryAdd(Path.GetFileNameWithoutExtension(e), e);
        var kfmCache = new Dictionary<string, KfmFile>(StringComparer.OrdinalIgnoreCase);
        var kfCache = new Dictionary<string, KfAnimation>(StringComparer.Ordinal);
        var xmlCache = new Dictionary<string, Dictionary<string, List<(double time, string text)>>>(StringComparer.OrdinalIgnoreCase);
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
                        if (!kfms.TryGetValue(row.Kfm, out var kfmEntry)) { noBody++; continue; }
                        if (!kfmCache.TryGetValue(kfmEntry, out var kfm))
                        {
                            try { kfm = KfmFile.Load(packs.Read(Npc, kfmEntry)); } catch (InvalidDataException) { kfm = null; }
                            kfmCache[kfmEntry] = kfm;
                        }
                        var seq = kfm?.ByName(m.SequenceName);
                        string kfEntry = seq == null ? null : $"{kfmEntry[..kfmEntry.LastIndexOf('/')]}/{Path.GetFileName(seq.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
                        if (kfEntry == null || !packs.Exists(Npc, kfEntry)) { noSequence++; continue; }
                        if (!kfCache.TryGetValue(kfEntry, out var kf)) kfCache[kfEntry] = kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(Npc, kfEntry)));
                        // the kf's keys with the kfm's companion xml's, as the body loads them: most loop keys are in the xml
                        if (!xmlCache.TryGetValue(kfmEntry, out var xml))
                        {
                            string x = KfCompanionKeys.XmlEntry(kfmEntry);
                            xmlCache[kfmEntry] = xml = packs.Exists(Npc, x) ? KfCompanionKeys.Parse(PackXml.Parse(packs.Read(Npc, x))) : null;
                        }
                        var keys = KfCompanionKeys.Join(kf.TextKeys, seq.KfPath, xml);
                        float ls = NpcCastLoop.KeyTime(keys, NpcCastLoop.LoopStartKey), le = NpcCastLoop.KeyTime(keys, NpcCastLoop.LoopEndKey);
                        if (ls < 0 || le < 0 || le <= ls) { noKeys++; continue; }
                        keyed++;
                        float speed = AttackSpeedRate.NpcMotion(100, m.SequenceSpeed, m.MoveType);
                        double endKey = SequenceEndClock.EndKey(keys);
                        if (endKey < 0 || endKey > kf.Duration + 1e-4) endKey = kf.Duration;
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

    /// <summary>MS2_NIFXML, else the tree's external/nifxml.</summary>
    static string NifXml()
    {
        var nx = Environment.GetEnvironmentVariable("MS2_NIFXML");
        if (string.IsNullOrEmpty(nx))
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "MS2Godot.sln"))) { nx = Path.Combine(d.FullName, "external", "nifxml", "nif.xml"); break; }
        if (string.IsNullOrEmpty(nx) || !File.Exists(nx)) Assert.Ignore("MS2_NIFXML is not set and external/nifxml is not checked out");
        return nx;
    }
}
