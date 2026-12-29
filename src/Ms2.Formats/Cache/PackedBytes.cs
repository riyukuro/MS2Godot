using K4os.Compression.LZ4;

namespace Ms2.Formats.Cache;

/// <summary>Bytes that are kept for long and read seldom, as one LZ4 block in memory (a picture with large plain parts becomes a small
/// part of its size, and opens in well under a millisecond).</summary>
public sealed class PackedBytes
{
    readonly byte[] block;
    /// <summary>How many bytes <see cref="Open"/> gives.</summary>
    public int Length { get; }
    /// <summary>How many bytes are held.</summary>
    public int Held => block.Length;

    public PackedBytes(ReadOnlySpan<byte> bytes)
    {
        Length = bytes.Length;
        if (Length == 0) { block = []; return; }
        var room = BlockBytes.Rooms.Rent(LZ4Codec.MaximumOutputSize(Length));
        int n = LZ4Codec.Encode(bytes, room, LZ4Level.L00_FAST);
        // what does not get smaller stays as it is
        block = n > 0 && n < Length ? room.AsSpan(0, n).ToArray() : bytes.ToArray();
        BlockBytes.Rooms.Return(room);
    }

    /// <summary>The bytes, in an array of the caller's own.</summary>
    public byte[] Open()
    {
        if (block.Length == Length) return block.AsSpan().ToArray();
        var bytes = GC.AllocateUninitializedArray<byte>(Length);
        if (LZ4Codec.Decode(block, bytes) != Length) throw new InvalidDataException("the LZ4 block does not decode to its length");
        return bytes;
    }
}
