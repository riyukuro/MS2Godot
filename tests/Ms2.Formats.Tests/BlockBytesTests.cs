using System.Text;
using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Bytes in packed blocks (<see cref="BlockBytes"/>): any part reads as it was put in, on any thread, with nothing allocated.</summary>
public class BlockBytesTests
{
    static byte[] Sample(int length)
    {
        var r = new Random(length);
        var b = new byte[length];
        // text of few words, a run of one byte, and noise that does not pack
        for (int i = 0; i < length; i++) b[i] = (i / 5000 % 3) switch { 0 => (byte)"the quick brown fox "[i % 20], 1 => 7, _ => (byte)r.Next(256) };
        return b;
    }

    [Test]
    public void AnyPartReadsAsItWasPutIn([Values(0, 1, 8191, 8192, 8193, 100_000)] int length)
    {
        var bytes = Sample(length);
        var blocks = new BlockBytes(BlockBytes.Of(bytes).Packed);
        Assert.That(blocks.Length, Is.EqualTo(length));
        var all = new byte[length];
        blocks.Read(0, all);
        Assert.That(all, Is.EqualTo(bytes));
        var r = new Random(1);
        for (int i = 0; i < 2000 && length > 0; i++)
        {
            int at = r.Next(length), n = r.Next(Math.Min(length - at, i % 4 == 0 ? 30_000 : 60) + 1);
            blocks.Read(at, all.AsSpan(0, n));
            Assert.That(all.AsSpan(0, n).SequenceEqual(bytes.AsSpan(at, n)), Is.True, $"{n} bytes at {at}");
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => blocks.Read(length, new byte[1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => blocks.Read(-1, new byte[1]));
    }

    /// <summary>Written part by part it is byte for byte what the whole gives, whatever the parts.</summary>
    [Test]
    public void TheWriterGivesTheBlocksOfTheWhole([Values(0, 1, 8191, 8192, 8193, 65_536, 100_000, 700_001)] int length)
    {
        var bytes = Sample(length);
        var want = BlockBytes.Of(bytes, fast: true).Packed;
        var r = new Random(length);
        foreach (int most in new[] { 1 << 20, 20_000, 300 })
        {
            using var w = new BlockBytes.Writer();
            for (int at = 0, n; at < length; at += n) w.Write(bytes.AsSpan(at, n = Math.Min(length - at, r.Next(most + 1))));
            Assert.That(w.Length, Is.EqualTo(length));
            Assert.That(w.ToBlocks().Packed.AsSpan().SequenceEqual(want), Is.True, $"parts of up to {most} bytes");
        }
    }

    [Test]
    public void ReadsOfManyThreadsAndTablesDoNotMix()
    {
        var one = Sample(60_000); var two = Sample(60_001);
        var a = BlockBytes.Of(one); var b = BlockBytes.Of(two);
        int wrong = 0;
        Parallel.For(0, 20_000, i =>
        {
            Span<byte> part = stackalloc byte[40];
            int at = i * 2654435 % 59_000;
            if (at < 0) at += 59_000;
            a.Read(at, part); if (!part.SequenceEqual(one.AsSpan(at, 40))) Interlocked.Increment(ref wrong);
            b.Read(at, part); if (!part.SequenceEqual(two.AsSpan(at, 40))) Interlocked.Increment(ref wrong);
        });
        Assert.That(wrong, Is.Zero);
    }

    [Test]
    public void AReadAllocatesNothing()
    {
        var blocks = BlockBytes.Of(Sample(100_000));
        var part = new byte[20_000];
        void Read() { for (int i = 0; i < 100; i++) { blocks.Read(i * 700, part.AsSpan(0, 50)); blocks.Read(i * 700, part); } }
        Assert.That(Alloc.Least(Read), Is.Zero);
    }

    [Test]
    public void TextTakesAPartOfItsSize()
    {
        var text = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 5000).Select(i => $"<key id=\"{i}\" name=\"item {i * 7}\"/>")));
        Assert.That(BlockBytes.Of(text).Held, Is.LessThan(text.Length / 3));
    }

    [Test]
    public void DamageIsAnInvalidDataException()
    {
        var packed = BlockBytes.Pack(Sample(20_000));
        var to = new byte[20_000];
        int refused = 0;
        for (int at = 0; at < packed.Length; at += at < 40 ? 1 : 37)
            foreach (var flip in new byte[] { 1, 0x80, 0xFF })
            {
                var damaged = (byte[])packed.Clone();
                damaged[at] ^= flip;
                try { var b = new BlockBytes(damaged); b.Read(0, to.AsSpan(0, Math.Min(to.Length, b.Length))); }
                catch (InvalidDataException) { refused++; }
            }
        Assert.That(refused, Is.GreaterThan(20));
        Assert.Throws<InvalidDataException>(() => new BlockBytes(packed[..^1]));
        Assert.Throws<InvalidDataException>(() => new BlockBytes(new byte[3]));
    }
}
