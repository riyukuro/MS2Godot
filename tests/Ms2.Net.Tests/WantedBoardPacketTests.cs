using System.Buffers.Binary;
using Maple2.PacketLib.Tools;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The extended dialect's wanted board packet (0xE00F) both ways: its kinds, the bodies that are ignored whole, and that no stock
/// connection has a number for what is sent.</summary>
public class WantedBoardPacketTests {
    static byte[] Bytes(Action<ByteWriter> write) { var w = new ByteWriter(); write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    static byte[] Board(byte kind, int seconds, params WantedNotice[] notices) => Bytes(w => {
        w.WriteByte(kind); w.WriteInt(seconds); w.WriteByte((byte) notices.Length);
        foreach (var n in notices) { w.WriteInt(n.QuestId); w.WriteByte((byte) n.State); w.WriteInt(n.Progress); w.WriteInt(n.Goal); w.WriteInt(n.BossMapId); w.WriteInt(n.BossSpawnSeconds); }
    });

    static readonly WantedNotice A = new(96000001, WantedState.InProgress, 12, 30, 0, 0), B = new(96000401, WantedState.Open, 0, 1, 2000422, 4210);

    [Test] public void ABoardHasItsNoticesInOrder([Values(WantedBoardMessage.Open, WantedBoardMessage.Update)] byte kind) {
        Assert.That(WantedBoardMessage.TryRead(Board(kind, 18000, A, B), out var m), Is.True);
        Assert.That((m.Kind, m.NextSeconds), Is.EqualTo((kind, 18000)));
        Assert.That(m.Notices, Is.EqualTo(new[] { A, B }));
        Assert.That(WantedBoardMessage.TryRead(Board(kind, 0), out m), Is.True, "a board without notices");
        Assert.That(m.Notices, Is.Empty);
    }

    [Test] public void AClosedBoardIsOneByte() {
        Assert.That(WantedBoardMessage.TryRead([WantedBoardMessage.Close], out var m), Is.True);
        Assert.That(m.Kind, Is.EqualTo(WantedBoardMessage.Close));
        Assert.That(WantedBoardMessage.TryRead([WantedBoardMessage.Close, 0], out _), Is.False);
    }

    [Test] public void AShortALongAndAnUnknownBodyAreIgnoredWhole() {
        var whole = Board(WantedBoardMessage.Open, 5, A, B);
        for (int n = 0; n < whole.Length; n++) Assert.That(WantedBoardMessage.TryRead(whole.AsSpan(0, n), out _), Is.False, $"{n} of {whole.Length}");
        Assert.That(WantedBoardMessage.TryRead([.. whole, 0], out _), Is.False, "a byte left over");
        for (int kind = 3; kind < 256; kind++) { whole[0] = (byte) kind; Assert.That(WantedBoardMessage.TryRead(whole, out _), Is.False, $"kind {kind}"); }
    }

    [Test] public void AValueOutsideItsRangeIsIgnoredWhole() {
        static bool Reads(int seconds, params WantedNotice[] n) => WantedBoardMessage.TryRead(Board(0, seconds, n), out _);
        Assert.That(Reads(-1, A), Is.False);
        foreach (var bad in new[] { A with { QuestId = 0 }, A with { QuestId = -5 }, A with { State = (WantedState) 4 }, A with { Progress = -1 }, A with { Progress = 31 }, A with { BossMapId = -1 }, A with { BossSpawnSeconds = -1 } })
            Assert.That(Reads(5, B, bad), Is.False, bad.ToString());
        Assert.That(Reads(5, Enumerable.Repeat(A, WantedBoardMessage.Most).ToArray()), Is.True);
        Assert.That(Reads(5, Enumerable.Repeat(A, WantedBoardMessage.Most + 1).ToArray()), Is.False);
    }

    [TestCase(WantedBoardRequest.Take, 5)]
    [TestCase(WantedBoardRequest.Claim, 5)]
    [TestCase(WantedBoardRequest.Open, 5)]
    [TestCase(WantedBoardRequest.Close, 1)]
    public void ARequestIsItsCommandAndItsNumber(byte command, int length) {
        var body = Bytes(new WantedBoardRequest(command, 96000001).Write);
        Assert.That((body.Length, body[0]), Is.EqualTo((length, command)));
        if (length == 5) Assert.That(BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(1)), Is.EqualTo(96000001));
    }

    /// <summary>What only that server knows has no number on another's connection, so it cannot be sent there.</summary>
    [Test] public void OnlyAnExtendedConnectionHasANumberForIt() {
        var op = new WantedBoardRequest(WantedBoardRequest.Close).Op;
        Assert.That(ProtocolProfile.Gms2Extended.Number(op), Is.EqualTo(WantedBoardMessage.Op));
        foreach (var p in new[] { ProtocolProfile.Gms2, ProtocolProfile.Kms2525 }) {
            Assert.That(p.Has(op), Is.False, p.Name);
            Assert.That(() => p.Number(op), Throws.TypeOf<KeyNotFoundException>(), p.Name);
        }
        Assert.That(ProtocolProfile.Gms2Extended.Has((Outbound) (DialectExtension.Last + 1)), Is.False);
    }
}
