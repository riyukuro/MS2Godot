using System.IO.Compression;
using System.Text;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The packets of the server extension ServerWindows (docs/server-windows.md): command 12, bit 13.</summary>
public class ServerWindowsTests {
    static readonly ExtensionSet Agreed = ExtensionSet.Of(ServerExtension.ServerWindows);
    static RawPacket Packet(byte[] body) => new(ProtocolProfile.Kms2525.Number(Inbound.Extension), body);

    static byte[] Body(string json, bool packed = false, int? raw = null) {
        var plain = Encoding.UTF8.GetBytes(json);
        var data = plain;
        if (packed) {
            var m = new MemoryStream();
            using (var d = new DeflateStream(m, CompressionLevel.Optimal, true)) d.Write(plain);
            data = m.ToArray();
        }
        var w = new ByteWriter();
        w.WriteByte((byte) (packed ? 1 : 0));
        w.WriteInt(raw ?? plain.Length);
        w.WriteInt(data.Length);
        w.WriteBytes(data);
        return w.ToArray();
    }

    static byte[] Open(byte[] body) => new byte[] { 12, 1, 7, 0, 0, 0, 3, 0, 0, 0, 1, 9, 0, 0, 0 }.Concat(body).ToArray();

    [Test] public void TheClientAsksForTheExtension() {
        Assert.That(ExtensionSet.Implemented.Has(ServerExtension.ServerWindows));
        Assert.That((int) ServerExtension.ServerWindows, Is.EqualTo(13));
        Assert.That((byte) ExtensionCommand.ServerWindows, Is.EqualTo(12));
    }

    [Test] public void EveryKindReads([Values] bool packed) {
        var body = Body("""{"title":"a"}""", packed);
        var open = (ServerWindowMessage.Open) ServerWindowMessage.Accept(Agreed, Packet(Open(body)));
        Assert.That((open.Window, open.Revision, open.Cause, open.Act), Is.EqualTo((7u, 3u, ServerWindowCause.Act, 9u)));
        Assert.That(Encoding.UTF8.GetString(open.Json), Is.EqualTo("""{"title":"a"}"""));
        var offer = (ServerWindowMessage.Offer) ServerWindowMessage.Accept(Agreed, Packet(new byte[] { 12, 0, 1 }.Concat(body).ToArray()));
        Assert.That((offer.ServerFormat, offer.Json.Length), Is.EqualTo(((byte) 1, 13)));
        var change = (ServerWindowMessage.Change) ServerWindowMessage.Accept(Agreed, Packet(new byte[] { 12, 2, 7, 0, 0, 0, 4, 0, 0, 0 }.Concat(body).ToArray()));
        Assert.That((change.Window, change.Revision, change.Json.Length), Is.EqualTo((7u, 4u, 13)));
        Assert.That(ServerWindowMessage.Accept(Agreed, Packet(new byte[] { 12, 3, 7, 0, 0, 0 })), Is.EqualTo(new ServerWindowMessage.Close(7)));
        var answer = (ServerWindowMessage.Answer) ServerWindowMessage.Accept(Agreed, Packet(new byte[] { 12, 4, 7, 0, 0, 0, 9, 0, 0, 0, 1 }.Concat(body).ToArray()));
        Assert.That((answer.Window, answer.Act, answer.Done), Is.EqualTo((7u, 9u, false)));
    }

    [Test] public void WhatTheClientSendsIsThePagesBytes() {
        static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.ToArray(); }
        Assert.That(Bytes(new ServerWindowHello(1, "en", new[] { "text", "bar" })),
            Is.EqualTo(new byte[] { 12, 0, 1, 2, (byte) 'e', (byte) 'n', 2, 4, (byte) 't', (byte) 'e', (byte) 'x', (byte) 't', 3, (byte) 'b', (byte) 'a', (byte) 'r' }));
        Assert.That(Bytes(new ServerWindowAsk(5, "b")), Is.EqualTo(new byte[] { 12, 1, 5, 0, 0, 0, 1, (byte) 'b' }));
        Assert.That(Bytes(new ServerWindowPress(6, 7, 3, "l", "", "c", new[] { ("n", 258) })), Is.EqualTo(new byte[] {
            12, 2, 6, 0, 0, 0, 7, 0, 0, 0, 3, 0, 0, 0, 1, (byte) 'l', 0, 1, (byte) 'c', 1, 1, (byte) 'n', 2, 1, 0, 0 }));
        Assert.That(Bytes(new ServerWindowClosed(7)), Is.EqualTo(new byte[] { 12, 3, 7, 0, 0, 0 }));
        Assert.That(Bytes(new ServerWindowAgain(7)), Is.EqualTo(new byte[] { 12, 4, 7, 0, 0, 0 }));
        Assert.That(new ServerWindowAgain(7).Op, Is.EqualTo(Outbound.Extension));
    }

    [Test] public void OnlyAnAgreedConnectionTakesOne() {
        var open = Packet(Open(Body("{}")));
        Assert.That(ServerWindowMessage.Accept(ExtensionSet.Empty, open), Is.Null);
        Assert.That(ServerWindowMessage.Accept(ExtensionSet.Of(ServerExtension.ChannelLoad), open), Is.Null);
        Assert.That(ServerWindowMessage.Accept(Agreed, Packet(new byte[] { 6, 0 })), Is.Null, "another command");
        Assert.That(ServerWindowMessage.Accept(Agreed, Packet(new byte[] { 12, 99, 1, 2, 3 })), Is.Null, "a later kind");
    }

    // The envelope reads, the body does not: the message still names its window, so the client can answer for it.
    [Test] public void ABodyThatDoesNotUnpackIsNull() {
        static byte[] Json(byte[] body) => ((ServerWindowMessage.Open) ServerWindowMessage.Accept(Agreed, Packet(Open(body)))).Json;
        Assert.That(Json(Body("{}", raw: 3)), Is.Null, "another plain size");
        Assert.That(Json(Body("{}", true, 1)), Is.Null, "more than it says");
        Assert.That(Json(Body("{}", true, 3)), Is.Null, "less than it says");
        Assert.That(Json(Body(new string(' ', ServerWindowMessage.MaxBody + 1), true)), Is.Null, "too much");
        Assert.That(Json(Body(new string(' ', ServerWindowMessage.MaxBody), true)), Has.Length.EqualTo(ServerWindowMessage.MaxBody));
        Assert.That(Json(new byte[] { 1, 9, 0, 0, 0, 3, 0, 0, 0, 0xFF, 0xFF, 0xFF }), Is.Null, "not deflate");
        Assert.That(Json(new byte[] { 2, 2, 0, 0, 0, 2, 0, 0, 0, 1, 2 }), Is.Null, "another packing");
    }

    // Damaged packets: read, refused or thrown as InvalidDataException or a short read, never another way out and never much memory.
    [Test] public void DamagedPacketsNeverDoMore() {
        var random = new Random(1796);
        var good = Open(Body("""{"title":"a","parts":[{"part":"text","text":"hello hello hello"}]}""", true));
        // alloc-window: 20000 different packets in one pass, and the limit is what one of them may take on average, not 0
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20000; i++) {
            var bytes = good.ToArray();
            for (int n = random.Next(1, 5); n > 0; n--) bytes[random.Next(1, bytes.Length)] = (byte) random.Next(256);
            if (random.Next(3) == 0) bytes = bytes[..random.Next(1, bytes.Length)];
            try { ServerWindowMessage.Accept(Agreed, Packet(bytes)); }
            catch (Exception ex) when (ex is InvalidDataException or PacketLayoutException or IndexOutOfRangeException or ArgumentException or EndOfStreamException) { }
        }
        // alloc-window: the end of the same pass
        Assert.That((GC.GetAllocatedBytesForCurrentThread() - before) / 20000, Is.LessThan(ServerWindowMessage.MaxBody + 32768));
    }
}
