using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Tests;

/// <summary>A login server that tells of itself: every connection gets the hello and the answers set here, and what each of them sent is kept.</summary>
public sealed class FakeInfoServer : IDisposable {
    readonly TcpListener listener = new(IPAddress.Loopback, 0);
    readonly CancellationTokenSource end = new();
    public int Port { get; }
    public ExtensionSet? Offer = ExtensionSet.Of(ServerExtension.ServerInfo, ServerExtension.WebLogin);
    /// <summary>What answers the question for the info and the one for the picture: Extension bodies, one packet each.</summary>
    public byte[][] Info = { Answer() }, Picture = { };
    /// <summary>Bytes put behind the answer as they are.</summary>
    public byte[] Raw = { };
    /// <summary>What each connection sent: opcode and body of every packet.</summary>
    public readonly List<List<(ushort Op, byte[] Body)>> Sent = new();
    public int Connections { get { lock (Sent) return Sent.Count; } }
    public int Asked(byte kind) { lock (Sent) return Sent.Sum(c => c.Count(p => p.Op == (ushort) Outbound.Extension && p.Body.AsSpan().SequenceEqual(new byte[] { 16, kind }))); }

    public FakeInfoServer() {
        listener.Start();
        Port = ((IPEndPoint) listener.LocalEndpoint).Port;
        _ = Serve();
    }

    async Task Serve() {
        try { while (true) _ = Serve(await listener.AcceptTcpClientAsync(end.Token)); }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { }
    }

    async Task Serve(TcpClient client) {
        var sent = new List<(ushort, byte[])>();
        lock (Sent) Sent.Add(sent);
        try {
            using (client) {
                var srv = new FakeServer(1, 2, offer: Offer);
                var s = client.GetStream();
                await s.WriteAsync(srv.HelloFrame, end.Token);
                while (true) {
                    var head = new byte[6];
                    await s.ReadExactlyAsync(head, end.Token);
                    var frame = new byte[6 + BitConverter.ToInt32(head, 2)];
                    head.CopyTo(frame, 0);
                    await s.ReadExactlyAsync(frame.AsMemory(6), end.Token);
                    var (op, body) = srv.Read(frame);
                    lock (Sent) sent.Add((op, body));
                    if (op != (ushort) Outbound.Extension) continue;
                    foreach (var answer in body[1] == 0 ? Info : Picture) await s.WriteAsync(srv.Frame(Inbound.Extension, w => w.WriteBytes(answer)), end.Token);
                    if (Raw.Length > 0) await s.WriteAsync(Raw, end.Token);
                }
            }
        } catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or SocketException) { }
    }

    public void Dispose() { end.Cancel(); listener.Stop(); }

    // ---- the packets

    public static (byte, byte[]) Field(byte id, int value) => (id, BitConverter.GetBytes(value));
    public static (byte, byte[]) Field(byte id, string text) => (id, Encoding.UTF8.GetBytes(text));
    public static (byte, byte[]) PictureField(byte[] file, int? size = null) => (6, SHA256.HashData(file).Concat(BitConverter.GetBytes(size ?? file.Length)).ToArray());

    public static byte[] Answer(params (byte Id, byte[] Bytes)[] fields) => AnswerOf(1, fields);
    public static byte[] AnswerOf(byte version, params (byte Id, byte[] Bytes)[] fields) {
        var w = new ByteWriter();
        w.WriteByte(16); w.WriteByte(0); w.WriteByte(version); w.WriteShort((short) fields.Length);
        foreach (var (id, bytes) in fields) { w.WriteByte(id); w.WriteShort((short) bytes.Length); w.WriteBytes(bytes); }
        return w.Buffer[..w.Length];
    }

    public static byte[] Piece(int offset, byte[] bytes) {
        var w = new ByteWriter();
        w.WriteByte(16); w.WriteByte(1); w.WriteInt(offset); w.WriteShort((short) bytes.Length); w.WriteBytes(bytes);
        return w.Buffer[..w.Length];
    }
    public static byte[][] Pieces(byte[] file, int each = 16 << 10) =>
        Enumerable.Range(0, (file.Length + each - 1) / each).Select(i => Piece(i * each, file[(i * each)..Math.Min(file.Length, (i + 1) * each)])).ToArray();
}
