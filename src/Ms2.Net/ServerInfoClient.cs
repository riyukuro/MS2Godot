using System.Net.Sockets;
using System.Security.Cryptography;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Net;

/// <summary>
/// Asks a login server what it tells of itself for the server list (extension ServerInfo, docs/server-extensions.md), on a connection
/// of its own that never logs in. Nothing is sent before the server's hello offered it, and nothing of the player is sent at all: the
/// version answer every client of that version gives, and the two questions. What the server may send is limited in time and in size.
/// </summary>
public sealed class ServerInfoClient : IDisposable {
    /// <summary>The longest wait for the connection and the info, and for the picture.</summary>
    public const int InfoMs = 3000, PictureMs = 15000;
    /// <summary>The largest picture, and what may come besides it: the info and the packets every login connection gets.</summary>
    public const int MaxPicture = 512 << 10, MaxOther = 64 << 10;

    readonly TcpClient socket;
    readonly Capped stream;
    readonly MapleChannel channel;
    ExtensionSet agreed;

    ServerInfoClient() {
        socket = new TcpClient { NoDelay = true };
        stream = new Capped(() => socket.GetStream(), MaxOther);
        channel = new MapleChannel(stream);
    }

    /// <summary>The connection, and the server's info in <see cref="Info"/>; null when it does not offer one. Throws when it does not answer
    /// as agreed or in time.</summary>
    public static async Task<ServerInfoClient> Ask(string host, int port, CancellationToken stop) {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(InfoMs);
        var client = new ServerInfoClient();
        try {
            if (await client.AskInfo(host, port, limit.Token).ConfigureAwait(false)) return client;
        } catch { client.Dispose(); throw; }
        client.Dispose();
        return null;
    }

    public ServerInfoAnswer Info { get; private set; }

    async Task<bool> AskInfo(string host, int port, CancellationToken stop) {
        await socket.ConnectAsync(host, port, stop).AsTask().WaitAsync(stop).ConfigureAwait(false);   // the system's lookup of a name does not stop by itself
        var hello = await channel.ReadHandshakeAsync(stop).ConfigureAwait(false);
        agreed = hello.Offer.Intersect(ExtensionSet.Of(ServerExtension.ServerInfo));
        if (agreed.IsEmpty) return false;
        await channel.SendAsync(ResponseVersion.For(channel.Profile) with { Request = agreed }, stop).ConfigureAwait(false);
        await channel.SendAsync(new ServerInfoAsk(false), stop).ConfigureAwait(false);
        while (Info == null) Info = ServerInfoAnswer.Accept(agreed, await Next(stop).ConfigureAwait(false));
        return true;
    }

    /// <summary>The picture of <see cref="Info"/>, whose bytes have the hash the info named. Throws when it is none of this size, does not come
    /// whole, in order and in time, or is another one.</summary>
    public async Task<byte[]> Picture(CancellationToken stop) {
        if (Info?.Picture == null || Info.PictureSize is <= 0 or > MaxPicture) throw new InvalidDataException($"a server picture of {Info?.PictureSize} bytes");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(PictureMs);
        stream.Room += Info.PictureSize;
        await channel.SendAsync(new ServerInfoAsk(true), limit.Token).ConfigureAwait(false);
        var picture = new byte[Info.PictureSize];
        for (int have = 0; have < picture.Length;) {
            if (ServerPicturePiece.Accept(agreed, await Next(limit.Token).ConfigureAwait(false)) is not { } piece) continue;
            if (piece.Offset != have || piece.Bytes.Length == 0 || piece.Bytes.Length > picture.Length - have) throw new InvalidDataException($"a piece of a server picture at {piece.Offset}, not {have}");
            piece.Bytes.CopyTo(picture, have);
            have += piece.Bytes.Length;
        }
        if (Convert.ToHexString(SHA256.HashData(picture)).ToLowerInvariant() != Info.Picture) throw new InvalidDataException("a server picture with another hash");
        return picture;
    }

    /// <summary>The next Extension packet; the others are for who logs in.</summary>
    async Task<RawPacket> Next(CancellationToken stop) {
        while (true) {
            var p = await channel.ReadPacketAsync(stop).ConfigureAwait(false);
            if (channel.Profile.Is(p.Opcode, Inbound.Extension)) return p;
        }
    }

    public void Dispose() => socket.Dispose();

    /// <summary>The connection's stream, which ends with an error once more than <see cref="Room"/> bytes came: the channel keeps a packet
    /// until it is whole, and its length is the server's word.</summary>
    sealed class Capped(Func<Stream> inner, long room) : Stream {
        public long Room = room;

        public override async ValueTask<int> ReadAsync(Memory<byte> into, CancellationToken stop = default) {
            int n = await inner().ReadAsync(into, stop).ConfigureAwait(false);
            return (Room -= n) >= 0 ? n : throw new InvalidDataException("the server sends more than its info can have");
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken stop = default) => inner().WriteAsync(bytes, stop);
        public override Task FlushAsync(CancellationToken stop) => Task.CompletedTask;
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] into, int at, int count) => throw new NotSupportedException();
        public override void Write(byte[] bytes, int at, int count) => throw new NotSupportedException();
        public override long Seek(long to, SeekOrigin from) => throw new NotSupportedException();
        public override void SetLength(long length) => throw new NotSupportedException();
    }
}
