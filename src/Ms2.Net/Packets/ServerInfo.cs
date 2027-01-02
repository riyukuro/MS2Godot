using System.Text;
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Outbound Extension ServerInfo (docs/server-extensions.md): a byte, 0 for the info and 1 for its picture. It says nothing of the
/// player or of this client.
/// </summary>
public sealed record ServerInfoAsk(bool Picture) : IOutPacket {
    public Outbound Op => Outbound.Extension;
    public void Write(ByteWriter w) { w.WriteByte((byte) ExtensionCommand.ServerInfo); w.WriteByte((byte) (Picture ? 1 : 0)); }
}

/// <summary>
/// Inbound Extension ServerInfo, kind 0: what a server tells of itself, as it was sent. None of it was looked at but for its form: who
/// shows it checks every field. A field that was not sent is null.
/// </summary>
public sealed record ServerInfoAnswer {
    public const int HashBytes = 32;
    const int RatesBytes = 16;
    /// <summary>The layout this client reads; a field with an id it does not know is skipped, so a new field needs no new one.</summary>
    public const byte Version = 1;

    public int? Players { get; init; }
    public int? Most { get; init; }
    public string Text { get; init; }
    public string Discord { get; init; }
    public string Website { get; init; }
    /// <summary>The SHA-256 of the picture in small hex letters, and its size in bytes.</summary>
    public string Picture { get; init; }
    public int PictureSize { get; init; }
    /// <summary>The live rates of now; a server with 1x does not send them.</summary>
    public ServerRateSet? Rates { get; init; }
    /// <summary>Seconds until they end.</summary>
    public int? RatesLeft { get; init; }

    /// <summary>The info an Extension packet carries for a connection that agreed on <paramref name="agreed"/>: null for another command or
    /// kind, and null unread when the connection did not agree on it. Throws when an agreed one does not read.</summary>
    public static ServerInfoAnswer Accept(ExtensionSet agreed, RawPacket p) => ServerPicturePiece.Is(agreed, p, 0) ? Read(p.Reader()) : null;

    public static ServerInfoAnswer Read(ByteReader r) {
        if (r.ReadByte() != (byte) ExtensionCommand.ServerInfo || r.ReadByte() != 0) throw new InvalidDataException("not an extension ServerInfo");
        if (r.ReadByte() is not Version and var other) throw new InvalidDataException($"extension ServerInfo of version {other}");
        var info = new ServerInfoAnswer();
        for (int left = r.ReadUShort(); left > 0; left--) {
            byte id = r.ReadByte();
            var bytes = r.ReadBytes(r.ReadUShort());
            info = id switch {
                1 => info with { Players = Number(id, bytes, 0, 4) },
                2 => info with { Most = Number(id, bytes, 0, 4) },
                3 => info with { Text = Encoding.UTF8.GetString(bytes) },
                4 => info with { Discord = Encoding.UTF8.GetString(bytes) },
                5 => info with { Website = Encoding.UTF8.GetString(bytes) },
                6 => info with { PictureSize = Number(id, bytes, HashBytes, HashBytes + 4), Picture = Convert.ToHexString(bytes, 0, HashBytes).ToLowerInvariant() },
                7 => info with { Rates = new(Number(id, bytes, 0, RatesBytes), Number(id, bytes, 4, RatesBytes), Number(id, bytes, 8, RatesBytes), Number(id, bytes, 12, RatesBytes)) },
                8 => info with { RatesLeft = Number(id, bytes, 0, 4) },
                _ => info,
            };
        }
        r.ExpectEnd("Extension ServerInfo");
        return info;
    }

    static int Number(byte id, byte[] bytes, int at, int length) =>
        bytes.Length == length ? BitConverter.ToInt32(bytes, at) : throw new InvalidDataException($"extension ServerInfo field {id} of {bytes.Length} bytes");
}

/// <summary>Inbound Extension ServerInfo, kind 1: i32 offset, u16 count, that many bytes of the picture. The pieces come in order.</summary>
public sealed record ServerPicturePiece(int Offset, byte[] Bytes) {
    /// <summary>As <see cref="ServerInfoAnswer.Accept"/>.</summary>
    public static ServerPicturePiece Accept(ExtensionSet agreed, RawPacket p) => Is(agreed, p, 1) ? Read(p.Reader()) : null;

    public static ServerPicturePiece Read(ByteReader r) {
        if (r.ReadByte() != (byte) ExtensionCommand.ServerInfo || r.ReadByte() != 1) throw new InvalidDataException("not an extension ServerInfo picture");
        int offset = r.ReadInt();
        var piece = new ServerPicturePiece(offset, r.ReadBytes(r.ReadUShort()));
        r.ExpectEnd("Extension ServerInfo picture");
        return piece;
    }

    internal static bool Is(ExtensionSet agreed, RawPacket p, byte kind) =>
        agreed.Has(ServerExtension.ServerInfo) && ChannelLoadAnswer.CommandOf(p) == ExtensionCommand.ServerInfo && p.Body.Length > 1 && p.Body[1] == kind;
}
