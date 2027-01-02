using System.Buffers.Binary;
using System.IO.Compression;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>What a packed body of a server costs before anyone asked for it: a flood of small packets that each unpack to 64 KB is stopped
/// by a count of messages, so a message must cost no more than its bytes until the count let it through.</summary>
public class PackedBodyTests {
    static byte[] Packet(int raw, byte[] head) {
        using var to = new MemoryStream();
        using (var deflate = new DeflateStream(to, CompressionLevel.SmallestSize, leaveOpen: true)) deflate.Write(Enumerable.Repeat((byte) ' ', raw).ToArray());
        byte[] packed = to.ToArray(), sizes = new byte[9];
        sizes[0] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(sizes.AsSpan(1), raw);
        BinaryPrimitives.WriteInt32LittleEndian(sizes.AsSpan(5), packed.Length);
        return [.. head, .. sizes, .. packed];
    }

    static byte[] Body(object message) => message switch {
        ServerBlockMessage.Show m => m.Json,
        ServerBlockMessage.Word m => m.Json,
        ServerWindowMessage.Offer m => m.Json,
        ServerWindowMessage.Open m => m.Json,
        ServerWindowMessage.Change m => m.Json,
        ServerWindowMessage.Answer m => m.Json,
        _ => null,
    };

    static IEnumerable<TestCaseData> Messages() {
        TestCaseData Of(string name, Func<byte[], object> read, int raw, params byte[] head) => new TestCaseData(read, raw, Packet(raw, head)).SetArgDisplayNames(name);
        static object Block(byte[] p) => ServerBlockMessage.Read(p);
        static object Window(byte[] p) => ServerWindowMessage.Read(new ByteReader(p));
        yield return Of("panel", Block, ServerBlockLimits.PlaceBody, 13, 1, 5, 0, 0, 0, 1, 0, 0, 0, 1);
        yield return Of("word", Block, ServerBlockLimits.WordBodies, 13, 5, 0, 1, (byte) 'a');
        yield return Of("offer", Window, ServerWindowMessage.MaxBody, 12, 0, 1);
        yield return Of("window", Window, ServerWindowMessage.MaxBody, 12, 1, 7, 0, 0, 0, 3, 0, 0, 0, 1, 9, 0, 0, 0);
        yield return Of("change", Window, ServerWindowMessage.MaxBody, 12, 2, 7, 0, 0, 0, 3, 0, 0, 0);
        yield return Of("answer", Window, ServerWindowMessage.MaxBody, 12, 4, 7, 0, 0, 0, 3, 0, 0, 0, 1);
    }

    [TestCaseSource(nameof(Messages))]
    public void NothingIsUnpackedBeforeItIsAskedFor(Func<byte[], object> read, int raw, byte[] packet) {
        Assert.That(packet, Has.Length.LessThan(200));
        read(packet);
        // alloc-window: one call, against a body four times the limit
        long before = GC.GetAllocatedBytesForCurrentThread();
        object message = read(packet);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(raw / 4));
        byte[] body = Body(message);
        Assert.That(body, Has.Length.EqualTo(raw));
        Assert.That(Body(message), Is.SameAs(body), "unpacked once");
    }
}
