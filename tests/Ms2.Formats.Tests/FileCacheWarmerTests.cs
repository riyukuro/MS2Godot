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
        Assert.That(FileCacheWarmer.Read(new[] { gone, a, dir }).Bytes, Is.EqualTo(100));
    }

    [Test]
    public void EveryByteIsReadAndNoBufferIsKeptPerFile()
    {
        var files = new[] { Make("a", (1 << 18) + 7), Make("b", 1), Make("c", 0), Make("d", 3 << 18) };
        FileCacheWarmer.Read(files);
        long read = 0;
        Assert.That(Alloc.Least(() => { read = FileCacheWarmer.Read(files).Bytes; }), Is.LessThan((1 << 18) + 32768));
        Assert.That(read, Is.EqualTo((1 << 18) + 7 + 1 + (3 << 18)));
    }

    // a drive of the test's own: each look at the clock is this many ms after the one before, so a piece of 256 KB takes that long
    sealed class Drive(double pieceMs)
    {
        public double At, Slept;
        public double Longest;      // the first piece's, once
        public FileCacheWarmer.Manners Manners(Func<bool> stop = null, Func<bool> hold = null) => new(stop, hold,
            () => { double t = At; At += pieceMs + Longest; Longest = 0; return t; }, ms => { At += ms; Slept += ms; });
    }

    string[] Large(int megabytes)
    {
        var p = Path.Combine(dir, "large");
        using (var f = File.Create(p)) f.SetLength((long)megabytes << 20);
        return new[] { p };
    }

    [TestCase(0.1)]     // what the system still holds
    [TestCase(0.5)]     // an SSD on the oldest connection
    public void AFastDriveIsReadInOneGo(double pieceMs)
    {
        var d = new Drive(pieceMs) { Longest = 60 };     // it slept before the first read
        Assert.That(FileCacheWarmer.Read(Large(64), d.Manners(hold: () => true)), Is.EqualTo(new FileCacheWarmer.Result(64 << 20, false, false)));
        Assert.That(d.Slept, Is.Zero);
    }

    [TestCase(0.3, false)]      // an SSD: small files take their time to open there too
    [TestCase(8, true)]
    public void ManySmallFilesDoNotMakeAFastDriveSlow(double pieceMs, bool slow)
    {
        var small = Enumerable.Range(0, 300).Select(i => Make("small" + i, 100)).Concat(Large(32));
        Assert.That(FileCacheWarmer.Read(small, new Drive(pieceMs).Manners()).Slow, Is.EqualTo(slow));
    }

    [TestCase(1.1)]     // the outer tracks of a fast hard disk
    [TestCase(2.5)]
    [TestCase(10)]
    public void ASlowDriveIsLeftAloneForThreeQuartersOfTheTime(double pieceMs)
    {
        var d = new Drive(pieceMs);
        Assert.That(FileCacheWarmer.Read(Large(64), d.Manners()), Is.EqualTo(new FileCacheWarmer.Result(64 << 20, true, false)));
        Assert.That(d.Slept, Is.EqualTo(3 * 48 * 4 * pieceMs).Within(3 * pieceMs + 1), "after the first 16 MB");
    }

    [Test]
    public void ASlowDriveIsLeftToAFieldThatLoads()
    {
        var d = new Drive(2);
        int asked = 0;
        var r = FileCacheWarmer.Read(Large(32), d.Manners(hold: () => ++asked <= 50));
        Assert.That(r, Is.EqualTo(new FileCacheWarmer.Result(32 << 20, true, false)));
        Assert.That(d.Slept, Is.EqualTo(5000 + 3 * 16 * 4 * 2).Within(8));
        r = FileCacheWarmer.Read(Large(32), d.Manners(hold: () => true));
        Assert.That(r, Is.EqualTo(new FileCacheWarmer.Result(16 << 20, true, true)), "a load that never ends");
    }

    [Test]
    public void ADriveThatTakesTooLongIsGivenUp()
    {
        var r = FileCacheWarmer.Read(Large(64), new Drive(200).Manners());
        Assert.That(r.GaveUp, Is.True);
        Assert.That(r.Bytes, Is.InRange(18 << 20, 20 << 20), "15 s of reading");
        string a = Make("a", 100);
        var gone = Enumerable.Range(0, 503).Select(i => Path.Combine(dir, "gone" + i)).Append(a);
        Assert.That(FileCacheWarmer.Read(gone, new Drive(200).Manners()), Is.EqualTo(new FileCacheWarmer.Result(0, false, true)), "nor are files waited for that never come");
    }

    [Test]
    public void TheQuitEndsIt()
    {
        int pieces = 0;
        Assert.That(FileCacheWarmer.Read(Large(64), new(Stop: () => pieces++ == 4)).Bytes, Is.EqualTo(1 << 20));
        var d = new Drive(2);
        Assert.That(FileCacheWarmer.Read(Large(64), d.Manners(stop: () => d.Slept >= 1000, hold: () => true)).Bytes, Is.EqualTo(16 << 20), "while it waits for a load");
        Assert.That(d.Slept, Is.EqualTo(1000));
    }

    [Test]
    public void TheLogLineSaysWhatWasDone()
    {
        var files = new IReadOnlyList<string>[] { Large(64) };
        Assert.That(FileCacheWarmer.Run(files, 100 << 20), Does.StartWith("1 files, 64 MB read ahead in ").And.Contains("(room 100 MB)"));
        Assert.That(FileCacheWarmer.Run(files, 100 << 20, new Drive(2).Manners()), Does.EndWith("the drive is slow or busy"));
        Assert.That(FileCacheWarmer.Run(files, 100 << 20, new Drive(200).Manners()), Does.StartWith("1 files, 1").And.EndWith("given up before the end"));
        Assert.That(FileCacheWarmer.Run(files, 0), Is.EqualTo("nothing read ahead, the free memory is not known"));
        Assert.That(FileCacheWarmer.Run(files, 63 << 20), Does.StartWith("nothing read ahead, no file fits"));
    }
}
