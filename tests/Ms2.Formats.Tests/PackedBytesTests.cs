using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Bytes kept packed (<see cref="PackedBytes"/>) open as they were, and plain ones take little room.</summary>
public class PackedBytesTests
{
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(4)]
    [TestCase(100_000)]
    public void TheyOpenAsTheyWere(int length)
    {
        var noise = new byte[length];
        new Random(7).NextBytes(noise);
        var plain = new byte[length];
        Array.Fill(plain, (byte)255);
        foreach (var bytes in new[] { noise, plain })
        {
            var packed = new PackedBytes(bytes);
            Assert.That(packed.Length, Is.EqualTo(length));
            Assert.That(packed.Held, Is.LessThanOrEqualTo(length));
            var open = packed.Open();
            Assert.That(open, Is.EqualTo(bytes));
            if (length > 0) { open[0] ^= 1; Assert.That(packed.Open(), Is.EqualTo(bytes), "each open gives an array of its own"); }
        }
    }

    [Test]
    public void AWhiteShapeTakesLittle()
    {
        var shape = new byte[512 * 512 * 4];
        for (int i = 0; i < shape.Length; i++) shape[i] = i % 4 < 3 || i / 2048 % 512 < 256 ? (byte)255 : (byte)0;
        Assert.That(new PackedBytes(shape).Held, Is.LessThan(shape.Length / 50));
    }
}
