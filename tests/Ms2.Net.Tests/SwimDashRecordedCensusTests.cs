using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The swim dash in the recordings, counted over every recording of both sets (no sampling): the own client's StateSkill 0x21
/// sends (StateSkill::UseStateSkill @0x1417eb3a0, stateskill.cpp:2056-2068: mode 0, cast id, tick, skill, level, state, elapsed,
/// item), its outbound sync records in StateSwimDash (0x1c, StateSwimDash::vfunc_1, stateswimdash.cpp:243) with the speed
/// measured between two records of one dash (position step over the record ticks), and the own client's skill 0x20 mode 0 casts
/// sent while its last record was StateSwim (0x1b) or StateSwimDash, which StateSkill::FUN_1417ea570 (stateskill.cpp:1813) only
/// sends for a level without a sequence.
/// </summary>
public class SwimDashRecordedCensusTests {
    const int SwimDashSkill = 20000001, StateSwim = 0x1b, StateSwimDash = 0x1c;

    [TestCase("kms2"), TestCase("gms2")]
    public void SwimDashIsCountedInEveryRecording(string set) {
        var profile = set == "gms2" ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
        string root = Environment.GetEnvironmentVariable("MS2_SNIFFS");
        if (string.IsNullOrEmpty(root)) Assert.Ignore("MS2_SNIFFS needed");
        string dir = Path.Combine(root, set + "-sniffs");
        if (!Directory.Exists(dir)) Assert.Ignore($"MS2_SNIFFS has no {set}-sniffs folder");
        int files = 0, stateSends = 0, dashSends = 0, dashRecords = 0, swimRecords = 0, castsInWater = 0, otherSkillOnDashState = 0, dashSkillOnOtherState = 0;
        var subs = new SortedDictionary<int, int>();
        var dashSpeeds = new List<float>();
        var swimSpeeds = new List<float>();
        var ratios = new List<float>();
        var dashMs = new List<int>();
        var otherStates = new SortedDictionary<int, int>();
        var castSkills = new SortedDictionary<int, int>();
        var dashMaps = new SortedDictionary<int, (int N, Vector3S At)>();
        foreach (var path in Directory.GetFiles(dir, "*.msb").OrderBy(p => p)) {
            var f = MsbFile.Read(path);
            if (set == "kms2" && f.Build < 2520) continue;
            files++;
            int last = 0, map = 0;
            (Vector3S Pos, int Tick)? prev = null, prevSwim = null;
            int dashStart = -1, dashEnd = 0;
            float swimRun = 0; int swimN = 0;
            foreach (var p in f.Packets) {
                if (p.ServerToClient) {
                    if (p.Opcode == 0x16 && p.Data.Length >= 5 && p.Data[0] == 0) map = BitConverter.ToInt32(p.Data, 1);
                    continue;
                }
                ushort syncOp = 0x12, skillOp = 0x20, stateSkillOp = 0x21;
                if (p.Opcode == syncOp) {
                    UserSyncOut u;
                    try { u = UserSyncOut.Read(new ByteReader(p.Data), profile); } catch { continue; }
                    foreach (var (rec, tick) in u.Records) {
                        if (rec.State == StateSwim) {
                            swimRecords++;
                            if (prevSwim is { } q && last == StateSwim && tick > q.Tick && tick - q.Tick <= 1000) {
                                float dx = rec.Position.X - q.Pos.X, dy = rec.Position.Y - q.Pos.Y;
                                float v = MathF.Sqrt(dx * dx + dy * dy) / ((tick - q.Tick) / 1000f);
                                if (v > 50) { swimSpeeds.Add(v); swimRun = MathF.Max(swimRun, v); swimN++; }
                            }
                            prevSwim = (rec.Position, tick);
                        }
                        if (rec.State == StateSwimDash && last != StateSwimDash) dashStart = tick;
                        if (rec.State != StateSwimDash && last == StateSwimDash && dashStart >= 0) { dashMs.Add(tick - dashStart); dashStart = -1; }
                        if (rec.State == StateSwimDash) {
                            dashRecords++;
                            dashMaps[map] = dashMaps.TryGetValue(map, out var dm) ? (dm.N + 1, dm.At) : (1, rec.Position);
                            subs[rec.SubState] = subs.GetValueOrDefault(rec.SubState) + 1;
                            if (prev is { } q && last == StateSwimDash && tick > q.Tick && tick - q.Tick <= 1000) {
                                float dx = rec.Position.X - q.Pos.X, dy = rec.Position.Y - q.Pos.Y;
                                float v = MathF.Sqrt(dx * dx + dy * dy) / ((tick - q.Tick) / 1000f);
                                dashSpeeds.Add(v);
                                if (swimN > 0 && v > 50) ratios.Add(v / swimRun);
                            }
                            prev = (rec.Position, tick);
                        }
                        last = rec.State;
                    }
                } else if (p.Opcode == stateSkillOp && p.Data.Length >= 27 && p.Data[0] == 0) {
                    var r = new ByteReader(p.Data);
                    r.ReadByte(); r.ReadLong(); r.ReadInt();
                    int skill = r.ReadInt(); r.ReadShort(); int state = r.ReadInt();
                    stateSends++;
                    if (skill == SwimDashSkill && state == StateSwimDash) dashSends++;
                    else if (state == StateSwimDash) otherSkillOnDashState++;
                    else if (skill == SwimDashSkill) dashSkillOnOtherState++;
                    if (skill != SwimDashSkill || state != StateSwimDash) otherStates[state] = otherStates.GetValueOrDefault(state) + 1;
                } else if (p.Opcode == skillOp && p.Data.Length >= 17 && p.Data[0] == 0 && last is StateSwim or StateSwimDash) {
                    var r = new ByteReader(p.Data);
                    r.ReadByte(); r.ReadLong(); r.ReadInt();
                    int skill = r.ReadInt();
                    castsInWater++;
                    castSkills[skill] = castSkills.GetValueOrDefault(skill) + 1;
                }
            }
        }
        dashSpeeds.Sort(); swimSpeeds.Sort(); ratios.Sort(); dashMs.Sort();
        string Median(List<float> v) => v.Count == 0 ? "-" : $"{v[v.Count / 2]:0} (min {v[0]:0}, max {v[^1]:0}, n {v.Count})";
        TestContext.Out.WriteLine($"{set}: {files} recordings; StateSkill 0x21 mode 0 sends {stateSends}, of them skill {SwimDashSkill} state 0x1c {dashSends}; " +
            $"other states {string.Join(",", otherStates.Select(kv => $"0x{kv.Key:x}x{kv.Value}"))}; sync records state 0x1b {swimRecords}, state 0x1c {dashRecords} " +
            $"(subs {string.Join(",", subs.Select(kv => $"0x{kv.Key:x}x{kv.Value}"))}); dash speed units/s median {Median(dashSpeeds)}; swim speed median {Median(swimSpeeds)}; dash / fastest swim of that recording {(ratios.Count == 0 ? "-" : $"{ratios[ratios.Count / 2]:0.00}")}; dash ms median {(dashMs.Count == 0 ? "-" : $"{dashMs[dashMs.Count / 2]} (min {dashMs[0]}, max {dashMs[^1]}, n {dashMs.Count})")}; " +
            $"skill 0x20 mode 0 casts after a swim record {castsInWater} ({string.Join(",", castSkills.Select(kv => $"{kv.Key}x{kv.Value}"))}); " +
            $"dash records by field {string.Join(",", dashMaps.Select(kv => $"{kv.Key}x{kv.Value.N} first at {kv.Value.At.X} {kv.Value.At.Y} {kv.Value.At.Z}"))}");
        Assert.That(files, Is.GreaterThan(0));
        // the state-skill sends name the swim dash state only for the swim dash skill, and that skill only with that state
        // (the data rows with the other state kinds, climb 0x1d and glide 0x1e, are the other sends)
        Assert.That(otherSkillOnDashState, Is.Zero, "a StateSkill send for the swim dash state came from another skill");
        Assert.That(dashSkillOnOtherState, Is.Zero, "the swim dash skill sent a state other than the swim dash");
    }
}
