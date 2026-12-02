using System.Text;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Skills;
using NUnit.Framework;
using static Ms2.Net.Tests.SkillSequenceSweepTests;

namespace Ms2.Net.Tests;

/// <summary>
/// Every job's skill tree (table/job.xml: each job group's skills and sub skills, every job rank the data has, and the skills
/// they combo or change into), at level 1 and at the skill's max level (SkillTables.MaxLevel, FUN_1407e9ac0), on the KMS and
/// the GMS2 data: what a cast of it reads resolves.
/// <list type="bullet">
/// <item>The skill row and the level row exist (SkillDataTable::GetSkillLevelData @0x1407ee2f0).</item>
/// <item>Each motion's sequence is on both PC bodies (StateSkill's PlayAnimation, pcbase.cpp:1521: the bare name must be in
/// the kfm; a weapon prefix is only taken when prefix + name is there too, SequenceResolve).</item>
/// <item>Each attack's point is a text key of its motion's sequence (StateSkill::TextKeyEvent FireAttacksAtPoint,
/// stateskill.cpp:2272-2292: an attack fires when the sequence passes the key of its point).</item>
/// <item>Each range shape is one the collision knows (box 1, cylinder 2, frustum 3, hole cylinder 4, or none).</item>
/// <item>Each effect file the motion and its attacks name (motion, loop, loop keep, loop end, end, splash, tag, hit, arrow,
/// ray) is an effect xml of the data, and each nif it plays is in the effect model archive and loads.</item>
/// <item>Each magic path id is a row of table/magicpath.xml (cubeMagicPathID is only read as a flag, skillattackdata.cpp:579).</item>
/// <item>Each additional effect the level links (actionAdditional / conditionSkill) has that level in the additional table, and
/// its start, keep, stop, invoke and overlap keep effects resolve as above.</item>
/// <item>SP and EP costs are not negative; a combo, change or sub skill id names a skill row.</item>
/// </list>
/// A cause the data set has (a skill, effect, buff or path it names but lacks; a skill whose every level is of a feature that is
/// off) or that the client shares (an attack point no key of its sequence) is listed, not failed.
/// MS2_SKILLTREE_OUT names a file the per-skill rows (tab separated) are appended to.
/// </summary>
[NonParallelizable]
[DataFixture]
public class JobSkillTreeSweepTests
{
    const string EffectArchive = "Resource/Model/Effect";

    sealed record Row(int Job, int Rank, uint Skill, string Via, string Name, int Level, string Kind, int Motions, int Sp, int Ep,
        uint CooldownMs, List<string> Causes);

    [Test, GameData]
    public void EveryJobSkillTreeCastResolves()
    {
        string data = DataSets.Dir();
        var spec = new NifSpec(NifXml());
        using var packs = new PackSet(data);
        var tables = Ms2.Ui.GameTables.Shared(packs, "en");
        var motionRows = new SkillTable(packs);
        var bodies = Bodies.ToDictionary(b => b, b => new BodyKfs(packs, spec, b));
        var effects = new EffectTable(packs);
        var paths = tables.MagicPaths;
        var additional = tables.Additional;
        var names = new GameStrings(packs).Table("skillname", "name");

        var nifs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // nif entry -> null when it loads, else the cause
        string NifCause(string file)
        {
            string entry = file.Replace('\\', '/').ToLowerInvariant();
            if (nifs.TryGetValue(entry, out var c)) return c;
            c = null;
            if (!packs.Exists(EffectArchive, entry)) c = "data:nif-missing";
            else
                try { NifFile.Load(spec, packs.Read(EffectArchive, entry)); }
                catch (Exception ex) { c = "nif-unreadable:" + ex.GetType().Name; }
            return nifs[entry] = c;
        }
        void Effect(List<string> causes, string slot, string file)
        {
            if (string.IsNullOrEmpty(file)) return;
            var parts = effects.Get(file);
            if (parts == null)
            {
                // EffectTable.Get answers null for a file the pack lacks and for one it holds but cannot parse: only the first
                // is a gap of the data set, the second is the port's (the same entry name Get opens)
                string entry = "effect/" + file.Replace('\\', '/').ToLowerInvariant().TrimEnd(' ', '\t', '\n', '\v', '\f', '\r');
                causes.Add(packs.Exists("Xml", entry) ? $"fx-xml-unreadable:{slot}:{file}" : $"data:fx-xml-missing:{slot}:{file}");
                return;
            }
            foreach (var p in parts)
                if (p.TypeId == EffectSkipTable.TypeNif && !string.IsNullOrEmpty(p.FilePath) && NifCause(p.FilePath) is { } nc)
                    causes.Add(nc.StartsWith("data:") ? $"data:fx-{nc[5..]}:{slot}:{file}>{p.FilePath}" : $"fx-{nc}:{slot}:{file}>{p.FilePath}");
        }

        // the job groups and their tree skills (job.xml order), then the skills those combo or change into
        var rows = new List<Row>();
        var jobs = new SortedDictionary<int, List<(JobSkillData Js, uint Id, string Via)>>();
        for (int g = 0; g < 1000; g++)
        {
            if (tables.Skills.Jobs.GetJobData(g) is not { } jd) continue;
            var list = jobs[g] = new();
            var seen = new HashSet<uint>();
            var todo = new Queue<(JobSkillData, uint, string)>();
            foreach (var js in jd.Skills)
            {
                todo.Enqueue((js, js.SkillId, "tree"));
                foreach (var sub in js.SubSkillIds) todo.Enqueue((js, sub, $"sub of {js.SkillId}"));
            }
            while (todo.Count > 0)
            {
                var (js, id, via) = todo.Dequeue();
                if (id == 0 || !seen.Add(id)) continue;
                list.Add((js, id, via));
                if (tables.Skills.GetSkillData(id) is not { } d) continue;
                foreach (var lv in d.Levels)
                {
                    if (lv.Combo.InputSkill != 0) todo.Enqueue((js, lv.Combo.InputSkill, $"combo input of {id}"));
                    if (lv.Combo.OutputSkill != 0) todo.Enqueue((js, lv.Combo.OutputSkill, $"combo output of {id}"));
                    foreach (var c in lv.Change.ChangeSkillId) if (c != 0) todo.Enqueue((js, c, $"change of {id}"));
                }
            }
        }

        foreach (var (g, list) in jobs)
            foreach (var (js, id, via) in list)
            {
                string name = names.TryGetValue(id.ToString(), out var nm) ? nm.Replace('\t', ' ') : "";
                var skill = tables.Skills.GetSkillData(id);
                if (skill == null)
                {
                    rows.Add(new Row(g, js.JobLevel, id, via, name, 0, "-", 0, 0, 0, 0, new() { "data:no-skill-row" }));
                    continue;
                }
                if (!skill.Levels.Any())
                {   // every level is of a feature that is off (e.g. the old job change rows): the table has the skill, not a level
                    rows.Add(new Row(g, js.JobLevel, id, via, name, 0, "off", 0, 0, 0, 0, new() { "data:feature-off" }));
                    continue;
                }
                int max = tables.Skills.MaxLevel(skill);
                foreach (int level in max > 1 ? new[] { 1, max } : new[] { 1 })
                {
                    var causes = new List<string>();
                    var lv = skill.GetLevelData(level);
                    if (lv == null)
                    {
                        rows.Add(new Row(g, js.JobLevel, id, via, name, level, skill.IsPassive ? "passive" : "active", 0, 0, 0, 0, new() { $"no-level-row[{string.Join(",", skill.Levels.Select(l => l.Level))}]" }));
                        continue;
                    }
                    if (lv.Sp < 0 || lv.Ep < 0 || skill.Condition.Sp < 0) causes.Add($"cost-negative:{lv.Sp}/{lv.Ep}/{skill.Condition.Sp}");
                    foreach (var (aid, alv) in lv.Additional)
                    {
                        if (additional.GetLevel(aid, alv) is not { } ad) { causes.Add($"data:buff-missing:{aid}@{alv}"); continue; }
                        Effect(causes, $"buff{aid}.start", ad.StartEffect);
                        Effect(causes, $"buff{aid}.keep", ad.KeepEffect);
                        Effect(causes, $"buff{aid}.stop", ad.StopEffect);
                        Effect(causes, $"buff{aid}.invoke", ad.InvokeEffect);
                        if (ad.OverlapKeep is { } ok)
                            foreach (var (_, file) in ok.Start.Concat(ok.Keep).Concat(ok.End)) Effect(causes, $"buff{aid}.overlap", file);
                    }
                    foreach (uint link in new[] { lv.Combo.InputSkill, lv.Combo.OutputSkill }.Concat(lv.Change.ChangeSkillId))
                        if (link != 0 && tables.Skills.GetSkillData(link) == null) causes.Add($"data:link-missing:{link}");
                    for (int mi = 0; mi < lv.Motions.Count; mi++)
                    {
                        var m = lv.Motions[mi];
                        var fm = motionRows.Motion((int)id, lv.Level, mi);
                        string seq = m.SequenceName ?? "";
                        if (seq.Length != 0)
                            foreach (var (bname, body) in bodies)
                                if (!body.Has(seq)) causes.Add($"seq-missing:{bname}:{seq}");
                        var kf = seq.Length == 0 ? null : bodies["male"].Get(seq) ?? bodies["female"].Get(seq);
                        foreach (var a in m.Attacks)
                        {
                            if (a.Point.Length != 0 && kf != null && !kf.TextKeys.Any(k => k.text == a.Point))
                                causes.Add($"same:point-no-key:{a.Point}@{seq}[{string.Join(",", kf.TextKeys.Select(k => k.text))}]");
                            if (a.Range.Shape is < 0 or > 4) causes.Add($"range-shape:{a.Range.Shape}");
                            if (a.MagicPathId != 0 && paths.Get(a.MagicPathId, 0) == null) causes.Add($"data:magicpath-missing:{a.MagicPathId}");
                            Effect(causes, "hit", a.EffectHit);
                            Effect(causes, "arrow", a.Arrow.Effect);
                            Effect(causes, "arrowRemain", a.Arrow.EffectRemain);
                            Effect(causes, "arrowDestroy", a.Arrow.EffectDestroy);
                            Effect(causes, "targetKeep", a.Arrow.TargetKeepEffect);
                            Effect(causes, "invoke", a.Arrow.EffectInvoke);
                            Effect(causes, "ray", a.Arrow.EffectRay);
                        }
                        if (fm == null) { if (seq.Length != 0) causes.Add("no-motion-row"); continue; }
                        Effect(causes, "motion", fm.MotionEffect);
                        Effect(causes, "loop", fm.LoopEffect);
                        Effect(causes, "loopKeep", fm.LoopKeepEffect);
                        Effect(causes, "loopEnd", fm.LoopEndEffect);
                        Effect(causes, "end", fm.EndEffect);
                        Effect(causes, "splashInvoke", fm.SplashInvokeEffect);
                        Effect(causes, "splashEnd", fm.SplashEndEffect);
                        Effect(causes, "splashCast", fm.SplashDurationCastEffect);
                        if (fm.TagEffects != null) foreach (var (tag, file) in fm.TagEffects) Effect(causes, "tag:" + tag, file);
                    }
                    rows.Add(new Row(g, js.JobLevel, id, via, name, level, skill.IsPassive ? "passive" : "active", lv.Motions.Count, lv.Sp, lv.Ep,
                        lv.CooldownMs, causes.Distinct().ToList()));
                }
            }

        var outPath = Environment.GetEnvironmentVariable("MS2_SKILLTREE_OUT");
        if (!string.IsNullOrEmpty(outPath))
        {
            var sb = new StringBuilder();
            if (!File.Exists(outPath) || new FileInfo(outPath).Length == 0)
                sb.AppendLine("set\tjob\trank\tskill\tvia\tname\tlevel\tkind\tmotions\tsp\tep\tcooldownMs\tverdict\tcauses");
            foreach (var r in rows)
                sb.AppendLine($"{DataSets.Name}\t{r.Job}\t{r.Rank}\t{r.Skill}\t{r.Via}\t{r.Name}\t{r.Level}\t{r.Kind}\t{r.Motions}\t{r.Sp}\t{r.Ep}\t{r.CooldownMs}\t"
                    + $"{Verdict(r)}\t{string.Join(" ", r.Causes)}");
            File.AppendAllText(outPath, sb.ToString());
        }
        var fails = rows.Where(r => Verdict(r) == "FAIL").ToList();
        TestContext.Progress.WriteLine($"{DataSets.Name}: jobs {jobs.Count}, skills {rows.Select(r => r.Skill).Distinct().Count()}, rows {rows.Count}, fails {fails.Count}");
        foreach (var c in rows.SelectMany(r => r.Causes.Select(Kind)).GroupBy(c => c).OrderByDescending(x => x.Count()))
            TestContext.Progress.WriteLine($"  {c.Key} {c.Count()}");
        Assert.That(rows.Count, Is.GreaterThan(500), "the data has job skill trees");
        Assert.That(fails.Select(f => $"{f.Job} {f.Skill} level {f.Level}: {string.Join(" ", f.Causes)}").Take(40), Is.Empty);
    }

    /// <summary>A cause's kind: "data:x" (the data lacks what the row names: a gap of the data set, not of the port), "same:x"
    /// (the client does the same with it: an attack whose point is no key of its sequence never fires, FireAttacksAtPoint),
    /// else the port's.</summary>
    static string Kind(string cause)
    {
        var p = cause.Split(':');
        return p[0] is "data" or "same" ? p[0] + ":" + p[1] : p[0];
    }

    static string Verdict(Row r) =>
        r.Causes.Count == 0 ? "ok" : r.Causes.All(c => c.StartsWith("data:", StringComparison.Ordinal)) ? "DATA"
        : r.Causes.All(c => c.StartsWith("data:", StringComparison.Ordinal) || c.StartsWith("same:", StringComparison.Ordinal)) ? "SAME" : "FAIL";
}
