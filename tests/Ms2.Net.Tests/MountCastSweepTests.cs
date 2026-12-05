using System.Numerics;
using System.Text;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using Ms2Godot.Movement;
using NUnit.Framework;
using static Ms2.Net.Tests.SkillSequenceSweepTests;

namespace Ms2.Net.Tests;

/// <summary>
/// Every skill castable while riding, on the mount kfms it runs on: the skills of every riding row's skill set (basic
/// skillSetID, the set MyPC::vfunc_120 adds, mypc.cpp:3301) on that row's kfm for both rider genders (Ridee::FUN_1417043a0,
/// kfm2 for gender 0), as another PC's cast is played:
/// <list type="bullet">
/// <item>MyPC::FUN_141525580 (mypc.cpp:2434-2470): a skill IsUnrideOnUse rides off and is refused, so it never runs on the
/// mount (<see cref="SkillUseCheck"/>); the rest are cast while seated.</item>
/// <item>PlayCastStartEffect's vfunc_59(0x10) (stateskill.cpp:1825-1827) is PCBase::vfunc_59 (pcbase.cpp:1107-1110): a PC in
/// StateRide hands it to its ridee, whose manager enters StateSkill with the rider's record (Ridee::vfunc_103,
/// ridee.cpp:1000-1006); FUN_1417f0940 (:2206-2251) plays each motion's sequence on the ridee's own model, its keys and end
/// drive the ridee's state as a PC's, and the last motion's end takes the mount back to StateIdle (FUN_1417ee120). The rider
/// stays in StateRide the whole cast.</item>
/// </list>
/// The rider and the mount are the port's <see cref="RemotePcStates"/> (the mount with the ridee set), driven frame by frame
/// as <see cref="SkillSequenceSweepTests"/> drives another PC, with the mount's sequences loaded as Mount.LoadSequence loads
/// them. The order checked is <see cref="SkillSequenceSweepTests.Expected"/>'s on the mount's kfs. MS2_MOUNTCAST_OUT names a
/// file the table is written to.
/// </summary>
[NonParallelizable]
[DataFixture]
public class MountCastSweepTests
{
    const float Dt = 1f / 60f;
    const float StuckSeconds = 60f;
    const double KeysFromStart = Ms2.Net.Replay.SkillMotion.KeysFromStart;
    static readonly string[] ModelArchives = { "Resource/Model/Npc", "Resource/Model/Map", "Resource/Model/Item", "Resource/Model/Effect" };

    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    [GameData]
    public void EveryRideSkillPlaysOnTheMountWithTheRiderSeated(string env)
    {
        var spec = new NifSpec(NifXml());
        using var packs = new PackSet(DataSets.DirOf(env));
        var tables = Ms2.Ui.GameTables.Shared(packs, "en");
        var rows = new SkillTable(packs);
        var rideIds = packs.List("Xml").Where(e => e.StartsWith("riding/") && e.Count(c => c == '/') == 1 && e.EndsWith(".xml"))
            .Select(e => int.TryParse(e[7..^4], out var id) ? id : -1).Where(id => id > 0).OrderBy(id => id).ToList();
        var mounts = new Dictionary<string, BodyKfs>(StringComparer.OrdinalIgnoreCase);
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int withSet = 0, noSetRow = 0, kfms = 0, unride = 0, noData = 0, noSeq = 0, played = 0;
        var missing = new List<string>();
        var fails = new List<string>();
        var table = new StringBuilder();
        foreach (int rid in rideIds)
        {
            RideData d;
            try { d = RideData.Load(packs, rid); } catch (Exception) { continue; }
            if (d == null || string.IsNullOrEmpty(d.Kfm) || d.SkillSetId == 0) continue;
            withSet++;
            if (tables.SkillSets.Get(d.SkillSetId) is not { } set) { noSetRow++; continue; }
            foreach (int gender in new[] { 0, 1 })
            {
                string name = d.KfmFor(gender).ToLowerInvariant() + ".kfm";
                if (!mounts.TryGetValue(name, out var body))
                {
                    string archive = null, entry = null;
                    foreach (var a in ModelArchives)
                        if (packs.FindByFileName(a, name) is { } e) { archive = a; entry = e; break; }
                    body = entry == null ? null : BodyKfs.Mount(packs, spec, archive, entry, KfmFile.Load(packs.Read(archive, entry)));
                    mounts[name] = body;
                    if (body != null) kfms++;
                }
                if (body == null) continue;
                foreach (int sid in set.SkillIds)
                {
                    var skill = tables.Skills.Skills.GetSkillData((uint)sid);
                    if (skill == null) { if (done.Add($"nodata {sid}")) noData++; continue; }
                    foreach (var lr in rows.Levels(sid))
                    {
                        var level = skill.GetLevelData(lr.Level);
                        if (level == null) continue;
                        string sig = string.Join("|", level.Motions.Select(m => $"{m.SequenceName}/{m.SequenceSpeed}/{m.LoopCount}"));
                        if (!done.Add($"{name} {sid} {sig}")) continue;
                        // MyPC::FUN_141525580 with a ridee: an unride skill rides off and is refused
                        var r = new CastRecord { Skill = skill, Level = level, Motion = 0, CastId = 1 };
                        if (SkillUseCheck.Check(r, new UseCheckWorld { Riding = true }, out _) == SkillUseCheck.Result.RideOff) { unride++; continue; }
                        if (!level.HasSequenceName) { noSeq++; continue; }
                        var exp = string.Join(" ", Expected(skill, level, body, false));
                        var (got, riderLeft) = Riding(level, sid, rows, body);
                        string gotText = string.Join(" ", got);
                        if (exp.Contains("missing:")) missing.Add($"{rid} {name} {sid} level {level.Level}: {exp}");
                        else played++;
                        bool ok = exp == gotText && riderLeft == null;
                        if (!ok) fails.Add($"{rid} {name} {sid} level {level.Level}: expected {exp} / played {gotText}{(riderLeft != null ? " / rider left the ride: " + riderLeft : "")}");
                        table.AppendLine($"| {rid} | {name} | {sid} | {level.Level} | {exp} | {gotText} | {(ok ? "ok" : "FAIL")} |");
                    }
                }
            }
        }
        string summary = $"{env}: riding rows with a skill set {withSet} (no set row {noSetRow}), mount kfms {kfms}, castable levels played {played}, " +
            $"unride skills refused {unride}, no data {noData}, no sequence {noSeq}, sequences missing on the mount {missing.Count}, fails {fails.Count}";
        TestContext.WriteLine(summary);
        foreach (var m in missing) TestContext.WriteLine("  missing " + m);
        foreach (var f in fails.Take(40)) TestContext.WriteLine("  FAIL " + f);
        var outPath = Environment.GetEnvironmentVariable("MS2_MOUNTCAST_OUT");
        if (!string.IsNullOrEmpty(outPath))
            File.AppendAllText(outPath, $"# {summary}\n| ride | kfm | skill | level | expected | played | verdict |\n|---|---|---|---|---|---|---|\n{table}\n");
        Assert.That(played, Is.GreaterThan(0), "no ride skill was played");
        Assert.That(fails, Is.Empty, summary);
    }

    /// <summary>One cast of a level by a seated PC, as RemoteLayer.PlayCast plays it on the rider's ridee (RemotePc.CastBody):
    /// each motion's Cast on the rider, its sequence on the mount from 0, the mount's keys and end to the mount's state. The
    /// first frame the rider is not in StateRide is returned.</summary>
    static (List<string> Out, string RiderLeft) Riding(SkillLevelData level, int skillId, SkillTable rows, BodyKfs body)
    {
        var riderPc = new Pc();
        var pc = new Pc();
        var rider = new RemotePcStates(riderPc);
        var sm = new RemotePcStates(pc, ridee: true);
        rider.Spawn(); sm.Spawn();
        rider.RideOn(sm, 100, 100);
        sm.ChangeState(RemotePcStates.StateIdle);
        pc.Out.Clear();   // the mount's spawn fall (StateFall asks for the set name first) is not part of the cast
        string left = null;
        void CheckRider(string at) { if (left == null && rider.Cur != RemotePcStates.StateRide) left = $"{at}: state {rider.Cur}"; }
        int count = rows.MotionCount(skillId, level.Level);
        for (int m = 0; m < count; m++)
        {
            var mo = rows.Motion(skillId, level.Level, m);
            if (string.IsNullOrEmpty(mo?.SequenceName)) { pc.Out.Add("noseq"); return (pc.Out, left); }
            var kf = body.Get(mo.SequenceName);
            if (kf == null) { pc.Out.Add("missing:" + mo.SequenceName); return (pc.Out, left); }
            float speed = m < level.Motions.Count ? Math.Max(level.Motions[m].SequenceSpeed, 0.1f) : 1f;
            rider.Cast(skillId, rows.ChargingSkill(skillId, level.Level), Vector3.Zero, 0f, 0, "", m, count, speed, mo.LoopCount, mo.AttackPoints);
            CheckRider($"motion {m} cast");
            if (sm.Cur != RemotePcStates.StateSkill) { pc.Out.Add($"mount-state:{sm.Cur}"); return (pc.Out, left); }
            pc.Kf = kf; pc.Pos = 0; pc.LastPos = KeysFromStart; pc.Rate = speed;
            pc.Out.Add("play:" + mo.SequenceName.ToLowerInvariant());
            bool ended = false;
            for (float t = 0; t < StuckSeconds; t += Dt)
            {
                pc.Pos = Math.Min(pc.Pos + Dt * pc.Rate, kf.Duration);
                bool finished = pc.Pos >= kf.Duration;
                pc.Seeked = false;
                double from = pc.LastPos, to = pc.Pos;
                foreach (var (kt, key) in kf.TextKeys)
                    if (from < kt && kt <= to && sm.Cur == RemotePcStates.StateSkill) sm.CastTextKey(key, (float)kt);
                pc.LastPos = pc.Seeked ? KeysFromStart : pc.Pos;
                if (finished && !pc.Seeked && sm.Cur == RemotePcStates.StateSkill) sm.CastSequenceEnded();
                rider.Update(Dt);
                sm.Update(Dt);
                CheckRider($"motion {m} at {t:0.00}");
                if (sm.Cur != RemotePcStates.StateSkill)
                {
                    pc.Out.Add("end");
                    if (sm.Cur != RemotePcStates.StateIdle) pc.Out.Add($"mount-state:{sm.Cur}");
                    return (pc.Out, left);
                }
                if (finished && !pc.Seeked && sm.CastRepeat <= 0) { ended = true; break; }
            }
            if (!ended) { pc.Out.Add("held-no-timer"); return (pc.Out, left); }
            pc.Out.Add("next");
        }
        if (sm.Cur == RemotePcStates.StateSkill) pc.Out.Add("held");
        return (pc.Out, left);
    }
}
