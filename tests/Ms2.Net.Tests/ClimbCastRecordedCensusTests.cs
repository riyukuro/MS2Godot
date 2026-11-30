using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// Casts from the climbing states in the recordings, counted over every recording of both sets (no sampling): the own client's
/// skill 0x20 mode 0 casts (StateSkill::FUN_1417ebc00 @0x1417ebc00, stateskill.cpp:2079-2124) and StateSkill 0x21 mode 0 sends,
/// by the state of the own client's last outbound sync record before them (ladder 8, rope 9, climb 0x1d, glide 0x1e, hold 0x20:
/// PC::SetStateMgr, pc.cpp:672-688), and the state of the first sync record after each cast. StateLadder::vfunc_8
/// (stateladder.cpp:246-248) and StateRope::vfunc_8 (statemanager.cpp:1342-1344) poll State::vfunc_8 (state.cpp:634-639) like
/// the walk does, so a cast there is sent and the skill state 0x10 follows (MyPC::vfunc_102, mypc.cpp:1205-1213).
/// </summary>
public class ClimbCastRecordedCensusTests {
    const int Ladder = 8, Rope = 9, Climb = 0x1d, Glide = 0x1e, Hold = 0x20;
    static readonly int[] Watched = { Ladder, Rope, Climb, Glide, Hold };

    [TestCase("kms2"), TestCase("gms2")]
    public void CastsFromTheClimbStatesAreCountedInEveryRecording(string set) {
        var profile = set == "gms2" ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
        string root = Environment.GetEnvironmentVariable("MS2_SNIFFS");
        if (string.IsNullOrEmpty(root)) Assert.Ignore("MS2_SNIFFS needed");
        string dir = Path.Combine(root, set + "-sniffs");
        if (!Directory.Exists(dir)) Assert.Ignore($"MS2_SNIFFS has no {set}-sniffs folder");
        int files = 0;
        var records = new SortedDictionary<int, int>();
        var casts = new SortedDictionary<int, int>();
        var stateSends = new SortedDictionary<int, int>();
        var after = new SortedDictionary<(int From, int To), int>();
        var skills = new SortedDictionary<(int State, int Skill), int>();
        var gaps = new SortedDictionary<int, List<int>>();
        foreach (var path in Directory.GetFiles(dir, "*.msb").OrderBy(p => p)) {
            var f = MsbFile.Read(path);
            if (set == "kms2" && f.Build < 2520) continue;
            files++;
            int last = 0, lastTick = 0, pendingFrom = -1;
            foreach (var p in f.Packets) {
                if (p.ServerToClient) continue;
                if (p.Opcode == 0x12) {
                    UserSyncOut u;
                    try { u = UserSyncOut.Read(new ByteReader(p.Data), profile); } catch { continue; }
                    foreach (var (rec, tick) in u.Records) {
                        if (Array.IndexOf(Watched, rec.State) >= 0) records[rec.State] = records.GetValueOrDefault(rec.State) + 1;
                        if (pendingFrom >= 0) {
                            after[(pendingFrom, rec.State)] = after.GetValueOrDefault((pendingFrom, rec.State)) + 1;
                            pendingFrom = -1;
                        }
                        last = rec.State;
                        lastTick = rec.Gms2ServerTick ?? tick;
                    }
                } else if (p.Opcode == 0x20 && p.Data.Length >= 17 && p.Data[0] == 0 && Array.IndexOf(Watched, last) >= 0) {
                    var r = new ByteReader(p.Data);
                    r.ReadByte(); r.ReadLong(); int tick = r.ReadInt();
                    int skill = r.ReadInt();
                    casts[last] = casts.GetValueOrDefault(last) + 1;
                    skills[(last, skill)] = skills.GetValueOrDefault((last, skill)) + 1;
                    if (!gaps.TryGetValue(last, out var g)) gaps[last] = g = new List<int>();
                    g.Add(tick - lastTick);
                    pendingFrom = last;
                } else if (p.Opcode == 0x21 && p.Data.Length >= 27 && p.Data[0] == 0 && Array.IndexOf(Watched, last) >= 0) {
                    var r = new ByteReader(p.Data);
                    r.ReadByte(); r.ReadLong(); r.ReadInt();
                    int skill = r.ReadInt(); r.ReadShort(); int state = r.ReadInt();
                    stateSends[last] = stateSends.GetValueOrDefault(last) + 1;
                    skills[(last, -state)] = skills.GetValueOrDefault((last, -state)) + 1;
                }
            }
        }
        string Gap(int s) {
            if (!gaps.TryGetValue(s, out var g) || g.Count == 0) return "-";
            g.Sort();
            return $"{g[g.Count / 2]} ms (min {g[0]}, max {g[^1]})";
        }
        foreach (int s in Watched)
            TestContext.Out.WriteLine($"{set} state 0x{s:x}: {records.GetValueOrDefault(s)} sync records, {casts.GetValueOrDefault(s)} skill 0x20 casts " +
                $"(record-to-cast gap median {Gap(s)}), {stateSends.GetValueOrDefault(s)} StateSkill 0x21 sends; next state " +
                $"{string.Join(",", after.Where(kv => kv.Key.From == s).Select(kv => $"0x{kv.Key.To:x}x{kv.Value}"))}; skills " +
                $"{string.Join(",", skills.Where(kv => kv.Key.State == s).OrderByDescending(kv => kv.Value).Take(12).Select(kv => kv.Key.Skill < 0 ? $"state0x{-kv.Key.Skill:x}x{kv.Value}" : $"{kv.Key.Skill}x{kv.Value}"))}");
        TestContext.Out.WriteLine($"{set}: {files} recordings");
        Assert.That(files, Is.GreaterThan(0));
    }
}
