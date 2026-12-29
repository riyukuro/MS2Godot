using System.Buffers.Binary;

namespace Ms2.Formats.Pixels;

/// <summary>
/// A block-compressed DDS file without its largest level: the picture at half the width and height, made of the levels the
/// file already holds, so nothing is decoded or scaled. The header moves up in the file's own bytes to stand before the second
/// level, and the size, the level count and the linear size in it are set to match. DXT1, DXT3 and DXT5.
/// </summary>
public static class DdsTopLevel
{
    /// <summary>The smallest shorter side of a picture that is halved: the halved one keeps at least 128 lines.</summary>
    public const int MinSide = 256;

    const int Header = 128;
    const uint Dxt1 = 0x31545844, Dxt3 = 0x33545844, Dxt5 = 0x35545844;
    const uint MipCountFlag = 0x20000, DepthFlag = 0x800000, CubeOrVolumeCaps = 0x200 | 0x200000;

    static uint U32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt32LittleEndian(d[at..]);
    static void Set(Span<byte> d, int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d[at..], v);

    /// <summary>The bytes of the file's largest level, when the file can do without it: a flat picture of at least
    /// <see cref="MinSide"/> on its shorter side, sides that stay whole blocks when halved, and two levels or more left (one
    /// alone would shimmer in the distance). 0 for any other file.</summary>
    public static int TopBytes(ReadOnlySpan<byte> d)
    {
        if (!DdsPixels.IsBlockCompressed(d)) return 0;
        uint fourCC = U32(d, 84), flags = U32(d, 8);
        int block = fourCC == Dxt1 ? 8 : fourCC is Dxt3 or Dxt5 ? 16 : 0;
        if (block == 0 || (flags & MipCountFlag) == 0 || (flags & DepthFlag) != 0 && U32(d, 24) > 1 || (U32(d, 112) & CubeOrVolumeCaps) != 0) return 0;
        uint h = U32(d, 12), w = U32(d, 16);
        if (Math.Min(w, h) < MinSide || Math.Max(w, h) > 16384 || w % 8 != 0 || h % 8 != 0 || U32(d, 28) < 3) return 0;
        long top = (long)(w / 4) * (h / 4) * block, second = top / 4;
        return Header + top + second <= d.Length ? (int)top : 0;
    }

    /// <summary>The file without its largest level, a part of <paramref name="d"/>'s own bytes (which no longer hold the whole
    /// file then); <paramref name="d"/> itself when <see cref="TopBytes"/> is 0.</summary>
    public static Span<byte> Drop(Span<byte> d)
    {
        int top = TopBytes(d);
        if (top == 0) return d;
        d[..Header].CopyTo(d[top..]);   // a level of MinSide or more is longer than the header: the two places do not overlap
        d = d[top..];
        uint h = U32(d, 12), w = U32(d, 16);
        Set(d, 12, h / 2);
        Set(d, 16, w / 2);
        if ((U32(d, 8) & DdsPixels.LinearSizeFlag) != 0) Set(d, 20, (uint)top / 4);
        Set(d, 28, U32(d, 28) - 1);
        return d;
    }
}
