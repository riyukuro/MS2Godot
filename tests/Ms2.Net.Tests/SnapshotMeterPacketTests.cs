using Maple2.PacketLib.Tools;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The extended dialect's meter packet (0xE010) both ways: the snapshot, the breakdown and its sums, the bodies that are ignored
/// whole, and that no stock connection has a number for what is sent.</summary>
public class SnapshotMeterPacketTests {
    static byte[] Bytes(Action<ByteWriter> write) { var w = new ByteWriter(); write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    static void Line(ByteWriter w, MeterLine l) {
        w.WriteLong(l.Damage); w.WriteLong(l.PerSecond); w.Write(l.Share); w.Write(l.Accuracy); w.Write(l.Critical); w.WriteInt(l.Hits); w.WriteInt(l.Misses);
        w.WriteLong(l.RaidDamage); w.WriteLong(l.RaidPerSecond); w.WriteLong(l.OwnDamage);
    }

    static byte[] Snapshot(byte dialog, int fight, byte ended, int dungeon, int gain, params MeterMember[] rows) => Bytes(w => {
        w.WriteByte(MeterSnapshot.Kind); w.WriteByte(dialog); w.WriteInt(fight); w.WriteByte(ended); w.WriteInt(dungeon); w.WriteInt(gain); w.Write((ushort) rows.Length);
        foreach (var r in rows) {
            w.WriteLong(r.CharacterId); Line(w, r.All); Line(w, r.Boss); w.WriteLong(r.Taken); w.WriteLong(r.Exp); w.WriteLong(r.Meso); w.WriteInt(r.Kills);
            w.WriteLong(r.HealSelf); w.WriteLong(r.HealOther); w.Write(r.HealShare); w.Write(r.HealCritical); w.WriteInt(r.HealTicks);
        }
    });

    static readonly MeterLine All = new(5_000_000_000, 41_000_000, 6000, 9500, 4000, 380, 20, 5_600_000_000, 46_000_000, 4_500_000_000), Boss = new(3_000, 30, 10000, 10000, 0, 3, 0, 3_000, 30, 2_000);
    static readonly MeterMember A = new(700001, All, Boss, 81, 82, 83, 84, 85, 86, 87, 88, 89), B = new(700002, default, default, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    [Test] public void ASnapshotHasItsRowsInOrder([Values] MeterDialog dialog) {
        var s = new MeterSnapshot();
        Assert.That(s.Read(Snapshot((byte) dialog, 122_000, 1, 23000001, 90_000, A, B)), Is.True);
        Assert.That((s.Dialog, s.FightMs, s.Ended, s.DungeonId, s.GainMs), Is.EqualTo((dialog, 122_000, true, 23000001, 90_000)));
        Assert.That(s.Rows.ToArray(), Is.EqualTo(new[] { A, B }));
        Assert.That(s.Read(Snapshot((byte) dialog, 0, 0, 0, 0)), Is.True, "nobody has fought yet");
        Assert.That((s.Count, s.Ended), Is.EqualTo((0, false)));
    }

    [Test] public void AMalformedSnapshotLeavesTheLastOne() {
        var s = new MeterSnapshot();
        var whole = Snapshot(0, 5, 0, 0, 5, A, B);
        Assert.That(s.Read(whole), Is.True);
        var bad = new List<byte[]> { Array.Empty<byte>(), (byte[]) [.. Snapshot(0, 9, 0, 0, 9, B), 0], Snapshot(2, 9, 0, 0, 9, B), Snapshot(0, 9, 2, 0, 9, B), Snapshot(0, -1, 0, 0, 9, B), Snapshot(0, 9, 0, 0, -1, B) };
        for (int n = 0; n < whole.Length; n++) bad.Add(whole[..n]);
        foreach (var l in new[] { All with { Damage = -1 }, All with { PerSecond = -1 }, All with { Share = 10001 }, All with { Accuracy = 10001 }, All with { Critical = 10001 }, All with { Hits = -1 }, All with { Misses = -1 },
            All with { RaidDamage = -1, OwnDamage = -2 }, All with { RaidPerSecond = -1 }, All with { OwnDamage = -1 }, All with { OwnDamage = All.Damage + 1 }, All with { RaidDamage = All.OwnDamage - 1 } })
            bad.AddRange([Snapshot(0, 9, 0, 0, 9, B, A with { All = l }), Snapshot(0, 9, 0, 0, 9, B, A with { Boss = l })]);
        foreach (var r in new[] { A with { CharacterId = 0 }, A with { Taken = -1 }, A with { Exp = -1 }, A with { Meso = -1 }, A with { Kills = -1 }, A with { HealSelf = -1 }, A with { HealOther = -1 }, A with { HealShare = 10001 }, A with { HealCritical = 10001 }, A with { HealTicks = -1 } })
            bad.Add(Snapshot(0, 9, 0, 0, 9, B, r));
        foreach (var body in bad) Assert.That(s.Read(body), Is.False, Convert.ToHexString(body));
        Assert.That(s.FightMs, Is.EqualTo(5));
        Assert.That(s.Rows.ToArray(), Is.EqualTo(new[] { A, B }));
        Assert.That(s.Read(Snapshot(0, 1, 0, 0, 1, Enumerable.Repeat(A, MeterSnapshot.Most).ToArray())), Is.True);
        Assert.That(s.Read(Snapshot(0, 1, 0, 0, 1, Enumerable.Repeat(A, MeterSnapshot.Most + 1).ToArray())), Is.False);
    }

    /// <summary>One comes several times a second for as long as the meter is open.</summary>
    [Test] public void ReadingTheNextSnapshotAllocatesNothing() {
        var s = new MeterSnapshot();
        var body = Snapshot(0, 5, 0, 0, 5, Enumerable.Repeat(A, 10).ToArray());
        for (int i = 0; i < 200; i++) s.Read(body);
        long bytes = Alloc.Least(() => { for (int i = 0; i < 100; i++) s.Read(body); });
        Assert.That(bytes, Is.Zero);
    }

    static byte[] Breakdown(MeterQuestion q, long total, params (long Total, MeterPiece[] Entries, long Other)[] sections) => Bytes(w => {
        w.WriteByte(MeterBreakdown.Kind); w.WriteByte((byte) q.Dialog); w.WriteLong(q.CharacterId); w.WriteBool(q.BossOnly); w.WriteByte((byte) q.View); w.WriteInt(60_000); w.WriteLong(total); w.WriteLong(total / 60);
        foreach (var s in sections) {
            w.WriteLong(s.Total); w.WriteByte((byte) s.Entries.Length);
            foreach (var e in s.Entries) { w.WriteByte((byte) e.Source); w.WriteInt(e.Id); w.WriteLong(e.Amount); }
            w.WriteLong(s.Other);
        }
    });

    static readonly MeterPiece Skill = new(MeterSource.Skill, 10200011, 500), Buff = new(MeterSource.Buff, 10200141, 120), Pet = new(MeterSource.Pet, 60000001, 80), Kill = new(MeterSource.KillHeal, 0, 40);
    static MeterQuestion Ask(MeterTopic view) => new(MeterDialog.Party, 700001, true, view);

    [Test] public void ABreakdownHasTheSectionsOfItsView() {
        Assert.That(MeterBreakdown.TryRead(Breakdown(Ask(MeterTopic.Damage), 600, (600, [Skill, Pet], 20), (120, [Buff], 0)), out var m), Is.True);
        Assert.That((m.Question, m.FightMs, m.Total, m.PerSecond, m.Sections.Length), Is.EqualTo((Ask(MeterTopic.Damage), 60_000, 600L, 10L, 2)));
        Assert.That(m.Sections[0].Entries, Is.EqualTo(new[] { Skill, Pet }));
        Assert.That((m.Sections[0].Other, m.Sections[1].Total), Is.EqualTo((20L, 120L)));
        Assert.That(MeterBreakdown.TryRead(Breakdown(Ask(MeterTopic.OwnDamage), 580, (580, [Skill, Pet], 0)), out m), Is.True);
        Assert.That(m.Sections, Has.Length.EqualTo(1));
        Assert.That(MeterBreakdown.TryRead(Breakdown(Ask(MeterTopic.RaidDamage), 620, (500, [Skill], 0), (120, [Buff], 0)), out _), Is.True);
        Assert.That(MeterBreakdown.TryRead(Breakdown(Ask(MeterTopic.Healing), 60, (45, [Kill], 5), (15, [], 15)), out _), Is.True);
    }

    /// <summary>What the numbers of a dungeon and of an entry can be is not known, so none of them costs the player the count.</summary>
    [Test] public void AnyIdIsTaken([Values(int.MinValue, -1, 0, int.MaxValue)] int id) {
        var s = new MeterSnapshot();
        Assert.That(s.Read(Snapshot(0, 9, 0, id, 9, B)), Is.True);
        Assert.That((s.DungeonId, s.Count), Is.EqualTo((id, 1)));
        foreach (var source in Enum.GetValues<MeterSource>()) {
            Assert.That(MeterBreakdown.TryRead(Breakdown(Ask(MeterTopic.OwnDamage), 500, (500, [new(source, id, 500)], 0)), out var m), Is.True);
            Assert.That(m.Sections[0].Entries[0].Id, Is.EqualTo(id));
        }
    }

    [Test] public void ABreakdownWhoseSumsDoNotFitIsIgnored() {
        (string Why, byte[] Body)[] bad = [
            ("the first section is not the total", Breakdown(Ask(MeterTopic.Damage), 600, (500, [Skill], 0), (100, [], 100))),
            ("a part above the total", Breakdown(Ask(MeterTopic.Damage), 600, (600, [Skill], 100), (601, [], 601))),
            ("entries above their section", Breakdown(Ask(MeterTopic.OwnDamage), 400, (400, [Skill], -100))),
            ("the rest is not what is left", Breakdown(Ask(MeterTopic.OwnDamage), 600, (600, [Skill], 99))),
            ("sections below the total", Breakdown(Ask(MeterTopic.RaidDamage), 621, (500, [Skill], 0), (120, [Buff], 0))),
            ("sections above the total", Breakdown(Ask(MeterTopic.Healing), 619, (500, [Skill], 0), (120, [Buff], 0))),
            ("sums that run over", Breakdown(Ask(MeterTopic.RaidDamage), long.MaxValue, (long.MaxValue, [], long.MaxValue), (long.MaxValue, [], long.MaxValue))),
            ("one section too few", Breakdown(Ask(MeterTopic.Damage), 500, (500, [Skill], 0))),
            ("one section too many", Breakdown(Ask(MeterTopic.OwnDamage), 500, (500, [Skill], 0), (0, [], 0))),
            ("an unknown source", Breakdown(Ask(MeterTopic.OwnDamage), 500, (500, [Skill with { Source = (MeterSource) 4 }], 0))),
            ("a negative amount", Breakdown(Ask(MeterTopic.OwnDamage), 500, (500, [Skill with { Amount = -1 }], 501))),
            ("an unknown view", Breakdown(Ask((MeterTopic) 4), 500, (500, [Skill], 0), (0, [], 0))),
            ("an unknown dialog", Breakdown(Ask(MeterTopic.OwnDamage) with { Dialog = (MeterDialog) 2 }, 500, (500, [Skill], 0))),
            ("nobody", Breakdown(Ask(MeterTopic.OwnDamage) with { CharacterId = 0 }, 500, (500, [Skill], 0))),
        ];
        foreach (var (why, body) in bad) Assert.That(MeterBreakdown.TryRead(body, out _), Is.False, why);
    }

    [Test] public void AShortAndALongBreakdownAreIgnored() {
        var whole = Breakdown(Ask(MeterTopic.Damage), 600, (600, [Skill, Pet], 20), (120, [Buff], 0));
        for (int n = 0; n < whole.Length; n++) Assert.That(MeterBreakdown.TryRead(whole.AsSpan(0, n), out _), Is.False, $"{n} of {whole.Length}");
        Assert.That(MeterBreakdown.TryRead([.. whole, 0], out _), Is.False);
    }

    [Test] public void ARequestIsItsCommandAndItsQuestion() {
        foreach (byte command in new[] { MeterRequest.Open, MeterRequest.Close, MeterRequest.Reset })
            Assert.That(Bytes(new MeterRequest(command, MeterDialog.Solo).Write), Is.EqualTo(new byte[] { command, 1 }));
        Assert.That(Bytes(new MeterBreakdownRequest(new(MeterDialog.Party, 0x0102030405, true, MeterTopic.Healing)).Write), Is.EqualTo(new byte[] { 3, 0, 5, 4, 3, 2, 1, 0, 0, 0, 1, 3 }));
    }

    /// <summary>What only that server knows has no number on another's connection, so it cannot be sent there.</summary>
    [Test] public void OnlyAnExtendedConnectionHasANumberForIt() {
        IOutPacket[] all = [new MeterRequest(MeterRequest.Open, MeterDialog.Party), new MeterBreakdownRequest(Ask(MeterTopic.Damage))];
        foreach (var packet in all) {
            Assert.That(ProtocolProfile.Gms2Extended.Number(packet.Op), Is.EqualTo(DialectExtension.MeterOp));
            foreach (var p in new[] { ProtocolProfile.Gms2, ProtocolProfile.Kms2525 }) Assert.That(p.Has(packet.Op), Is.False, p.Name);
        }
    }
}
