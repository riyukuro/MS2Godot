using Maple2.PacketLib.Crypto;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The server half of a connection, built from the same cipher the server fork uses, so the client channel is tested against its mirror.</summary>
public sealed class FakeServer {
    public readonly MapleCipher.Encryptor Send;
    public readonly MapleCipher.Decryptor Recv;
    public readonly byte[] HelloFrame;
    public const uint Version = 2525, Block = 23;

    readonly ProtocolProfile profile;
    /// <param name="gms2">the hello says version 12 and the frames use the GMS2 opcode numbers</param>
    /// <param name="offer">a server with extensions: the offer block after the hello's 19 bytes (docs/server-extensions.md)</param>
    public FakeServer(uint siv, uint riv, bool gms2 = false, ExtensionSet? offer = null) {
        uint ver = gms2 ? 12u : Version;
        profile = gms2 ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
        Send = new MapleCipher.Encryptor(ver, siv, Block);
        Recv = new MapleCipher.Decryptor(ver, riv, Block);
        var w = new ByteWriter();
        w.WriteShort((short) profile.Number(Inbound.RequestVersion));
        w.WriteInt((int) ver); w.WriteInt((int) riv); w.WriteInt((int) siv); w.WriteInt((int) Block); w.WriteByte(2);
        if (offer is { } o) ExtensionBlock.Write(w, o);
        var f = Send.WriteHeader(w.Buffer, 0, w.Length); // plain, and it advances the send iv like the real server
        HelloFrame = f.Buffer.AsSpan(0, f.Length).ToArray();
    }

    short NumberOf(Inbound op) { try { return (short) profile.Number(op); } catch (KeyNotFoundException) { return (short) op; } }   // an opcode the profile does not list goes out raw

    public byte[] Frame(Inbound op, Action<ByteWriter> body = null) {
        var w = new ByteWriter();
        w.WriteShort(NumberOf(op));
        body?.Invoke(w);
        var e = Send.Encrypt(w);
        return e.Buffer.AsSpan(0, e.Length).ToArray();
    }

    /// <summary>A ServerEnter body that reads in this server's profile: an entry fails without one.</summary>
    public void OwnEnter(ByteWriter w) {
        w.WriteInt(7); w.WriteLong(20000000000); w.WriteShort(1); w.WriteLong(100); w.WriteLong(50); w.WriteLong(9);
        for (int i = 0; i < 14; i++) w.WriteLong(i);
        w.WriteUnicodeString("pic"); w.WriteByte(0);
        if (profile.IsGms2) w.WriteByte(0);
        w.WriteShort(1); w.WriteInt(2000001); w.WriteShort(0);
        w.WriteLong(0);
        for (int i = 0; i < (profile.IsGms2 ? 5 : 4); i++) w.WriteUnicodeString("");
    }

    public (ushort op, byte[] body) Read(byte[] frame) {
        int n = Recv.TryDecrypt(new System.Buffers.ReadOnlySequence<byte>(frame), out var r);
        Assert.That(n, Is.EqualTo(frame.Length));
        using (r) { ushort op = (ushort) r.ReadShort(); return (op, r.ReadBytes(r.Length - 2)); }
    }
}

public class CipherTests {
    static (MapleChannel ch, MemoryStream io) Connect(FakeServer srv) {
        var io = new MemoryStream();
        io.Write(srv.HelloFrame); io.Position = 0;
        return (new MapleChannel(io), io);
    }

    [Test]
    public async Task HandshakeFieldsAndKeys() {
        var srv = new FakeServer(0x20609700, 0x12345678);
        var (ch, _) = Connect(srv);
        var hs = await ch.ReadHandshakeAsync();
        Assert.That(hs.Version, Is.EqualTo(2525u));
        Assert.That(hs.ServerSendIv, Is.EqualTo(0x20609700u));
        Assert.That(hs.ServerRecvIv, Is.EqualTo(0x12345678u));
        Assert.That(hs.BlockIv, Is.EqualTo(23u));
        Assert.That(hs.PatchType, Is.EqualTo(2));
    }

    [Test]
    public async Task ServerToClientRoundTripManyPackets() {
        var srv = new FakeServer(0xCAFEBABE, 0x0BADF00D);
        var io = new MemoryStream();
        io.Write(srv.HelloFrame);
        var bodies = new List<byte[]>();
        for (int i = 0; i < 50; i++) {
            var body = new byte[i * 7 % 33];
            new Random(i).NextBytes(body);
            bodies.Add(body);
            io.Write(srv.Frame(Inbound.RequestHeartbeat, w => w.WriteBytes(body)));
        }
        io.Position = 0;
        var ch = new MapleChannel(io);
        await ch.ReadHandshakeAsync();
        for (int i = 0; i < 50; i++) {
            var p = await ch.ReadPacketAsync();
            Assert.That(p.Opcode, Is.EqualTo((ushort) Inbound.RequestHeartbeat));
            Assert.That(p.Body, Is.EqualTo(bodies[i]), $"packet {i}");
        }
    }

    [Test]
    public async Task ClientToServerRoundTrip() {
        var srv = new FakeServer(0x11111111, 0x22222222);
        var (ch, io) = Connect(srv);
        await ch.ReadHandshakeAsync();
        long start = io.Length;
        await ch.SendAsync(new ResponseVersion());
        await ch.SendAsync(new ResponseKey(7, 0xFFFFFFFFFFFF0001UL, new byte[16]));
        await ch.SendAsync(Outbound.ResponseHeartbeat, w => { w.WriteInt(5); w.WriteInt(6); });
        var all = io.ToArray().AsSpan((int) start).ToArray();
        int off = 0;
        var got = new List<(ushort op, byte[] body)>();
        while (off < all.Length) {
            int len = BitConverter.ToInt32(all, off + 2) + 6;
            got.Add(srv.Read(all[off..(off + len)]));
            off += len;
        }
        Assert.That(got.Select(g => g.op), Is.EqualTo(new ushort[] { 1, 4, 0x0A }));
        Assert.That(ResponseVersion.Read(new ByteReader(got[0].body)), Is.EqualTo(new ResponseVersion()));
        var key = ResponseKey.Read(new ByteReader(got[1].body));
        Assert.That(key.AccountId, Is.EqualTo(7)); Assert.That(key.Token, Is.EqualTo(0xFFFFFFFFFFFF0001UL));
        Assert.That(ResponseHeartbeat.Read(new ByteReader(got[2].body)), Is.EqualTo(new ResponseHeartbeat(5, 6)));
    }

    /// <summary>A sent frame lives in a pooled buffer that goes back when it is written: a send costs its body's writer and no copy of the
    /// frame. The copy came with a pooled writer left to its finalizer, one per packet.</summary>
    [Test]
    public async Task ASendLeavesNoCopyOfItsFrame() {
        const int Size = 16000, Sends = 40;
        var srv = new FakeServer(0x11111111, 0x22222222);
        var ch = new MapleChannel(new HelloThenSink(srv.HelloFrame));
        await ch.ReadHandshakeAsync();
        var body = new byte[Size];
        void Write(ByteWriter w) => w.WriteBytes(body);
        long Cost(Action once) => Alloc.Least(() => { for (int i = 0; i < Sends; i++) once(); }) / Sends;
        long writer = Cost(() => { var w = new ByteWriter(); w.WriteShort(1); Write(w); });
        bool ended = true;
        long send = Cost(() => ended &= ch.SendAsync(Outbound.ResponseHeartbeat, Write).IsCompletedSuccessfully);
        Assert.That(ended, Is.True, "every send ends on this thread");
        Assert.That(send - writer, Is.LessThan(1000), $"a send {send} B, its body's writer {writer} B");
    }

    /// <summary>A frame's pooled buffer goes back only when its write has ended. Many threads send at once over a stream that takes each frame
    /// in two parts, later, while everything free in the pool is written over: the server reads every packet whole, each thread's in its
    /// order.</summary>
    [Test]
    public async Task AFrameStaysWholeUntilItIsWritten() {
        const int Threads = 8, Each = 150;
        var srv = new FakeServer(0x13572468, 0x24681357);
        var wire = new LateStream(srv.HelloFrame);
        var ch = new MapleChannel(wire);
        await ch.ReadHandshakeAsync();
        static byte[] Body(int thread, int n) {
            var b = new byte[8 + (thread * 397 + n * 131) % 3000];
            new Random(thread * 1000 + n).NextBytes(b);
            BitConverter.TryWriteBytes(b, thread);
            BitConverter.TryWriteBytes(b.AsSpan(4), n);
            return b;
        }
        await Task.WhenAll(Enumerable.Range(0, Threads).Select(t => Task.Run(async () => {
            for (int n = 0; n < Each; n++) await ch.SendAsync(Outbound.ResponseHeartbeat, w => w.WriteBytes(Body(t, n)));
        })));
        Assert.That(wire.Frames, Has.Count.EqualTo(Threads * Each));
        var next = new int[Threads];
        foreach (var frame in wire.Frames) {
            var (op, body) = srv.Read(frame);
            Assert.That(op, Is.EqualTo((ushort) ProtocolProfile.Kms2525.Number(Outbound.ResponseHeartbeat)));
            int t = BitConverter.ToInt32(body);
            Assert.That(t, Is.InRange(0, Threads - 1));
            Assert.That(body.AsSpan().SequenceEqual(Body(t, next[t]++)), Is.True, $"packet {next[t] - 1} of thread {t}");
        }
    }

    sealed class LateStream(byte[] hello) : MemoryStream(hello) {
        public readonly List<byte[]> Frames = new();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> b, CancellationToken ct = default) {
            var got = new byte[b.Length];
            WriteOverThePool(b.Length);
            await Task.Yield();
            b.Span[..(b.Length / 2)].CopyTo(got);
            WriteOverThePool(b.Length);
            await Task.Yield();
            b.Span[(b.Length / 2)..].CopyTo(got.AsSpan(b.Length / 2));
            Frames.Add(got);
        }

        static void WriteOverThePool(int size) {
            var pool = System.Buffers.ArrayPool<byte>.Shared;
            var free = new List<byte[]>();
            for (int s = Math.Max(16, size / 2); s <= size * 4; s *= 2)
                for (int i = 0; i < 3; i++) free.Add(pool.Rent(s));
            foreach (var a in free) a.AsSpan().Fill(0xEE);
            foreach (var a in free) pool.Return(a);
        }
    }

    sealed class HelloThenSink(byte[] hello) : MemoryStream(hello) {
        public override void Write(byte[] b, int o, int c) { }
        public override void Write(ReadOnlySpan<byte> b) { }
        public override Task WriteAsync(byte[] b, int o, int c, CancellationToken ct) => Task.CompletedTask;
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b, CancellationToken ct = default) => ValueTask.CompletedTask;
    }

    [Test]
    public async Task FragmentedDeliveryByteByByte() {
        var srv = new FakeServer(0xAAAA5555, 0x5555AAAA);
        byte[] all = srv.HelloFrame.Concat(srv.Frame(Inbound.MoveResult, w => w.WriteByte(0))).Concat(srv.Frame(Inbound.SyncNumber, w => w.WriteByte(9))).ToArray();
        var ch = new MapleChannel(new OneByteStream(all));
        await ch.ReadHandshakeAsync();
        Assert.That((await ch.ReadPacketAsync()).Opcode, Is.EqualTo((ushort) Inbound.MoveResult));
        var p = await ch.ReadPacketAsync();
        Assert.That(SyncNumber.Read(p.Reader()).Number, Is.EqualTo(9));
    }

    /// <summary>A stream that hands out one byte per read, like the worst TCP segmentation.</summary>
    sealed class OneByteStream : Stream {
        readonly byte[] data; int pos;
        public OneByteStream(byte[] d) { data = d; }
        public override int Read(byte[] buffer, int offset, int count) { if (pos >= data.Length || count == 0) return 0; buffer[offset] = data[pos++]; return 1; }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => pos; set => throw new NotSupportedException(); }
        public override void Flush() { } public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException(); public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    [Test]
    public void WrongVersionIsRejected() {
        // the receiving side throws when the decoded sequence base is not the version: a desynchronised iv is detected, not decoded
        var srv = new FakeServer(1, 2);
        var ch = new MapleChannel(new MemoryStream());
        ch.SetCiphers(new MapleCipher.Encryptor(2525, 2, 23), new MapleCipher.Decryptor(2525, 12345, 23));
        ch.Feed(srv.Frame(Inbound.MoveResult));
        Assert.Throws<ArgumentException>(() => ch.TryRead(out _));
    }

    [Test]
    public void IvStepMatchesCrt() => Assert.That(Handshake.Step(1), Is.EqualTo(214013u + 2531011u));
}
