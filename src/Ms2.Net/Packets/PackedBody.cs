using System.IO.Compression;

namespace Ms2.Net.Packets;

/// <summary>A body of the extensions ServerWindows and ServerBlocks as it came. It is unpacked when it is first asked for, so a message
/// that is over a rate costs no more than its own bytes.</summary>
internal sealed class PackedBody(byte packing, byte[] data, int raw, int most) {
    byte[] json;
    bool opened;

    /// <summary>The unpacked UTF-8 text, or null when it does not unpack to the size it was told, or that is more than it may have.</summary>
    public byte[] Json {
        get {
            if (opened) return json;
            opened = true;
            return json = raw < 0 || raw > most ? null : packing switch {
                0 => raw == data.Length ? data : null,
                1 => Inflate(data, raw),
                _ => null,
            };
        }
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
