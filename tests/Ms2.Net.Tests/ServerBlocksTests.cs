using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Tests.Shared;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The packets of the server extension ServerBlocks (docs/server-blocks.md): command 13, bit 14.</summary>
public class ServerBlocksTests {
    static readonly ExtensionSet Agreed = ExtensionSet.Of(ServerExtension.ServerBlocks);
    static RawPacket Packet(byte[] body) => new(ProtocolProfile.Kms2525.Number(Inbound.Extension), body);

    static byte[] Write(Action<ByteWriter> write) {
        var w = new ByteWriter();
        w.WriteByte(13);
        write(w);
        return w.ToArray();
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.ToArray(); }

    static byte[] Deflate(byte[] plain) {
        var m = new MemoryStream();
        using (var d = new DeflateStream(m, CompressionLevel.Optimal, true)) d.Write(plain);
        return m.ToArray();
    }

    static void Name(ByteWriter w, string s) { w.WriteByte((byte) s.Length); w.WriteBytes(Encoding.ASCII.GetBytes(s)); }

    static void Body(ByteWriter w, string json, bool packed, int? raw) {
        var plain = Encoding.UTF8.GetBytes(json);
        var data = packed ? Deflate(plain) : plain;
        w.WriteByte((byte) (packed ? 1 : 0));
        w.WriteInt(raw ?? plain.Length);
        w.WriteInt(data.Length);
        w.WriteBytes(data);
    }

    static byte[] Show(string json, bool packed = false, int? raw = null, uint panel = 5, byte ends = 1) => Write(w => {
        w.WriteByte(1); w.WriteInt((int) panel); w.WriteInt(2); w.WriteByte(ends);
        Body(w, json, packed, raw);
    });

    static byte[] Word(string name, string json, bool packed = false) => Write(w => { w.WriteByte(5); w.WriteByte(0); Name(w, name); Body(w, json, packed, null); });

    static byte[] Values(params (ushort Number, object Value)[] each) => Write(w => {
        w.WriteByte(2); w.WriteInt(5); w.WriteInt(2); w.WriteShort((short) each.Length);
        foreach (var (number, value) in each) {
            w.WriteShort((short) number);
            switch (value) {
                case int i: w.WriteByte(0); w.WriteInt(i); break;
                case long l: w.WriteByte(1); w.WriteLong(l); break;
                case string s: w.WriteByte(2); w.WriteShort((short) Encoding.UTF8.GetByteCount(s)); w.WriteBytes(Encoding.UTF8.GetBytes(s)); break;
            }
        }
    });

    static byte[] Put(uint id, int size) => Write(w => { w.WriteByte(4); w.WriteShort(1); w.WriteByte(0); w.WriteInt((int) id); w.WriteShort((short) size); w.WriteBytes(new byte[size]); });
    static byte[] Move(uint id, int x) => Write(w => { w.WriteByte(4); w.WriteShort(1); w.WriteByte(1); w.WriteInt((int) id); w.WriteInt(x); w.WriteInt(0); w.WriteInt(0); });

    static T Read<T>(byte[] packet) where T : ServerBlockMessage => (T) ServerBlockMessage.Read(packet);

    [Test] public void TheClientAsksForTheExtension() {
        Assert.That(ExtensionSet.Implemented.Has(ServerExtension.ServerBlocks));
        Assert.That((int) ServerExtension.ServerBlocks, Is.EqualTo(14));
        Assert.That((byte) ExtensionCommand.ServerBlocks, Is.EqualTo(13));
    }

    // Each byte as the page says it: a server is written from that page, not from this client.
    [Test] public void WhatAServerSendsReads() {
        var show = Read<ServerBlockMessage.Show>([13, 1, 5, 0, 0, 0, 2, 0, 0, 0, 1, 0, 2, 0, 0, 0, 2, 0, 0, 0, (byte) '{', (byte) '}']);
        Assert.That((show.Panel, show.State, show.ForMap, show.Pack), Is.EqualTo((5u, 2u, true, (string) null)));
        Assert.That(show.Json, Is.EqualTo("{}"u8.ToArray()));
        var pack = Read<ServerBlockMessage.Show>([13, 1, 5, 0, 0, 0, 2, 0, 0, 0, 0, 2, 5, .. "meter"u8]);
        Assert.That((pack.ForMap, pack.Pack, pack.Json), Is.EqualTo((false, "meter", (byte[]) null)));
        var values = Read<ServerBlockMessage.Values>([13, 2, 5, 0, 0, 0, 2, 0, 0, 0, 3, 0, 1, 0, 0, 0xFE, 0xFF, 0xFF, 0xFF, 2, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 3, 0, 2, 2, 0, .. "ab"u8]);
        Assert.That((values.Panel, values.State, values.LeftOut), Is.EqualTo((5u, 2u, 0)));
        Assert.That(values.Each, Is.EqualTo(new ServerBlockValue[] { new(1, -2), new(2, 1L << 40), new(3, 0, "ab") }));
        Assert.That(Read<ServerBlockMessage.Hide>([13, 3, 5, 0, 0, 0]).Panel, Is.EqualTo(5u));
        var marks = Read<ServerBlockMessage.Marks>([13, 4, 4, 0, 3, 0, 0, 0, 0, 0, 1, 0, 0, 0, 2, 0, .. "{}"u8, 1, 1, 0, 0, 0, 1, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 2, 0, 0, 0, 2, 3, 0, 0, 0]);
        Assert.That(marks.Each.Select(m => (m.Does, m.Id, m.X, m.Y, m.Z)), Is.EqualTo(new[] {
            (ServerBlockMark.Act.RemoveAll, 0u, 0, 0, 0), (ServerBlockMark.Act.Put, 1u, 0, 0, 0), (ServerBlockMark.Act.Move, 1u, 1, -1, 2), (ServerBlockMark.Act.Remove, 3u, 0, 0, 0) }));
        Assert.That(marks.Each[1].Json, Is.EqualTo("{}"u8.ToArray()));
        var back = Read<ServerBlockMessage.Word>([13, 5, 1, 3, .. "a.b"u8]);
        Assert.That((back.Name, back.Back, back.Json), Is.EqualTo(("a.b", true, (byte[]) null)));
        var word = Read<ServerBlockMessage.Word>([13, 5, 0, 1, (byte) 'a', 0, 1, 0, 0, 0, 1, 0, 0, 0, (byte) '1']);
        Assert.That((word.Name, word.Back, word.Json.Length, word.Bytes), Is.EqualTo(("a", false, 1, 15)));
    }

    [Test] public void WhatTheClientSendsIsThePagesBytes() {
        Assert.That(Bytes(new ServerBlockHello(true, "zh-tw", [new(ServerBlockGroup.Part, "text"), new(ServerBlockGroup.Word, "bag.tabs", 2)])), Is.EqualTo((byte[]) [
            13, 0, 1, 1, 5, .. "zh-tw"u8, 2, 0, 0, 4, .. "text"u8, 1, 3, 8, .. "bag.tabs"u8, 2]));
        Assert.That(Bytes(new ServerBlockHello(false, "", [])), Is.EqualTo((byte[]) [ 13, 0, 1, 0, 0, 0, 0]));
        Assert.That(Bytes(new ServerBlockPress(7, 3, "slots", "1", "use", [new("colour", 5), new("name", 0, "\u00e9")])), Is.EqualTo((byte[]) [
            13, 6, 7, 0, 0, 0, 3, 0, 0, 0, 5, .. "slots"u8, 1, (byte) '1', 3, .. "use"u8, 2, 6, .. "colour"u8, 0, 5, 0, 0, 0, 0, 0, 0, 0, 4, .. "name"u8, 1, 2, 0, 0xC3, 0xA9]));
        Assert.That(Bytes(new ServerBlockAsked(ServerBlockSight.Shown, 9)), Is.EqualTo((byte[]) [ 13, 7, 2, 9, 0, 0, 0]));
        Assert.That(new ServerBlockAsked(ServerBlockSight.Opened, 9).Op, Is.EqualTo(Outbound.Extension));
    }

    [Test] public void AHelloStaysInsideItsLimits() {
        static (int Bytes, int Names) Size(IEnumerable<ServerBlockName> names) {
            var hello = Bytes(new ServerBlockHello(false, "en", names.ToList()));
            return (hello.Length - 1, BitConverter.ToUInt16(hello, 7));
        }
        static ServerBlockName[] Long(int count) => Enumerable.Range(0, count).Select(i => new ServerBlockName(ServerBlockGroup.Sign, $"{i:d40}")).ToArray();
        static ServerBlockName[] Short(int count) => Enumerable.Range(0, count).Select(i => new ServerBlockName(ServerBlockGroup.Sign, $"s{i}")).ToArray();
        Assert.That(Size(Short(ServerBlockLimits.Names)).Names, Is.EqualTo(ServerBlockLimits.Names));
        Assert.That(Size(Short(ServerBlockLimits.Names + 1)).Names, Is.EqualTo(ServerBlockLimits.Names));
        Assert.That(Size(Long(300)).Bytes, Is.LessThanOrEqualTo(ServerBlockLimits.Hello).And.GreaterThan(ServerBlockLimits.Hello - 43));
        Assert.That(Size([new(ServerBlockGroup.Part, "a"), new(ServerBlockGroup.Part, "a"), new(ServerBlockGroup.Part, "a", 2), new(ServerBlockGroup.Part, "../b")]).Names, Is.EqualTo(2), "one twice, one that is no name");
        Assert.That(Bytes(new ServerBlockHello(false, "a language that is none", []))[4], Is.Zero);
    }

    [Test] public void APressThatAServerWouldRefuseDoesNotFit() {
        static bool Fits(params ServerBlockHanded[] handed) => new ServerBlockPress(1, 1, "a", "", "b", handed).Fits;
        static ServerBlockHanded[] Many(int count, string text = null) => Enumerable.Range(0, count).Select(i => new ServerBlockHanded($"n{i}", 1, text)).ToArray();
        Assert.That(Fits(Many(ServerBlockLimits.Handed)), Is.True);
        Assert.That(Fits(Many(ServerBlockLimits.Handed + 1)), Is.False);
        Assert.That(Fits(Many(1, new string('x', ServerBlockLimits.HandedText))), Is.True);
        Assert.That(Fits(Many(1, new string('x', ServerBlockLimits.HandedText + 1))), Is.False);
        Assert.That(Fits(Many(1, "a\nb")), Is.False);
        Assert.That(Fits(Many(4, new string('x', 500))), Is.True);
        Assert.That(Fits(Many(5, new string('x', 500))), Is.False, "the whole of it");
        Assert.That(Bytes(new ServerBlockPress(1, 1, "a", "", "b", Many(4, new string('x', 500)))), Has.Length.LessThanOrEqualTo(ServerBlockLimits.Press + 1));
        Assert.That(Fits(new ServerBlockHanded("No Name", 1)), Is.False);
    }

    [Test] public void OnlyAnAgreedConnectionTakesOne() {
        var show = Packet(Show("{}"));
        Assert.That(ServerBlockMessage.Accept(Agreed, show), Is.Not.Null);
        Assert.That(ServerBlockMessage.Accept(ExtensionSet.Empty, show), Is.Null);
        Assert.That(ServerBlockMessage.Accept(ExtensionSet.Of(ServerExtension.ServerWindows), show), Is.Null);
        Assert.That(ServerBlockMessage.Accept(Agreed, Packet([12, 3, 7, 0, 0, 0])), Is.Null, "a window's");
        Assert.That(ServerBlockMessage.Accept(Agreed, Packet([13, 99, 1, 2, 3])), Is.Null, "a later kind");
    }

    // The envelope reads, the body does not: the message still names its panel, so the client can close it.
    [Test] public void ABodyThatDoesNotUnpackIsNull() {
        static byte[] Json(byte[] packet) => Read<ServerBlockMessage.Show>(packet).Json;
        string most = new(' ', ServerBlockLimits.PlaceBody);
        Assert.That(Json(Show(most, true)), Has.Length.EqualTo(ServerBlockLimits.PlaceBody));
        Assert.That(Json(Show(most + " ", true)), Is.Null, "a byte too many");
        Assert.That(Json(Show("{}", raw: 3)), Is.Null, "another plain size");
        Assert.That(Json(Show("{}", true, 1)), Is.Null, "more than it says");
        Assert.That(Json(Show("{}", true, 3)), Is.Null, "less than it says");
        Assert.That(Json(Show("{}", raw: -1)), Is.Null);
        Assert.That(Json(Show("{}", true, int.MaxValue)), Is.Null);
        Assert.That(Read<ServerBlockMessage.Word>(Word("a", new string(' ', ServerBlockLimits.WordBodies), true)).Json, Is.Not.Null);
        Assert.That(Read<ServerBlockMessage.Word>(Word("a", new string(' ', ServerBlockLimits.WordBodies + 1), true)).Json, Is.Null);
    }

    // A megabyte of blanks packs into a thousand bytes: what it says it is decides, before any of it is unpacked.
    [Test] public void ABodyThatUnpacksToMuchTakesNoMemory() {
        var packed = Deflate(new byte[64 << 20]);
        byte[] Packet(int says) => Write(w => { w.WriteByte(1); w.WriteInt(1); w.WriteInt(1); w.WriteByte(0); w.WriteByte(1); w.WriteInt(says); w.WriteInt(packed.Length); w.WriteBytes(packed); });
        foreach (int says in new[] { 64 << 20, 100 }) {
            var packet = Packet(says);
            // alloc-window: a size limit far above what the compiler takes, on one call
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(Read<ServerBlockMessage.Show>(packet).Json, Is.Null);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(packet.Length + (64 << 10)), $"says {says}");
        }
    }

    [Test] public void AnEntryOverALimitIsLeftOutAlone() {
        static (int, int) Left(byte[] packet) => Read<ServerBlockMessage>(packet) switch {
            ServerBlockMessage.Values v => (v.Each.Length, v.LeftOut),
            ServerBlockMessage.Marks m => (m.Each.Length, m.LeftOut),
            _ => default,
        };
        Assert.That(Left(Values((1, 1), (2, new string('\u00e9', ServerBlockLimits.ValueText)))), Is.EqualTo((2, 0)));
        Assert.That(Left(Values((1, 1), (2, new string('\u00e9', ServerBlockLimits.ValueText + 1)))), Is.EqualTo((1, 1)));
        Assert.That(Left(Values((1, "a\nb"), (2, "a\u202Eb"), (3, "a\u200Bb"), (4, "a" + new string('\u0301', 5)))), Is.EqualTo((0, 4)), "more than one plain line");
        Assert.That(Left(Values((1, "e\u0301"))), Is.EqualTo((1, 0)));
        Assert.That(Left(Write(w => { w.WriteByte(2); w.WriteInt(5); w.WriteInt(2); w.WriteShort(1); w.WriteShort(1); w.WriteByte(2); w.WriteShort(1); w.WriteByte(0xFF); })), Is.EqualTo((0, 1)), "no UTF-8");
        Assert.That(Left(Put(1, ServerBlockLimits.MarkBody)), Is.EqualTo((1, 0)));
        Assert.That(Left(Put(1, ServerBlockLimits.MarkBody + 1)), Is.EqualTo((0, 1)));
        Assert.That(Left(Put(0, 2)), Is.EqualTo((0, 1)));
        Assert.That(Left(Move(1, ServerBlockLimits.Coordinate)), Is.EqualTo((1, 0)));
        Assert.That(Left(Move(1, ServerBlockLimits.Coordinate + 1)), Is.EqualTo((0, 1)));
        Assert.That(Left(Move(1, int.MinValue)), Is.EqualTo((0, 1)));
    }

    [Test] public void APacketThatDoesNotReadThrowsTheOneException() {
        static void Bad(byte[] packet, string why) => Assert.Throws<InvalidDataException>(() => ServerBlockMessage.Read(packet), why);
        static (ushort, object)[] Many(int count) => Enumerable.Range(0, count).Select(i => ((ushort) i, (object) 1)).ToArray();
        Assert.That(Read<ServerBlockMessage.Values>(Values(Many(583))).Bytes, Is.EqualTo(4093).And.LessThanOrEqualTo(ServerBlockLimits.ValuesPacket));
        Bad(Values(Many(584)), "values over their size");
        Bad(Write(w => { w.WriteByte(4); w.WriteShort(0); w.WriteBytes(new byte[ServerBlockLimits.MarksPacket]); }), "marks over their size");
        Bad([], "nothing");
        Bad([13], "no kind");
        Bad(Show("{}", panel: 0), "panel 0");
        Bad(Show("{}", ends: 2), "an end that is none");
        Bad([.. Show("{}"), 0], "a byte behind");
        Bad(Show("{}")[..^1], "cut");
        Bad([13, 1, 5, 0, 0, 0, 2, 0, 0, 0, 0, 2, 3, .. "../"u8], "a path for a name");
        Bad([13, 1, 5, 0, 0, 0, 2, 0, 0, 0, 0, 2, 0], "no name");
        Bad([13, 2, 5, 0, 0, 0, 2, 0, 0, 0, 0xFF, 0xFF, 1, 0], "a count past its end");
        Bad([13, 2, 5, 0, 0, 0, 2, 0, 0, 0, 1, 0, 1, 0, 9, 0, 0, 0, 0], "a type that is none");
        Bad([13, 4, 1, 0, 9, 1, 0, 0, 0], "an act that is none");
        Bad([13, 5, 2, 1, (byte) 'a'], "a word of no kind");
        Bad([13, 1, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF], "a size below zero");
    }

    [Test] public void AMillionBadPacketsReadOrThrowTheOneException() {
        byte[][] real = [
            Show("""{"id":"a","where":"hud"}"""), Show(new string(' ', 3000), packed: true), [13, 1, 5, 0, 0, 0, 2, 0, 0, 0, 0, 2, 5, .. "meter"u8],
            Values((1, 7), (2, 1L << 40), (3, "ab")), [13, 3, 5, 0, 0, 0], Put(1, 40), Move(1, 5),
            [13, 4, 2, 0, 3, 0, 0, 0, 0, 2, 3, 0, 0, 0], Word("a.b", "[1,2]"), [13, 5, 1, 1, (byte) 'a'],
        ];
        int read = 0;
        var cost = HostileBytes.Try(real, 1_000_000, packet => {
            try {
                var message = ServerBlockMessage.Accept(Agreed, Packet(packet));
                if (message != null) read++;
                if (message is ServerBlockMessage.Show show) _ = show.Json;
                else if (message is ServerBlockMessage.Word word) _ = word.Json;
            }
            catch (InvalidDataException) { }
        });
        TestContext.Out.WriteLine($"{cost}, {read} read as a message");
        Assert.That(read, Is.GreaterThan(1000), "some changed bytes still are a message");
        Assert.That(cost.Longest, Is.LessThan(TimeSpan.FromMilliseconds(50)));
        Assert.That(cost.MostBytes, Is.LessThan(256 << 10));
    }

    // What goes out at the start of a game connection, up to the answer to the key.
    static async Task<List<(ushort Op, byte[] Body)>> Entry(ExtensionSet? offer, Func<ExtensionSet, IOutPacket> greet) {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        try {
            var srv = new FakeServer(5, 6, offer: offer);
            var accept = l.AcceptTcpClientAsync();
            using var stop = new CancellationTokenSource();
            var enter = GameClient.EnterAsync(new LoginToGame(0, [127, 0, 0, 1], (ushort) ((IPEndPoint) l.LocalEndpoint).Port, 1, 2000001, ""), 10000000000, new byte[16], ct: stop.Token, greet: greet);
            var got = new List<(ushort, byte[])>();
            using (var client = await accept) {
                var s = client.GetStream();
                await s.WriteAsync(srv.HelloFrame);
                got.Add(await Frame(s, srv));
                await s.WriteAsync(srv.Frame(Inbound.RequestKey));
                do got.Add(await Frame(s, srv));
                while (got[^1].Item1 != ProtocolProfile.Kms2525.Number(Outbound.ResponseKey));
                stop.Cancel();
            }
            try { (await enter).game.Dispose(); } catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or InvalidOperationException) { }
            return got;
        } finally { l.Stop(); }
    }

    static async Task<(ushort, byte[])> Frame(NetworkStream s, FakeServer srv) {
        var head = new byte[6]; await s.ReadExactlyAsync(head);
        var frame = new byte[6 + BitConverter.ToInt32(head, 2)]; head.CopyTo(frame, 0);
        await s.ReadExactlyAsync(frame.AsMemory(6));
        return srv.Read(frame);
    }

    static IOutPacket Greeting(ExtensionSet agreed) => agreed.Has(ServerExtension.ServerBlocks) ? new ServerBlockHello(false, "en", []) : null;

    [Test] public async Task TheGreetingGoesRightBeforeTheKeyAndOnlyToAServerThatOffered() {
        var offered = await Entry(Agreed, Greeting);
        Assert.That(offered.Select(p => p.Op), Is.EqualTo(new[] { ProtocolProfile.Kms2525.Number(Outbound.ResponseVersion), ProtocolProfile.Kms2525.Number(Outbound.Extension), ProtocolProfile.Kms2525.Number(Outbound.ResponseKey) }));
        Assert.That(offered[1].Body, Is.EqualTo(Bytes(new ServerBlockHello(false, "en", []))));

        foreach (ExtensionSet? offer in new ExtensionSet?[] { null, ExtensionSet.Of(ServerExtension.ServerWindows) }) {
            var with = await Entry(offer, Greeting);
            var without = await Entry(offer, null);
            Assert.That(with.Select(p => p.Op), Is.EqualTo(without.Select(p => p.Op)));
            for (int i = 0; i < with.Count; i++) Assert.That(with[i].Body, Is.EqualTo(without[i].Body), "another server gets the same bytes");
        }
    }
}
