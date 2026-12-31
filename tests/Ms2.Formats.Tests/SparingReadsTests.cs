using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class SparingReadsTests
{
    double at;
    readonly List<int> done = new();

    [SetUp]
    public void Fresh() { at = 0; done.Clear(); }

    // each read takes readMs on the test's clock
    SparingReads Reads(int count, double readMs, FileCacheWarmer.Pace pace, long room = long.MaxValue, long bytes = 40 << 10) =>
        new(count, i => { done.Add(i); at += readMs; return bytes; }, room, pace, () => at);

    [Test]
    public void AFastDriveIsReadInOneStep()
    {
        var r = Reads(500, 0.2, new());
        r.Step(() => false);
        Assert.That(r.Done, Is.True);
        Assert.That(r.Bytes, Is.EqualTo(500L * (40 << 10)));
        Assert.That(done, Is.EqualTo(Enumerable.Range(0, 500)));
    }

    [Test]
    public void ItStopsBetweenTwoReadsAndGoesOnThere()
    {
        var r = Reads(50, 0.2, new());
        r.Step(() => done.Count == 7);
        Assert.That(done, Has.Count.EqualTo(7));
        Assert.That(r.Done, Is.False);
        Assert.That(r.Due, Is.True, "nothing keeps the next step waiting but who asked for the drive");
        r.Step(() => true);
        Assert.That(done, Has.Count.EqualTo(7));
        r.Step(() => false);
        Assert.That(r.Done, Is.True);
        Assert.That(done, Is.EqualTo(Enumerable.Range(0, 50)), "none is left out and none read twice");
    }

    [Test]
    public void ASlowDriveIsLeftAloneForThreeQuartersOfTheTime()
    {
        var r = Reads(100, 12, new(slow: true));
        int steps = 0;
        for (; !r.Done; steps++)
        {
            Assert.That(r.Due, Is.True);
            r.Step(() => false);
            if (r.Done) break;
            Assert.That(r.Due, Is.False, "it pauses");
            at += 72;       // two reads, three times as long
        }
        Assert.That(steps, Is.InRange(49, 50));
        Assert.That(done, Has.Count.EqualTo(100));
    }

    [Test]
    public void TheDriveIsFoundSlowByWhatItTook()
    {
        var pace = new FileCacheWarmer.Pace();
        var fast = Reads(500, 0.2, pace);
        fast.Step(() => false);
        Assert.That(pace.Slow, Is.False);
        var slow = Reads(1000, 12, pace);
        slow.Step(() => false);
        Assert.That(pace.Slow, Is.True);
        Assert.That(slow.Done, Is.False);
    }

    [Test]
    public void ItEndsWithTheRoomOrADriveThatTakesTooLong()
    {
        var r = Reads(50, 0.2, new(), room: 100 << 10);
        r.Step(() => false);
        Assert.That(r.Done, Is.True);
        Assert.That(done, Has.Count.EqualTo(3), "the read that passes the room is the last");
        done.Clear();
        r = Reads(50, 0.2, new(), room: 0);
        r.Step(() => false);
        Assert.That(done, Is.Empty);
        r = Reads(50, 1000, new());
        r.Step(() => false);
        Assert.That(r.Done, Is.True);
        Assert.That(done, Has.Count.EqualTo(16), "15 s of reading");
    }
}
