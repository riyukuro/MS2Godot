using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Unicode;
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>The numbers both sides of the extension ServerBlocks hold to (docs/server-blocks.md, "Limits"). A server stays below them;
/// whatever one sends over them is left out here, and nothing it sends can make this client keep more.</summary>
public static class ServerBlockLimits {
    /// <summary>Bodies, unpacked: a panel on the HUD, the filling of a place, all that is held together, all words together.</summary>
    public const int HudBody = 16 << 10, PlaceBody = 64 << 10, HeldBodies = 256 << 10, WordBodies = 16 << 10;
    public const int BodyDepth = 16, HudPanels = 3, Places = 10;
    public const int Shows = 20;
    public const double ShowsIn = 10;

    /// <summary>Numbers of values, counted over all panels: three live tables of 64 rows and 16 columns.</summary>
    public const int ValueNumbers = 3 * 64 * 16;
    public const int ValueText = 80, ValuesPacket = 4 << 10, ValuesPerSecond = 16 << 10, ValuesAtOnce = 32 << 10;
    public const double ValuesEvery = 0.25;

    public const int MarksPacket = 32 << 10, MarksPerSecond = 16 << 10, MarksAtOnce = 64 << 10;
    public const double MarksEvery = 0.1;
    public const int MarksAtPlaces = 256, MarksOnTags = 256, MarkBody = 1 << 10, MarkText = 24, MarksThrough = 8;
    public const int Coordinate = 1_000_000, Near = 5000, Radius = 3000, MarkSeconds = 86400;

    public const int WordsPerSecond = 5, WordsAtOnce = 10;

    /// <summary>What this client sends.</summary>
    public const int Hello = 8 << 10, Names = 512, Press = 2 << 10, Handed = 20, HandedText = 500, Name = 40, Language = 16;
    public const int PressesPerSecond = 5;
    /// <summary>The seconds between two words to the server on what is on the screen, for one panel or place.</summary>
    public const double AskedEvery = 2;

    /// <summary>A panel, or all marks, go at so many times the allowed rate over so many seconds.</summary>
    public const int FloodTimes = 4, FloodIn = 5;
}

/// <summary>What a name of the hello is a name of.</summary>
public enum ServerBlockGroup : byte {
    /// <summary>A part of a panel.</summary>
    Part = 0,
    /// <summary>"hud", a place in a window of the game, or a spot of a mark: mark.world, mark.map, mark.edge, mark.tag.</summary>
    Place = 1,
    /// <summary>A sign a mark can have.</summary>
    Sign = 2,
    Word = 3,
    /// <summary>A class of the server's pack.</summary>
    Class = 4,
}

/// <summary>A value of a panel: its number there, and a whole number, or a text when <c>Text</c> is one.</summary>
public readonly record struct ServerBlockValue(ushort Number, long Whole, string Text = null);

/// <summary>One change to the marks. <c>Json</c>: the mark, for one that is put.</summary>
public readonly record struct ServerBlockMark(ServerBlockMark.Act Does, uint Id, byte[] Json = null, int X = 0, int Y = 0, int Z = 0) {
    public enum Act : byte { Put = 0, Move = 1, Remove = 2, RemoveAll = 3 }
}

/// <summary>
/// Inbound Extension ServerBlocks (docs/server-blocks.md, "The exchange"): the command byte, a kind byte, then the kind's fields. A
/// <c>Json</c> is the unpacked UTF-8 body, null when it did not unpack within its limit, so that the reader of the message can still
/// close the panel it names. An envelope that does not read throws <see cref="InvalidDataException"/> and nothing else. An entry of a
/// list that is over a limit is left out and counted in <see cref="LeftOut"/>.
/// </summary>
public abstract record ServerBlockMessage {
    /// <summary>The version of the exchange this client speaks.</summary>
    public const byte Format = 1;

    /// <summary>The bytes of the packet: what the rates are counted in.</summary>
    public int Bytes { get; init; }
    public int LeftOut { get; private init; }

    /// <summary>A panel, or the filling of a place. <c>Pack</c>: the name of a panel in the server's pack, instead of a body.</summary>
    public sealed record Show(uint Panel, uint State, bool ForMap, byte[] Json, string Pack) : ServerBlockMessage;
    public sealed record Values(uint Panel, uint State, ServerBlockValue[] Each) : ServerBlockMessage;
    public sealed record Hide(uint Panel) : ServerBlockMessage;
    public sealed record Marks(ServerBlockMark[] Each) : ServerBlockMessage;
    /// <summary>A word with its values; <c>Back</c>: back to normal.</summary>
    public sealed record Word(string Name, bool Back, byte[] Json) : ServerBlockMessage;

    /// <summary>The message an Extension packet carries for a connection that agreed on <paramref name="agreed"/>: null for another
    /// command or a kind this client does not know, and null unread when the connection did not agree on ServerBlocks. Throws when an
    /// agreed one does not read.</summary>
    public static ServerBlockMessage Accept(ExtensionSet agreed, RawPacket p) =>
        agreed.Has(ServerExtension.ServerBlocks) && ChannelLoadAnswer.CommandOf(p) == ExtensionCommand.ServerBlocks ? Read(p.Body) : null;

    /// <summary>Reads an Extension packet body that starts with the ServerBlocks command.</summary>
    public static ServerBlockMessage Read(ReadOnlySpan<byte> packet) {
        var r = new Reader(packet);
        if (r.Byte() != (byte) ExtensionCommand.ServerBlocks) throw Bad("with another command");
        byte kind = r.Byte();
        int left = 0;
        ServerBlockMessage message;
        switch (kind) {
            case 1: message = ReadShow(ref r); break;
            case 2: message = ReadValues(ref r, packet.Length, out left); break;
            case 3: message = new Hide(r.Panel()); break;
            case 4: message = ReadMarks(ref r, packet.Length, out left); break;
            case 5:
                byte back = r.Byte();
                if (back > 1) throw Bad($"with a word of kind {back}");
                string name = r.Name();
                message = new Word(name, back == 1, back == 1 ? null : Body(ref r, r.Byte(), ServerBlockLimits.WordBodies));
                break;
            default: return null;       // a later format's kind: skipped like an unknown command
        }
        if (!r.AtEnd) throw Bad($"kind {kind} with bytes behind its end");
        return message with { Bytes = packet.Length, LeftOut = left };
    }

    static Show ReadShow(ref Reader r) {
        uint panel = r.Panel(), state = r.UInt();
        byte ends = r.Byte(), packing = r.Byte();
        if (ends > 1) throw Bad($"with a panel that ends with {ends}");
        // the body says whether it is for the HUD, so the smaller limit of that waits until it is read
        return packing == 2 ? new(panel, state, ends == 1, null, r.Name()) : new(panel, state, ends == 1, Body(ref r, packing, ServerBlockLimits.PlaceBody), null);
    }

    static Values ReadValues(ref Reader r, int size, out int left) {
        if (size > ServerBlockLimits.ValuesPacket) throw Bad($"with values of {size} bytes");
        uint panel = r.Panel(), state = r.UInt();
        int count = r.Short(), n = 0;
        // an empty text is the shortest
        if (count * 5 > r.Left) throw Bad($"with {count} values in {r.Left} bytes");
        var each = new ServerBlockValue[count];
        for (int i = 0; i < count; i++) {
            ushort number = r.Short();
            byte type = r.Byte();
            switch (type) {
                case 0: each[n++] = new(number, r.Int()); break;
                case 1: each[n++] = new(number, r.Long()); break;
                case 2:
                    if (Line(r.Take(r.Short()), ServerBlockLimits.ValueText) is { } text) each[n++] = new(number, 0, text);
                    break;
                default: throw Bad($"with a value of type {type}");
            }
        }
        left = count - n;
        return new(panel, state, n == count ? each : each[..n]);
    }

    static Marks ReadMarks(ref Reader r, int size, out int left) {
        if (size > ServerBlockLimits.MarksPacket) throw Bad($"with marks of {size} bytes");
        int count = r.Short(), n = 0;
        if (count * 5 > r.Left) throw Bad($"with {count} marks in {r.Left} bytes");
        var each = new ServerBlockMark[count];
        for (int i = 0; i < count; i++) {
            var does = (ServerBlockMark.Act) r.Byte();
            uint id = r.UInt();
            switch (does) {
                case ServerBlockMark.Act.Put:
                    var json = r.Take(r.Short());
                    if (id != 0 && json.Length <= ServerBlockLimits.MarkBody) each[n++] = new(does, id, json.ToArray());
                    break;
                case ServerBlockMark.Act.Move:
                    int x = r.Int(), y = r.Int(), z = r.Int();
                    if (id != 0 && IsPlace(x, y, z)) each[n++] = new(does, id, null, x, y, z);
                    break;
                case ServerBlockMark.Act.Remove when id != 0: each[n++] = new(does, id); break;
                case ServerBlockMark.Act.RemoveAll when id == 0: each[n++] = new(does, 0); break;
                case ServerBlockMark.Act.Remove or ServerBlockMark.Act.RemoveAll: break;
                default: throw Bad($"with a mark of act {(byte) does}");
            }
        }
        left = count - n;
        return new(n == count ? each : each[..n]);
    }

    /// <summary>A point a mark may have.</summary>
    public static bool IsPlace(long x, long y, long z) =>
        x is >= -ServerBlockLimits.Coordinate and <= ServerBlockLimits.Coordinate && y is >= -ServerBlockLimits.Coordinate and <= ServerBlockLimits.Coordinate
        && z is >= -ServerBlockLimits.Coordinate and <= ServerBlockLimits.Coordinate;

    /// <summary>A name of a part, place, sign, word, panel or button: 1 to 40 of a to z, 0 to 9 and _ - . (no path: no slash).</summary>
    public static bool IsName(string name) {
        if (name == null || name.Length is 0 or > ServerBlockLimits.Name) return false;
        foreach (char c in name)
            if (!IsNameLetter(c)) return false;
        return true;
    }

    static bool IsNameLetter(int c) => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' or '.';

    /// <summary>A text of one line that shows as it is: the strict filter, and no tower of marks that would draw over the line above.</summary>
    public static bool IsLine(string text) {
        if (!ServerDataOffer.Showable(text)) return false;
        int marks = 0;
        foreach (var rune in text.EnumerateRunes()) {
            marks = Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark ? marks + 1 : 0;
            if (marks > 4) return false;
        }
        return true;
    }

    // a text in one line that shows as it is, or null
    static string Line(ReadOnlySpan<byte> bytes, int most) {
        if (bytes.Length > most * 4 || !Utf8.IsValid(bytes)) return null;
        string text = Encoding.UTF8.GetString(bytes);
        return text.Length <= most && IsLine(text) ? text : null;
    }

    static byte[] Body(ref Reader r, byte packing, int most) {
        int raw = r.Int(), size = r.Int();
        if (size < 0 || size > r.Left) throw Bad($"with a body of {size} bytes");
        var data = r.Take(size);
        if (raw < 0 || raw > most) return null;
        return packing switch {
            0 => raw == size ? data.ToArray() : null,
            1 => Inflate(data.ToArray(), raw),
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

    static InvalidDataException Bad(string what) => new("extension ServerBlocks " + what);

    ref struct Reader(ReadOnlySpan<byte> bytes) {
        ReadOnlySpan<byte> left = bytes;

        public readonly int Left => left.Length;
        public readonly bool AtEnd => left.IsEmpty;

        public ReadOnlySpan<byte> Take(int count) {
            if (count > left.Length) throw Bad("that ends too early");
            var taken = left[..count];
            left = left[count..];
            return taken;
        }

        public byte Byte() => Take(1)[0];
        public ushort Short() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        public int Int() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        public uint UInt() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        public long Long() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));
        public uint Panel() => UInt() is var panel and not 0 ? panel : throw Bad("for panel 0");

        public string Name() {
            var bytes = Take(Byte());
            if (bytes.Length is 0 or > ServerBlockLimits.Name) throw Bad("with a name that is none");
            foreach (byte b in bytes)
                if (!IsNameLetter(b)) throw Bad("with a name that is none");
            return Encoding.ASCII.GetString(bytes);
        }
    }
}

/// <summary>Outbound Extension ServerBlocks: what the three kinds share.</summary>
public abstract record ServerBlockOut(byte Kind) : IOutPacket {
    public Outbound Op => Outbound.Extension;

    public void Write(ByteWriter w) {
        w.WriteByte((byte) ExtensionCommand.ServerBlocks);
        w.WriteByte(Kind);
        WriteFields(w);
    }

    protected abstract void WriteFields(ByteWriter w);

    /// <summary>u8 byte count, then the bytes. Names are letters, digits and a few signs, so a byte is a character.</summary>
    protected static void Name(ByteWriter w, string s) {
        w.WriteByte((byte) s.Length);
        w.WriteBytes(Encoding.ASCII.GetBytes(s));
    }
}

/// <summary>A name this client knows, with the version of it.</summary>
public readonly record struct ServerBlockName(ServerBlockGroup Group, string Name, byte Version = 1);

/// <summary>
/// The hello: once a game connection that agreed on the extension, before the key. It carries what this client knows, its language and
/// whether it runs on a phone, and nothing else of the player or the machine. What does not fit the message is left out from the end.
/// </summary>
public sealed record ServerBlockHello(bool Phone, string Language, IReadOnlyList<ServerBlockName> Names) : ServerBlockOut(0) {
    protected override void WriteFields(ByteWriter w) {
        string language = Language is { Length: <= ServerBlockLimits.Language } l && l.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? l : "";
        w.WriteByte(ServerBlockMessage.Format);
        w.WriteByte((byte) (Phone ? 1 : 0));
        Name(w, language);
        int size = 1 + 3 + language.Length + 2;      // the kind is counted, the command is not
        var fit = new HashSet<ServerBlockName>();
        foreach (var name in Names) {
            if (!IsHelloName(name.Name) || name.Version == 0 || fit.Contains(name)) continue;
            if (fit.Count == ServerBlockLimits.Names || size + 3 + name.Name.Length > ServerBlockLimits.Hello) break;
            size += 3 + name.Name.Length;
            fit.Add(name);
        }
        w.WriteShort((short) fit.Count);
        foreach (var name in fit) {
            w.WriteByte((byte) name.Group);
            Name(w, name.Name);
            w.WriteByte(name.Version);
        }
    }

    static bool IsHelloName(string name) => name is { Length: > 0 and <= ServerBlockLimits.Name } && ServerBlockMessage.IsName(name.Replace(':', '.'));
}

/// <summary>What a place hands over with a press: a whole number, or a text when <c>Text</c> is one.</summary>
public readonly record struct ServerBlockHanded(string Name, long Whole, string Text = null);

/// <summary>The player pressed a button: in which state of which panel, and what the place hands over.</summary>
public sealed record ServerBlockPress(uint Panel, uint State, string Part, string Row, string Button, IReadOnlyList<ServerBlockHanded> Handed) : ServerBlockOut(6) {
    protected override void WriteFields(ByteWriter w) {
        w.WriteInt((int) Panel);
        w.WriteInt((int) State);
        Name(w, Part);
        Name(w, Row);
        Name(w, Button);
        w.WriteByte((byte) Handed.Count);
        foreach (var one in Handed) {
            Name(w, one.Name);
            w.WriteByte((byte) (one.Text == null ? 0 : 1));
            if (one.Text == null) { w.WriteLong(one.Whole); continue; }
            var text = Encoding.UTF8.GetBytes(one.Text);
            w.WriteShort((short) text.Length);
            w.WriteBytes(text);
        }
    }

    /// <summary>Whether a server can take it: the limits of a press.</summary>
    public bool Fits {
        get {
            if (Handed.Count > ServerBlockLimits.Handed) return false;
            int size = 1 + 8 + 3 + Part.Length + Row.Length + Button.Length + 1;
            foreach (var one in Handed) {
                if (!ServerBlockMessage.IsName(one.Name) || one.Text != null && (one.Text.Length > ServerBlockLimits.HandedText || one.Text.Any(char.IsControl))) return false;
                size += 2 + one.Name.Length + (one.Text == null ? 8 : 2 + Encoding.UTF8.GetByteCount(one.Text));
            }
            return size <= ServerBlockLimits.Press;
        }
    }
}

/// <summary>What the player sees of a panel or place. Why one is not on the screen is never said.</summary>
public enum ServerBlockSight : byte { Opened = 0, Hidden = 1, Shown = 2 }

public sealed record ServerBlockAsked(ServerBlockSight What, uint Panel) : ServerBlockOut(7) {
    protected override void WriteFields(ByteWriter w) {
        w.WriteByte((byte) What);
        w.WriteInt((int) Panel);
    }
}
