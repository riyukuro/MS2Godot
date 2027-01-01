using System.IO.Compression;
using System.Text;
using Maple2.File.IO;
using Maple2.File.IO.Crypto;
using Maple2.File.IO.Crypto.Common;
using Maple2.File.IO.Crypto.Keys;
using Maple2.File.IO.Crypto.Stream;
using Ms2.Formats.Pack;

namespace ServerData;

/// <summary>Writes a copy of an archive (.m2d and its index .m2h) with other and more entries. The old data is copied as it is and the new
/// entries' comes behind it, so what does not change keeps its place and its bytes.</summary>
static class ArchiveCopy
{
    const Encryption Coded = Encryption.Aes | Encryption.Zlib;

    /// <param name="files">The entries to replace or add, by name. Names in the archive are found without regard to case.</param>
    public static void Write(string m2d, string m2h, string toM2d, string toM2h, IReadOnlyDictionary<string, Func<byte[]>> files)
    {
        // the index parts a line by commas
        if (files.Keys.FirstOrDefault(n => n.Contains(',')) is { } odd) throw new ToolException($"{odd}: an archive can not have a name with a comma");
        foreach (var (from, to) in ((string, string)[])[(m2d, toM2d), (m2h, toM2h)])
        {
            File.Copy(from, to);
            File.SetAttributes(to, FileAttributes.Normal);              // the game's own may be read-only, and the library opens no such file
        }
        List<PackFileEntry> entries;
        using (var reader = PackIndex.OpenReader(toM2d, toM2h)) entries = [.. reader.Files.OrderBy(e => e.Index)];
        IPackStream stream;
        using (var head = new BinaryReader(File.OpenRead(toM2h))) stream = IPackStream.CreateStream(head);
        var version = stream.Version;

        var placed = new Dictionary<string, (long Offset, int Length, uint Packed, uint Size)>(StringComparer.OrdinalIgnoreCase);
        using (var data = new FileStream(toM2d, FileMode.Append, FileAccess.Write))
            foreach (var (name, read) in files)
            {
                byte[] plain = read();
                if (plain.Length == 0) throw new ToolException($"{name}: an archive can not have an empty file");
                byte[] coded = Encode(version, plain, out uint packed);
                placed[name] = (data.Position, coded.Length, packed, (uint)plain.Length);
                data.Write(coded);
            }

        var names = new StringBuilder();
        using var table = new MemoryStream();
        using var rows = new BinaryWriter(table);
        int count = 0;
        var added = files.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries)
        {
            added.Remove(e.Name);
            Put(e.Index, e.Hash, e.Name, placed.ContainsKey(e.Name) ? NewHeader(version, e.Index, e.Name) : e.FileHeader);
        }
        int next = entries.Count == 0 ? 1 : entries[^1].Index + 1;      // the readers look a header up by its index: none may be skipped
        foreach (string name in files.Keys.Where(added.Contains)) Put(next, null, name, NewHeader(version, next++, name));
        rows.Flush();

        byte[] plainNames = Encoding.UTF8.GetBytes(names.ToString()), plainTable = table.ToArray();
        byte[] codedNames = Encode(version, plainNames, out uint packedNames), codedTable = Encode(version, plainTable, out uint packedTable);
        using var w = new BinaryWriter(File.Create(toM2h));
        w.Write((uint)version);
        if (version == PackVersion.NS2F)
        {
            // as the library reads it; it would write the count in eight bytes
            w.Write((uint)count);
            foreach (long v in (long[])[packedTable, codedTable.Length, plainNames.Length, packedNames, codedNames.Length, plainTable.Length]) w.Write(v);
        }
        else
        {
            stream.FileListCount = (ulong)count;
            (stream.HeaderSize, stream.CompressedHeaderSize, stream.EncodedHeaderSize) = ((ulong)plainNames.Length, packedNames, (ulong)codedNames.Length);
            (stream.DataSize, stream.CompressedDataSize, stream.EncodedDataSize) = ((ulong)plainTable.Length, packedTable, (ulong)codedTable.Length);
            stream.Encode(w);
        }
        w.Write(codedNames);
        w.Write(codedTable);

        void Put(int index, string hash, string name, IPackFileHeader header)
        {
            header.Encode(rows);
            names.Append(string.IsNullOrEmpty(hash) ? $"{index},{name}\r\n" : $"{index},{hash},{name}\r\n");
            count++;
        }

        IPackFileHeader NewHeader(PackVersion version, int index, string name)
        {
            IPackFileHeader h = version == PackVersion.MS2F ? PackFileHeaderVer1.CreateHeader(index, Coded, 0, []) : PackFileHeaderVer2.CreateHeader(index, Coded, 0, []);
            var at = placed[name];
            (h.FileIndex, h.BufferFlag, h.Offset) = (index, Coded, (ulong)at.Offset);
            (h.EncodedFileSize, h.CompressedFileSize, h.FileSize) = ((uint)at.Length, at.Packed, at.Size);
            return h;
        }
    }

    /// <summary>zlib, the archive's cipher over all of it, base64.</summary>
    static byte[] Encode(PackVersion version, byte[] plain, out uint packed)
    {
        using var z = new MemoryStream();
        using (var d = new ZLibStream(z, CompressionLevel.Optimal, true)) d.Write(plain);
        byte[] b = z.ToArray();
        packed = (uint)b.Length;
        CipherKeys.GetKeyAndIV(version, packed, out byte[] key, out byte[] iv);
        new AESCipher(key, iv).TransformBlock(b, 0, packed, b, 0);
        return Encoding.ASCII.GetBytes(Convert.ToBase64String(b));
    }
}
