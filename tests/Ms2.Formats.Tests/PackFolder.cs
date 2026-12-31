using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ms2.Formats.Pack;

namespace Ms2.Formats.Tests;

/// <summary>A server data pack written by the test: a list and its files, as docs/server-data.md has them.</summary>
public sealed class PackFolder : IDisposable
{
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "ms2-server-" + Guid.NewGuid().ToString("N"));
    public readonly List<string> Log = [];
    /// <summary>The list, for a test to change before <see cref="Open"/>.</summary>
    public readonly JsonObject List;
    /// <summary>A last change to the written list, for what the JSON writer refuses to write.</summary>
    public Func<string, string> Edit = text => text;
    /// <summary>The path of nif.xml, for a pack with models.</summary>
    public Func<string> NifXml;
    readonly JsonArray files = [];

    public PackFolder(string region = "KMS")
    {
        Directory.CreateDirectory(Path.Combine(Dir, "files"));
        List = new JsonObject
        {
            ["format"] = 1, ["id"] = "test", ["name"] = "Test", ["revision"] = 1,
            ["base"] = new JsonObject { ["region"] = region, ["version"] = region == "KMS" ? 2525 : 12 },
            ["needed"] = true, ["files"] = files,
        };
    }

    PackFolder Put(byte[] bytes, params (string Key, JsonNode Value)[] place)
    {
        string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        File.WriteAllBytes(FileOf(hash), bytes);
        var f = new JsonObject { ["size"] = bytes.Length, ["sha256"] = hash };
        foreach (var (key, value) in place) f[key] = value;
        files.Add(f);
        return this;
    }

    public string FileOf(string hash) => Path.Combine(Dir, "files", hash);

    public PackFolder Add(string archive, string entry, byte[] bytes) => Put(bytes, ("archive", archive), ("entry", entry));
    public PackFolder Add(string archive, string entry, string text) => Add(archive, entry, Encoding.UTF8.GetBytes(text));
    public PackFolder Loose(string path, byte[] bytes) => Put(bytes, ("path", path));

    /// <summary>A row file of these changes, written with ` for ".</summary>
    public PackFolder Rows(params string[] changes) => Put(Encoding.UTF8.GetBytes("{\"changes\":[" + string.Join(',', changes).Replace('`', '"') + "]}"), ("rows", true));

    public ServerPack Open()
    {
        File.WriteAllText(Path.Combine(Dir, ServerPack.ListName), Edit(List.ToJsonString()));
        return ServerPack.Open(Dir, line => { lock (Log) Log.Add(line); }, NifXml);
    }

    /// <summary>A PNG of one grey pixel per <paramref name="wide"/> and <paramref name="high"/>.</summary>
    public static byte[] Png(int wide = 1, int high = 1, byte grey = 128)
    {
        var o = new MemoryStream();
        o.Write([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
        void Chunk(string type, byte[] data)
        {
            byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
            Span<byte> n = stackalloc byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(n, data.Length);
            o.Write(n);
            o.Write(body);
            uint crc = ~0u;
            foreach (byte b in body) { crc ^= b; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xedb88320 : crc >> 1; }
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(n, ~crc);
            o.Write(n);
        }
        byte[] Be(int v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
        Chunk("IHDR", [.. Be(wide), .. Be(high), 8, 0, 0, 0, 0]);
        var raw = new byte[(wide + 1) * high];
        for (int i = 0; i < raw.Length; i++) raw[i] = i % (wide + 1) == 0 ? (byte)0 : grey;
        var z = new MemoryStream();
        using (var d = new System.IO.Compression.ZLibStream(z, System.IO.Compression.CompressionMode.Compress, true)) d.Write(raw);
        Chunk("IDAT", z.ToArray());
        Chunk("IEND", []);
        return o.ToArray();
    }

    public void Dispose() => Directory.Delete(Dir, true);
}
