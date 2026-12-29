using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class FileCacheWarmerTests
{
    string dir;
    [SetUp] public void Up() => dir = Directory.CreateTempSubdirectory("warmer").FullName;
    [TearDown] public void Down() => Directory.Delete(dir, true);

    string Make(string name, int size)
    {
        var p = Path.Combine(dir, name);
        File.WriteAllBytes(p, new byte[size]);
        return p;
    }

    [TestCase(0L, 0L)]
    [TestCase(-1L, 0L)]
    [TestCase(1200L << 20, 75L << 20)]      // a phone with little left: the tables of the KMS client (70 MB) and no more
    [TestCase(4096L << 20, 256L << 20)]
    [TestCase(64L << 30, 512L << 20)]
    public void RoomIsASixteenthOfWhatIsFree(long available, long room) => Assert.That(FileCacheWarmer.Room(available), Is.EqualTo(room));

    [Test]
    public void AGroupIsReadWholeOrNotAtAll()
    {
        string a = Make("a", 100), b1 = Make("b1", 300), b2 = Make("b2", 300), c = Make("c", 200);
        var groups = new IReadOnlyList<string>[] { new[] { a }, new[] { b1, b2 }, new[] { c } };
        Assert.That(FileCacheWarmer.Choose(groups, 900), Is.EqualTo(new[] { a, b1, b2, c }));
        Assert.That(FileCacheWarmer.Choose(groups, 899), Is.EqualTo(new[] { a, b1, b2 }));
        Assert.That(FileCacheWarmer.Choose(groups, 699), Is.EqualTo(new[] { a, c }), "too large a group keeps out none after it");
        Assert.That(FileCacheWarmer.Choose(groups, 0), Is.Empty);
    }

    [Test]
    public void AMissingFileIsPassedOver()
    {
        string a = Make("a", 100), gone = Path.Combine(dir, "gone");
        Assert.That(FileCacheWarmer.Choose(new IReadOnlyList<string>[] { new[] { gone, null, a } }, 100), Is.EqualTo(new[] { a }));
        Assert.That(FileCacheWarmer.Read(new[] { gone, a, dir }), Is.EqualTo(100));
    }

    [Test]
    public void EveryByteIsReadAndNoBufferIsKeptPerFile()
    {
        var files = new[] { Make("a", (1 << 18) + 7), Make("b", 1), Make("c", 0), Make("d", 3 << 18) };
        FileCacheWarmer.Read(files);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.That(FileCacheWarmer.Read(files), Is.EqualTo((1 << 18) + 7 + 1 + (3 << 18)));
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan((1 << 18) + 32768));
    }
}
