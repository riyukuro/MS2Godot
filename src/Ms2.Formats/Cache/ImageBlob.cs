using System.Buffers.Binary;
using K4os.Compression.LZ4;

namespace Ms2.Formats.Cache;

/// <summary>
/// The body of an image's cache file: what it holds (<see cref="Kind"/>), its size and its bytes as one LZ4 block (HC level
/// 6: on the game's 863 UI atlases, 2235 MB of pixels, 571 MB on disk against the archive's 482 MB, decoded in 674 ms
/// against 3175 ms for the archive read and the pixel conversion; the setup step encodes them). Layout: kind (1 byte),
/// width, height, the decoded length (32-bit each), then the block.
/// </summary>
public static class ImageBlob
{
    public enum Kind : byte
    {
        /// <summary>R, G, B, A bytes, width by height.</summary>
        Rgba = 0,
        /// <summary>The file as it is in the archive (a block-compressed DDS file, or one the pixel conversion does not take).</summary>
        File = 1,
    }

    const int Head = 1 + 4 + 4 + 4;

    /// <summary>The largest width or height read (the client's largest UI atlas is 4096).</summary>
    public const int MaxSide = 16384;

    /// <summary>The most an LZ4 block decodes to per byte of it.</summary>
    const int MaxRatio = 255;

    /// <summary>
    /// The body of an image. The encoder's worst-case buffer comes from <paramref name="pool"/> when given (a build's own
    /// pool: a worker reuses one buffer atlas after atlas, and the pool goes with the build), else it is a new array; the
    /// shared pool is not used, as its buffers would stay per thread in the process the player goes on to play in.
    /// </summary>
    public static byte[] Write(Kind kind, int w, int h, ReadOnlySpan<byte> bytes, System.Buffers.ArrayPool<byte> pool = null)
    {
        int max = LZ4Codec.MaximumOutputSize(bytes.Length);
        var buf = pool != null ? pool.Rent(max) : new byte[max];
        try
        {
            int n = bytes.Length == 0 ? 0 : LZ4Codec.Encode(bytes, buf, LZ4Level.L06_HC);
            if (n < 0) throw new InvalidOperationException("LZ4 encode failed");
            var body = new byte[Head + n];
            body[0] = (byte)kind;
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(1), w);
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(5), h);
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(9), bytes.Length);
            buf.AsSpan(0, n).CopyTo(body.AsSpan(Head));
            return body;
        }
        finally { pool?.Return(buf); }
    }

    /// <summary>The image of a body; throws InvalidDataException on a body that does not decode to its stated length.</summary>
    public static (Kind kind, int w, int h, byte[] bytes) Read(ReadOnlySpan<byte> body)
    {
        var (kind, w, h, len) = Header(body);
        var bytes = new byte[len];
        Decode(body, bytes);
        return (kind, w, h, bytes);
    }

    /// <summary>
    /// <see cref="Read(ReadOnlySpan{byte})"/> into <paramref name="bytes"/>, whose first <c>len</c> bytes are then the image's;
    /// a buffer too small is replaced by one of <see cref="CacheFile.BufferLength"/> (a kept buffer decodes image after image
    /// with no new array).
    /// </summary>
    public static (Kind kind, int w, int h, int len) Read(ReadOnlySpan<byte> body, ref byte[] bytes)
    {
        var head = Header(body);
        if (bytes == null || bytes.Length < head.len) bytes = new byte[CacheFile.BufferLength(head.len)];
        Decode(body, bytes.AsSpan(0, head.len));
        return head;
    }

    static void Decode(ReadOnlySpan<byte> body, Span<byte> bytes)
    {
        if (bytes.Length > 0 && LZ4Codec.Decode(body.Slice(Head), bytes) != bytes.Length) throw new InvalidDataException("the LZ4 block does not decode to its length");
    }

    /// <summary>The header of a body (what it holds, its size and decoded length); throws InvalidDataException on one no image has.</summary>
    static (Kind kind, int w, int h, int len) Header(ReadOnlySpan<byte> body)
    {
        if (body.Length < Head) throw new InvalidDataException("short image body");
        var kind = (Kind)body[0];
        if (kind != Kind.Rgba && kind != Kind.File) throw new InvalidDataException($"image kind {body[0]}");
        int w = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(1)), h = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(5));
        int len = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(9));
        // a damaged header can't ask for more than the block can hold, or a side no image has
        if (len < 0 || w < 0 || h < 0 || w > MaxSide || h > MaxSide || (long)len > (long)(body.Length - Head) * MaxRatio
            || kind == Kind.Rgba && (long)w * h * 4 != len) throw new InvalidDataException($"image {w}x{h} of {len} bytes");
        return (kind, w, h, len);
    }
}
