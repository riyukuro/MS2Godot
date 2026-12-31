using Maple2.PacketLib.Tools;
using Ms2.Net.Extended;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The extended dialect's channel for a name tag (0xE011, <see cref="GhostTagMessage"/>): exactly an i32 object id and an i16 channel
/// of 1 to 99; every other body is ignored whole.</summary>
public class GhostTagMessageTests {
    static byte[] Bytes(int id, short channel) { var w = new ByteWriter(); w.WriteInt(id); w.WriteShort(channel); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test] public void TheNumberIsTheDialectsAndTheBodyIsSixBytes() {
        Assert.That(GhostTagMessage.Op, Is.EqualTo(0xE011));
        Assert.That(Bytes(1, 1), Has.Length.EqualTo(GhostTagMessage.Size));
    }

    [TestCase(1, (short) 1)] [TestCase(77, (short) 5)] [TestCase(int.MaxValue, (short) 99)]
    public void AnIdAndAChannelOfTheRangeAreRead(int id, short channel) {
        Assert.That(GhostTagMessage.TryRead(Bytes(id, channel), out var m), Is.True);
        Assert.That(m, Is.EqualTo(new GhostTagMessage(id, channel)));
    }

    [Test] public void TheBytesAreLittleEndian() {
        Assert.That(GhostTagMessage.TryRead(new byte[] { 0x78, 0x56, 0x34, 0x12, 0x2A, 0 }, out var m), Is.True);
        Assert.That(m, Is.EqualTo(new GhostTagMessage(0x12345678, 42)));
    }

    [TestCase(0, (short) 5)] [TestCase(-3, (short) 5)] [TestCase(int.MinValue, (short) 5)]
    [TestCase(9, (short) 0)] [TestCase(9, (short) 100)] [TestCase(9, (short) -1)] [TestCase(9, short.MaxValue)] [TestCase(9, short.MinValue)]
    public void AnIdOrAChannelOutOfTheRangeIsMalformed(int id, short channel) {
        Assert.That(GhostTagMessage.TryRead(Bytes(id, channel), out var m), Is.False);
        Assert.That(m, Is.EqualTo(default(GhostTagMessage)));
    }

    [Test] public void AnyOtherLengthIsMalformed() {
        var ok = Bytes(9, 5);
        for (int n = 0; n < ok.Length; n++) Assert.That(GhostTagMessage.TryRead(ok.AsSpan(0, n), out _), Is.False, "short " + n);
        foreach (int extra in new[] { 1, 2, 6, 100 })
            Assert.That(GhostTagMessage.TryRead(ok.Concat(new byte[extra]).ToArray(), out _), Is.False, "long " + extra);
    }
}
