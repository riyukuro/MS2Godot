using System.IO.Compression;
using System.Text;
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>Why a server opens a window (docs/server-windows.md, "When a window may open").</summary>
public enum ServerWindowCause : byte { None = 0, Act = 1, Npc = 2, Item = 3 }

/// <summary>
/// Inbound Extension ServerWindows (docs/server-windows.md, "The exchange"): the command byte, a kind byte, then the kind's fields. A
/// <c>Json</c> is the unpacked UTF-8 description; null when the body did not unpack within <see cref="MaxBody"/>, so that the reader of
/// the message can still answer for the window it names. An envelope that does not read throws, as every packet does.
/// </summary>
public abstract record ServerWindowMessage {
    /// <summary>The version of the exchange this client speaks.</summary>
    public const byte Format = 1;
    /// <summary>The most bytes a body has unpacked.</summary>
    public const int MaxBody = 65536;

    /// <summary>What the game menu shows of this server, after each entry and when it changes.</summary>
    public sealed record Offer(byte ServerFormat, byte[] Json) : ServerWindowMessage;
    public sealed record Open(uint Window, uint Revision, ServerWindowCause Cause, uint Act, byte[] Json) : ServerWindowMessage;
    public sealed record Change(uint Window, uint Revision, byte[] Json) : ServerWindowMessage;
    public sealed record Close(uint Window) : ServerWindowMessage;
    /// <summary>The answer to one press.</summary>
    public sealed record Answer(uint Window, uint Act, bool Done, byte[] Json) : ServerWindowMessage;

    /// <summary>The message an Extension packet carries for a connection that agreed on <paramref name="agreed"/>: null for another
    /// command or a kind this client does not know, and null unread when the connection did not agree on ServerWindows. Throws when an
    /// agreed one does not read.</summary>
    public static ServerWindowMessage Accept(ExtensionSet agreed, RawPacket p) =>
        agreed.Has(ServerExtension.ServerWindows) && ChannelLoadAnswer.CommandOf(p) == ExtensionCommand.ServerWindows ? Read(p.Reader()) : null;

    /// <summary>Reads an Extension packet body that starts with the ServerWindows command.</summary>
    public static ServerWindowMessage Read(ByteReader r) {
        if (r.ReadByte() != (byte) ExtensionCommand.ServerWindows) throw new InvalidDataException("not an extension ServerWindows");
        ServerWindowMessage message;
        switch (r.ReadByte()) {
            case 0: message = new Offer(r.ReadByte(), Body(r)); break;
            case 1:
                message = new Open(IdOf(r), (uint) r.ReadInt(), (ServerWindowCause) r.ReadByte(), (uint) r.ReadInt(), Body(r));
                break;
            case 2: message = new Change(IdOf(r), (uint) r.ReadInt(), Body(r)); break;
            case 3: message = new Close(IdOf(r)); break;
            case 4: message = new Answer(IdOf(r), (uint) r.ReadInt(), r.ReadByte() == 0, Body(r)); break;
            default: return null;       // a later format's kind: skipped like an unknown command
        }
        r.ExpectEnd("Extension ServerWindows");
        return message;
    }

    static uint IdOf(ByteReader r) {
        uint window = (uint) r.ReadInt();
        return window != 0 ? window : throw new InvalidDataException("extension ServerWindows for window 0");
    }

    static byte[] Body(ByteReader r) {
        byte packing = r.ReadByte();
        int raw = r.ReadInt(), size = r.ReadInt();
        if (size < 0 || size > r.Available) throw new InvalidDataException($"extension ServerWindows body of {size} bytes");
        var data = r.ReadBytes(size);
        if (raw < 0 || raw > MaxBody) return null;
        return packing switch {
            0 => raw == size ? data : null,
            1 => Inflate(data, raw),
            _ => null,
        };
    }

    // never unpacks more than one byte past the size it was told, so a small packet cannot take much memory
    static byte[] Inflate(byte[] data, int raw) {
        var result = new byte[raw];
        try {
            using var deflate = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
            return deflate.ReadAtLeast(result, raw, throwOnEndOfStream: false) == raw && deflate.ReadByte() < 0 ? result : null;
        } catch (InvalidDataException) { return null; }
    }
}

/// <summary>Outbound Extension ServerWindows: what the five kinds share.</summary>
public abstract record ServerWindowOut(byte Kind) : IOutPacket {
    public Outbound Op => Outbound.Extension;

    public void Write(ByteWriter w) {
        w.WriteByte((byte) ExtensionCommand.ServerWindows);
        w.WriteByte(Kind);
        WriteFields(w);
    }

    protected abstract void WriteFields(ByteWriter w);

    /// <summary>u8 byte count, then the UTF-8 bytes. Only names go this way: they are short by the format's own rule.</summary>
    protected static void Str(ByteWriter w, string s) {
        var bytes = Encoding.UTF8.GetBytes(s ?? "");
        if (bytes.Length > byte.MaxValue) throw new InvalidOperationException("a name in ServerWindows is at most 255 bytes");
        w.WriteByte((byte) bytes.Length);
        w.WriteBytes(bytes);
    }
}

/// <summary>The answer to a connection's first offer: this client's format, its language and the kinds of part it draws.</summary>
public sealed record ServerWindowHello(byte Format, string Language, IReadOnlyList<string> Parts) : ServerWindowOut(0) {
    protected override void WriteFields(ByteWriter w) {
        w.WriteByte(Format);
        Str(w, Language);
        w.WriteByte((byte) Parts.Count);
        foreach (string part in Parts) Str(w, part);
    }
}

/// <summary>The player chose an entry of the offer.</summary>
public sealed record ServerWindowAsk(uint Act, string Entry) : ServerWindowOut(1) {
    protected override void WriteFields(ByteWriter w) {
        w.WriteInt((int) Act);
        Str(w, Entry);
    }
}

/// <summary>The player pressed a button: which one, in which row (empty outside a list), the revision on the screen, and the value of
/// every number and choice of the window.</summary>
public sealed record ServerWindowPress(uint Act, uint Window, uint Revision, string Part, string Row, string Button,
    IReadOnlyList<(string Part, int Value)> Values) : ServerWindowOut(2) {
    protected override void WriteFields(ByteWriter w) {
        w.WriteInt((int) Act);
        w.WriteInt((int) Window);
        w.WriteInt((int) Revision);
        Str(w, Part);
        Str(w, Row);
        Str(w, Button);
        w.WriteByte((byte) Values.Count);
        foreach (var (part, value) in Values) { Str(w, part); w.WriteInt(value); }
    }
}

/// <summary>The window went, by the player or because this client did not take it.</summary>
public sealed record ServerWindowClosed(uint Window) : ServerWindowOut(3) {
    protected override void WriteFields(ByteWriter w) => w.WriteInt((int) Window);
}

/// <summary>A change did not fit the window on the screen: the server sends it whole.</summary>
public sealed record ServerWindowAgain(uint Window) : ServerWindowOut(4) {
    protected override void WriteFields(ByteWriter w) => w.WriteInt((int) Window);
}
