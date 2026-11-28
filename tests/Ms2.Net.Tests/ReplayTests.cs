using System.Numerics;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// Plays a recording through ReplayStream, MapleChannel, ClientSession and FieldTracker without waiting and compares what comes out
/// with an independent walk over the recording. MS2_REPLAY names one .msb file (local, never in the repo); skipped when unset.
/// </summary>
public class ReplayTests {
    static MsbFile Recording() {
        string path = Environment.GetEnvironmentVariable("MS2_REPLAY");
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) Assert.Ignore("MS2_REPLAY not set");
        return MsbFile.Read(path);
    }

    [Test] public async Task PositionsMatchTheRecording() {
        var file = Recording();
        var rs = new ReplaySession(file, speed: double.PositiveInfinity);
        await rs.Start();
        Assert.That(rs.Error, Is.Null);

        // independent expectation straight from the recorded packets
        int self = 0; var adds = new List<int>(); var removed = new List<int>();
        var expectPos = new Dictionary<int, Vector3>(); var expectYaw = new Dictionary<int, float>(); var moves = new Dictionary<int, int>();
        var live = new HashSet<int>();
        foreach (var p in file.Packets) {
            if (p.ServerToClient) {
                var r = new ByteReader(p.Data);
                switch (p.Opcode) {
                    case 0x15: self = ServerEnter.Read(r).ObjectId; break;
                    case 0x16: if (RequestFieldEnter.Read(r).Error == 0) { live.Clear(); } break;
                    case 0x17: { var u = FieldAddUser.Read(r); adds.Add(u.ObjectId); live.Add(u.ObjectId); expectPos[u.ObjectId] = u.Position; expectYaw[u.ObjectId] = u.Rotation.Z; moves[u.ObjectId] = 0; break; }
                    case 0x18: { int id = FieldRemoveUser.Read(r).ObjectId; removed.Add(id); live.Remove(id); break; }
                    case 0x1C: case 0x7A: {
                        var s = UserSyncIn.Read(r);
                        if (!live.Contains(s.ObjectId)) break;
                        foreach (var rec in s.Records) { expectPos[s.ObjectId] = rec.Position.ToVector3(); expectYaw[s.ObjectId] = rec.Rotation2 / 10f; moves[s.ObjectId]++; }
                        break;
                    }
                }
            } else if (p.Opcode == 0x12 && self != 0 && live.Contains(self)) {
                foreach (var (rec, _) in UserSyncOut.Read(new ByteReader(p.Data)).Records) { expectPos[self] = rec.Position.ToVector3(); expectYaw[self] = rec.Rotation2 / 10f; moves[self]++; }
            }
        }

        var got = rs.Tracker.Snapshot().ToDictionary(a => a.ObjectId);
        TestContext.Out.WriteLine($"{adds.Count} adds, {removed.Count} removes, {got.Count} players left, {moves.Values.Sum()} moves");
        Assert.That(got.Keys.OrderBy(x => x), Is.EqualTo(live.OrderBy(x => x)));
        foreach (var (id, a) in got) {
            Assert.That(a.Position, Is.EqualTo(expectPos[id]), $"position of {a.Name}");
            Assert.That(a.YawDegrees, Is.EqualTo(expectYaw[id]), $"yaw of {a.Name}");
            Assert.That(a.Moves, Is.EqualTo(moves[id]), $"move count of {a.Name}");
        }
        int ev = rs.Tracker.Events.Count(e => e is UserAddedEvent);
        Assert.That(ev, Is.EqualTo(adds.Count));
        Assert.That(rs.Tracker.Events.Count(e => e is UserRemovedEvent), Is.EqualTo(removed.Count));
        Assert.That(rs.Stream.BytesWrittenByClient, Is.GreaterThan(0)); // the hello answer and keepalives went to the sink
    }

    /// <summary>The pacing on a made-up timeline (no recording needed): each packet is out at (its time - the start offset) / speed
    /// on the playback's clock, client packets included, and a packet already due does not wait.</summary>
    [Test] public async Task PacingReleasesEachPacketAtItsTime() {
        var file = new MsbFile();
        foreach (var (sec, server) in new[] { (0.0, true), (1.0, true), (3.0, false), (3.0, true), (10.0, true) })
            file.Packets.Add(new MsbPacket { Opcode = 0x55, ServerToClient = server, Data = new byte[] { 1, 2, 3 }, Ticks = 1_000_000_000L + (long) (sec * 1e7) });
        double now = 0;
        var waits = new List<double>();
        var stream = new ReplayStream(file, speed: 2, startOffsetSeconds: 2) {
            Clock = () => now, Delay = (d, ct) => { waits.Add(d.TotalSeconds); now += d.TotalSeconds; return Task.CompletedTask; },
        };
        var out_ = new List<(double played, double at, bool server)>();
        stream.ClientPacket += p => out_.Add((stream.PlayedSeconds, now, false));
        var buf = new byte[4096];
        int frames = 0;
        while (await stream.ReadAsync(buf) > 0)
            if (frames++ > 0) out_.Add((stream.PlayedSeconds, now, true));   // the first frame is the handshake
        Assert.That(out_, Is.EqualTo(new[] { (0.0, 0.0, true), (1.0, 0.0, true), (3.0, 0.5, false), (3.0, 0.5, true), (10.0, 4.0, true) }));
        Assert.That(waits, Is.EqualTo(new[] { 0.5, 3.5 }), "a wait only for a packet not yet due, and only to its time");
    }

    [Test] public async Task PacedPlaybackReleasesPacketsAtRecordedTimes() {
        var file = Recording();
        // the playback's own clock: a wait moves it on by exactly the wait, so the pacing is checked without waiting
        double now = 0; int waits = 0, early = 0, packets = 0;
        ReplaySession rs = null;
        rs = new ReplaySession(file, speed: 50, startOffsetSeconds: 5, clock: () => Volatile.Read(ref now),
            delay: (d, ct) => { Assert.That(d, Is.GreaterThan(TimeSpan.Zero)); Volatile.Write(ref now, now + d.TotalSeconds); waits++; return Task.CompletedTask; });
        rs.Session.PacketReceived += p => {   // a packet is never out before its time (now only grows, so a read ahead is fine)
            packets++;
            if (Volatile.Read(ref now) < Math.Max(0, rs.Stream.PlayedSeconds - 5) / 50 - 1e-9) early++;
        };
        await rs.Start();
        Assert.That(rs.Error, Is.Null);
        double rec = rs.Stream.Duration - 5;
        TestContext.Out.WriteLine($"recording {rs.Stream.Duration:F1}s played in {now:F2}s of playback time at x50 from 5s, {waits} waits");
        Assert.That(packets, Is.GreaterThan(0));
        Assert.That(early, Is.Zero, "packets out before their recorded time");
        Assert.That(waits, Is.GreaterThan(0));
        Assert.That(now, Is.EqualTo(rec / 50).Within(1e-9), "the last packet waits for its time and no longer");
    }

    [Test] public async Task NpcPositionsMatchTheRecording() {
        var file = Recording();
        string data = Environment.GetEnvironmentVariable("MS2_DATA");
        if (string.IsNullOrEmpty(data)) Assert.Ignore("MS2_DATA not set (the npc table decides the packet layout)");
        using var packs = new Ms2.Formats.Pack.PackSet(data);
        var table = new Ms2.Formats.World.NpcTable(packs);
        NpcLayout Layout(int id) { var r = table.Find(id); return r == null ? default : new NpcLayout(r.IsBoss, r.HasDamagedHpBarTag); }
        var rs = new ReplaySession(file, speed: double.PositiveInfinity, npcLayout: Layout);
        await rs.Start();
        Assert.That(rs.Error, Is.Null);

        var live = new Dictionary<int, (int npc, Vector3 pos, float yaw, int moves)>();
        int adds = 0;
        foreach (var p in file.Packets.Where(p => p.ServerToClient)) {
            var r = new ByteReader(p.Data);
            switch (p.Opcode) {
                case 0x16: if (RequestFieldEnter.Read(r).Error == 0) live.Clear(); break;
                case 0x55: { var n = FieldAddNpc.Read(r, Layout); live[n.ObjectId] = (n.NpcId, n.Position, n.Rotation.Z, 0); adds++; break; }
                case 0x56: live.Remove(NpcObjectId.Read(r).ObjectId); break;
                case 0x58: {
                    var c = NpcControl.Read(r, id => live.TryGetValue(id, out var st) && Layout(st.npc).IsBoss);
                    foreach (var b in c.Blocks) if (live.TryGetValue(b.ObjectId, out var st)) live[b.ObjectId] = (st.npc, b.Position.ToVector3(), b.RotationZ, st.moves + 1);
                    break;
                }
            }
        }
        var got = rs.Tracker.NpcSnapshot().ToDictionary(n => n.ObjectId);
        TestContext.Out.WriteLine($"{adds} npc adds, {got.Count} npcs left, {got.Values.Sum(n => n.Moves)} moves");
        Assert.That(got.Keys.OrderBy(x => x), Is.EqualTo(live.Keys.OrderBy(x => x)));
        foreach (var (id, n) in got) {
            Assert.That(n.Position, Is.EqualTo(live[id].pos), $"npc {id} position");
            Assert.That(n.YawDegrees, Is.EqualTo(live[id].yaw), $"npc {id} yaw");
            Assert.That(n.Moves, Is.EqualTo(live[id].moves), $"npc {id} moves");
        }
        Assert.That(rs.Tracker.Events.Count(e => e is NpcAddedEvent), Is.EqualTo(adds));
    }
}
