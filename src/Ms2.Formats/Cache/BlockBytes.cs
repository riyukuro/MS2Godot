using System.Buffers.Binary;
using K4os.Compression.LZ4;

namespace Ms2.Formats.Cache;

/// <summary>
/// Bytes that are kept for long and read in small parts, as LZ4 blocks of 8 KB in one array: <see cref="Read"/> decodes the
/// blocks a part lies in and no others (about a microsecond each). The packed form is an array that can be a cache file's body as it is, so a
/// table read from its file keeps the file's bytes and nothing else. Any thread may read.
/// </summary>
public sealed class BlockBytes
{
    // packed: int length; int blockLength; int ends[blocks], each block's end in the data part; the data part. A block whose
    // stored length is its own length is stored as it is. Little endian.
    const int BlockLength = 8192, HeadLength = 8;

    readonly byte[] packed;
    readonly int blockLength, blocks, dataStart;
    readonly long id = Interlocked.Increment(ref ids);
    static long ids;

    // the last block a thread decoded: parts read one after the other mostly lie in one block. By number, so it keeps no table alive
    [ThreadStatic] static byte[] last;
    [ThreadStatic] static long lastOf;
    [ThreadStatic] static int lastBlock;

    /// <summary>How many bytes there are to read.</summary>
    public int Length { get; }
    /// <summary>How many bytes are held for them.</summary>
    public int Held => packed.Length;
    /// <summary>The packed form (see <see cref="Pack"/>), not to be changed.</summary>
    public byte[] Packed => packed;

    /// <param name="packed">What <see cref="Pack"/> gave; the array is kept.</param>
    public BlockBytes(byte[] packed)
    {
        this.packed = packed;
        if (packed.Length < HeadLength) throw new InvalidDataException("packed blocks: no head");
        Length = BinaryPrimitives.ReadInt32LittleEndian(packed);
        blockLength = BinaryPrimitives.ReadInt32LittleEndian(packed.AsSpan(4));
        if (Length < 0 || blockLength != BlockLength) throw new InvalidDataException("packed blocks: bad head");
        blocks = (int)(((long)Length + blockLength - 1) / blockLength);
        if (HeadLength + blocks * 4L > packed.Length) throw new InvalidDataException("packed blocks: short head");
        dataStart = HeadLength + blocks * 4;
        int at = 0;
        for (int i = 0; i < blocks; i++)
        {
            int end = End(i);
            if (end <= at || end - at > LengthOf(i)) throw new InvalidDataException("packed blocks: bad block end");
            at = end;
        }
        if (at != packed.Length - dataStart) throw new InvalidDataException("packed blocks: bad length");
    }

    /// <inheritdoc cref="Pack"/>
    public static BlockBytes Of(ReadOnlySpan<byte> bytes, bool fast = false) => new(Pack(bytes, fast));

    // where a packed form grows; the arrays go with a full collection
    internal static readonly SparePool<byte> Rooms = new(1 << 24, 2);

    /// <summary>The packed form of <paramref name="bytes"/>. <paramref name="fast"/>: about four times as fast to make and a quarter larger.</summary>
    public static byte[] Pack(ReadOnlySpan<byte> bytes, bool fast = false)
    {
        int blocks = (int)(((long)bytes.Length + BlockLength - 1) / BlockLength), start = HeadLength + blocks * 4;
        var room = Rooms.Rent(start + bytes.Length);
        Span<byte> one = new byte[LZ4Codec.MaximumOutputSize(BlockLength)];
        BinaryPrimitives.WriteInt32LittleEndian(room, bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(room.AsSpan(4), BlockLength);
        int at = 0;
        for (int i = 0; i < blocks; i++)
        {
            var raw = bytes.Slice(i * BlockLength, Math.Min(BlockLength, bytes.Length - i * BlockLength));
            int n = LZ4Codec.Encode(raw, one, fast ? LZ4Level.L00_FAST : LZ4Level.L03_HC);
            if (n > 0 && n < raw.Length) one[..n].CopyTo(room.AsSpan(start + at));
            else { raw.CopyTo(room.AsSpan(start + at)); n = raw.Length; }
            at += n;
            BinaryPrimitives.WriteInt32LittleEndian(room.AsSpan(HeadLength + i * 4), at);
        }
        var packed = room.AsSpan(0, start + at).ToArray();
        Rooms.Return(room);
        return packed;
    }

    int End(int i) => i < 0 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(packed.AsSpan(HeadLength + i * 4));
    int LengthOf(int i) => Math.Min(blockLength, Length - i * blockLength);

    /// <summary>Puts the bytes from <paramref name="at"/> on into <paramref name="to"/>, as many as it holds.</summary>
    public void Read(int at, Span<byte> to)
    {
        if (at < 0 || (long)at + to.Length > Length) throw new ArgumentOutOfRangeException(nameof(at));
        while (to.Length > 0)
        {
            int i = at / blockLength, from = at - i * blockLength, whole = LengthOf(i), n = Math.Min(whole - from, to.Length);
            int start = End(i - 1), stored = End(i) - start;
            var data = packed.AsSpan(dataStart + start, stored);
            if (stored == whole) data.Slice(from, n).CopyTo(to);
            else if (n == whole) Decode(data, to[..n]);
            else
            {
                if (lastOf != id || lastBlock != i)
                {
                    last ??= new byte[BlockLength];
                    lastOf = 0;   // a block that does not decode leaves nothing to be found
                    Decode(data, last.AsSpan(0, whole));
                    lastOf = id; lastBlock = i;
                }
                last.AsSpan(from, n).CopyTo(to);
            }
            at += n;
            to = to[n..];
        }
    }

    static void Decode(ReadOnlySpan<byte> data, Span<byte> to)
    {
        if (LZ4Codec.Decode(data, to) != to.Length) throw new InvalidDataException("packed blocks: a block does not decode to its length");
    }
}
