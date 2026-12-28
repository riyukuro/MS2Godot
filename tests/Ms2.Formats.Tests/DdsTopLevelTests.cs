using System.Buffers.Binary;
using NUnit.Framework;
using Ms2.Formats.Pixels;

namespace Ms2.Formats.Tests;

/// <summary>A picture without its largest level: the header matches what is left, and the rest of the bytes are the file's own.</summary>
[TestFixture]
public class DdsTopLevelTests
{
    const uint Dxt1 = 0x31545844, Dxt5 = 0x35545844;

    static uint U32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt32LittleEndian(d[at..]);
    static int Level(int w, int h, int block) => Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * block;

    /// <summary>A DDS file whose every level is filled with its own number.</summary>
    static byte[] Dds(int w, int h, int mips, uint fourCC, bool linear = true)
    {
        int block = fourCC == Dxt1 ? 8 : 16, size = 128;
        for (int i = 0; i < mips; i++) size += Level(Math.Max(1, w >> i), Math.Max(1, h >> i), block);
        var d = new byte[size];
        void Set(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(at), v);
        Set(0, 0x20534444); Set(4, 124);
        Set(8, 0x1007u | 0x20000u | (linear ? 0x80000u : 0));
        Set(12, (uint)h); Set(16, (uint)w); Set(20, linear ? (uint)Level(w, h, block) : 0); Set(28, (uint)mips);
        Set(76, 32); Set(80, 4); Set(84, fourCC); Set(108, 0x401008);
        for (int i = 0, at = 128; i < mips; i++)
        {
            int n = Level(Math.Max(1, w >> i), Math.Max(1, h >> i), block);
            d.AsSpan(at, n).Fill((byte)(i + 1));
            at += n;
        }
        return d;
    }

    [TestCase(512, 512, 10, Dxt1)]
    [TestCase(1024, 256, 11, Dxt5)]
    [TestCase(256, 256, 3, Dxt5)]
    public void DropsTheLargestLevelAndKeepsTheOthers(int w, int h, int mips, uint fourCC)
    {
        var file = Dds(w, h, mips, fourCC);
        var want = Dds(w / 2, h / 2, mips - 1, fourCC);
        for (int i = 128; i < want.Length; i++) want[i]++;   // its first level is the file's second
        Assert.That(DdsTopLevel.Drop(file).ToArray(), Is.EqualTo(want));
    }

    [Test]
    public void AnUnflaggedLinearSizeStaysAsItIs()
    {
        var small = DdsTopLevel.Drop(Dds(512, 512, 10, Dxt1, linear: false));
        Assert.That(U32(small, 20), Is.Zero);
        Assert.That(U32(small, 16), Is.EqualTo(256));
    }

    [TestCase(128, 512, 8, Dxt1, TestName = "a short side under the floor")]
    [TestCase(512, 512, 2, Dxt1, TestName = "one level would be left")]
    [TestCase(260, 512, 5, Dxt5, TestName = "half a block when halved")]
    public void LeavesOtherFilesAlone(int w, int h, int mips, uint fourCC)
    {
        var file = Dds(w, h, mips, fourCC);
        var before = (byte[])file.Clone();
        Assert.That(DdsTopLevel.Drop(file).ToArray(), Is.EqualTo(before));
    }

    [Test]
    public void LeavesCutShortUncompressedAndCubeFilesAlone()
    {
        Assert.That(DdsTopLevel.TopBytes(Dds(512, 512, 10, Dxt1).AsSpan(0, 128 + 131072 + 100)), Is.Zero, "the second level is cut short");
        var rgb = Dds(512, 512, 10, Dxt1);
        rgb.AsSpan(80, 8).Clear();
        rgb[80] = 0x40;
        Assert.That(DdsTopLevel.TopBytes(rgb), Is.Zero, "not block compressed");
        var cube = Dds(512, 512, 10, Dxt1);
        BinaryPrimitives.WriteUInt32LittleEndian(cube.AsSpan(112), 0xFE00);
        Assert.That(DdsTopLevel.TopBytes(cube), Is.Zero, "a cube map");
        Assert.That(DdsTopLevel.TopBytes(ReadOnlySpan<byte>.Empty), Is.Zero);
    }
}
