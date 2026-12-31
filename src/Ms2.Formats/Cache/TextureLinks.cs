using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Ms2.Formats.Pack;

namespace Ms2.Formats.Cache;

/// <summary>
/// Which file of a <see cref="TextureStore"/> an archive entry's picture is in, so that a later visit takes the converted
/// picture without reading, decrypting, inflating and hashing the original to learn its name. A link counts only while the
/// entry's <see cref="PackSet.EntryStamp"/> is the one it was made with; for any other the caller reads the original, whose
/// hash finds the same picture again when only the archive's file was touched or moved. The table is one file, read
/// whole at its first use; new links are appended to it, each with a checksum of its own, and one that is not whole is
/// passed over. All members may be called from any thread.
/// </summary>
public sealed class TextureLinks
{
    /// <summary>The name of the table beside the store's folders.</summary>
    public const string FileName = "entries.links";

    /// <summary>Part of the file's head. A change of what is done to a picture between the archive and the converter (the
    /// dropped level, the completed chain) takes another number: the links of the old way are dropped.</summary>
    const uint Version = 1;

    const uint Magic = 0x4b4e4c54;   // "TLNK"
    internal const int Head = 8, Row = 96;

    /// <summary>The most links kept: more than a store at its size limit has pictures. Past it the table starts anew.</summary>
    internal const int Most = 1 << 16;

    /// <summary>A place in the store: the hash that names the file, and the bytes its picture saved by its dropped largest level.</summary>
    public readonly record struct Link(UInt128 KeyHigh, uint KeyLow, int Dropped)
    {
        /// <summary>The key as <see cref="TextureStore.KeyOf"/> gives it.</summary>
        public string Key => KeyHigh.ToString("x32") + KeyLow.ToString("x8");

        public static Link Of(string key, int dropped) => new(
            UInt128.Parse(key.AsSpan(0, 32), System.Globalization.NumberStyles.AllowHexSpecifier),
            uint.Parse(key.AsSpan(32, 8), System.Globalization.NumberStyles.AllowHexSpecifier), dropped);
    }

    readonly string path;
    readonly object gate = new();
    readonly Dictionary<(ulong Name, bool Halved), (PackSet.EntryStamp Stamp, Link Link)> links = new();
    readonly List<byte> waiting = new();
    bool writing;

    /// <summary>Reads the table of the store in <paramref name="dir"/>; one that is missing, damaged or of another version is empty.</summary>
    public TextureLinks(string dir)
    {
        path = Path.Combine(dir, FileName);
        byte[] file;
        try { file = File.Exists(path) ? File.ReadAllBytes(path) : Array.Empty<byte>(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { file = Array.Empty<byte>(); }
        if (file.Length < Head || BinaryPrimitives.ReadUInt32LittleEndian(file) != Magic || BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4)) != Version)
        {
            anew = true;
            return;
        }
        int rows = 0;
        for (int at = Head; at + Row <= file.Length; at += Row, rows++) Take(file.AsSpan(at, Row));
        // a stopped write left a piece of a row, or most rows are of entries that changed since: written anew with the next link
        anew = (file.Length - Head) % Row != 0 || rows > 2 * links.Count + 64 || links.Count >= Most;
        if (links.Count >= Most) links.Clear();
    }

    /// <summary>The next write replaces the file with all links, where it otherwise appends the new ones.</summary>
    bool anew;

    /// <summary>The links known now.</summary>
    public int Count { get { lock (gate) return links.Count; } }

    /// <summary>The link made for the entry with this stamp, or null: there is none, or the entry is not the same any more.</summary>
    public Link? Find(in PackSet.EntryStamp stamp, bool halved)
    {
        lock (gate) return links.TryGetValue((stamp.Name, halved), out var l) && l.Stamp == stamp ? l.Link : null;
    }

    /// <summary>Adds a link in place of the entry's older one; whether <see cref="Write"/> has something to do that no other
    /// thread's <see cref="Write"/> does already.</summary>
    public bool Add(in PackSet.EntryStamp stamp, bool halved, in Link link)
    {
        lock (gate)
        {
            if (links.TryGetValue((stamp.Name, halved), out var old) && old.Stamp == stamp && old.Link == link) return false;
            if (links.Count >= Most) { links.Clear(); anew = true; }
            links[(stamp.Name, halved)] = (stamp, link);
            Put(waiting, stamp, halved, link);
            return !writing;
        }
    }

    /// <summary>Writes what was added since the last write; throws as a file write does, and the links not written are then only this run's.</summary>
    public void Write()
    {
        while (true)
        {
            byte[] bytes;
            bool whole;
            lock (gate)
            {
                if (writing || waiting.Count == 0) return;
                writing = true;
                if (whole = anew)
                {
                    waiting.Clear();
                    foreach (var ((_, halved), (stamp, link)) in links) Put(waiting, stamp, halved, link);
                }
                bytes = waiting.ToArray();
                waiting.Clear();
                anew = false;
            }
            bool done = false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var fs = new FileStream(path, whole ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete, 1);
                if (whole)
                {
                    var head = new byte[Head];
                    BinaryPrimitives.WriteUInt32LittleEndian(head, Magic);
                    BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(4), Version);
                    fs.Write(head);
                }
                fs.Write(bytes);
                done = true;
            }
            finally
            {
                // a write that failed may have left a part of a row, after which no appended row would be read
                lock (gate) { writing = false; anew |= !done; }
            }
        }
    }

    // a row: the name's hash 8, offset 8, encoded, packed and plain size 4 each, dropped bytes 4, the file's length 8 and time 8,
    // the end 16, the key 16 + 4, halved 4, 4 of zeros, the checksum of the 92 bytes before it
    static void Put(List<byte> to, in PackSet.EntryStamp s, bool halved, in Link link)
    {
        int at = to.Count;
        CollectionsMarshal.SetCount(to, at + Row);
        var r = CollectionsMarshal.AsSpan(to).Slice(at, Row);
        r.Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(r, s.Name);
        BinaryPrimitives.WriteInt64LittleEndian(r[8..], s.Offset);
        BinaryPrimitives.WriteUInt32LittleEndian(r[16..], s.Encoded);
        BinaryPrimitives.WriteUInt32LittleEndian(r[20..], s.Packed);
        BinaryPrimitives.WriteUInt32LittleEndian(r[24..], s.Size);
        BinaryPrimitives.WriteInt32LittleEndian(r[28..], link.Dropped);
        BinaryPrimitives.WriteInt64LittleEndian(r[32..], s.FileLength);
        BinaryPrimitives.WriteInt64LittleEndian(r[40..], s.FileTime);
        BinaryPrimitives.WriteUInt128LittleEndian(r[48..], s.End);
        BinaryPrimitives.WriteUInt128LittleEndian(r[64..], link.KeyHigh);
        BinaryPrimitives.WriteUInt32LittleEndian(r[80..], link.KeyLow);
        r[84] = halved ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteUInt32LittleEndian(r[(Row - 4)..], CacheFile.Crc32C(r[..(Row - 4)]));
    }

    void Take(ReadOnlySpan<byte> r)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(r[(Row - 4)..]) != CacheFile.Crc32C(r[..(Row - 4)])) return;
        var stamp = new PackSet.EntryStamp(BinaryPrimitives.ReadUInt64LittleEndian(r), BinaryPrimitives.ReadInt64LittleEndian(r[8..]),
            BinaryPrimitives.ReadUInt32LittleEndian(r[16..]), BinaryPrimitives.ReadUInt32LittleEndian(r[20..]), BinaryPrimitives.ReadUInt32LittleEndian(r[24..]),
            BinaryPrimitives.ReadInt64LittleEndian(r[32..]), BinaryPrimitives.ReadInt64LittleEndian(r[40..]), BinaryPrimitives.ReadUInt128LittleEndian(r[48..]));
        links[(stamp.Name, r[84] != 0)] = (stamp, new Link(BinaryPrimitives.ReadUInt128LittleEndian(r[64..]),
            BinaryPrimitives.ReadUInt32LittleEndian(r[80..]), BinaryPrimitives.ReadInt32LittleEndian(r[28..])));
    }
}
