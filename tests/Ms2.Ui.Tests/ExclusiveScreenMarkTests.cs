using System;
using System.IO;
using System.Linq;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The mark of a change to or from the exclusive full screen (<see cref="ExclusiveScreenMark"/>): it goes when the game has drawn on and at a
/// normal end; one left behind by a run that hung or was ended is told once; another copy of the game that is still at it is not one.
/// </summary>
[NonParallelizable]
public class ExclusiveScreenMarkTests
{
    static readonly DateTime Now = new(2026, 12, 28, 6, 0, 0, DateTimeKind.Utc);
    string dir;

    [SetUp]
    public void Make() => dir = Path.Combine(Path.GetTempPath(), "ms2-exclusive-mark-" + Guid.NewGuid().ToString("N"));

    [TearDown]
    public void Remove() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

    static bool Gone(int pid, long start) => false;
    static bool Lives(int pid, long start) => pid == 100 && start == 5000;
    int Files => Directory.Exists(dir) ? Directory.GetFiles(dir).Length : 0;
    ExclusiveScreenMark Run(int pid = 100, long start = 5000) => new(dir, pid, start);

    static bool Draw(ExclusiveScreenMark m, DateTime from, double seconds, int fps = 60)
    {
        for (int i = 1; i <= seconds * fps; i++) if (m.Drawn(from.AddSeconds(i / (double)fps))) return true;
        return false;
    }

    [Test]
    public void AFirstStartHasNothingBehindIt() => Assert.That(Run().LeftBehind(Now, Gone), Is.False);

    [Test]
    public void ARunThatEndsRightAfterTheChangeIsToldOnce()
    {
        Run().Put(Now, ExclusiveScreenMark.Taken);
        Assert.That(Files, Is.EqualTo(1));
        Assert.That(Run(200, 9000).LeftBehind(Now.AddSeconds(20), Gone), Is.True);
        Assert.That(Files, Is.Zero);
        Assert.That(Run(300, 9900).LeftBehind(Now.AddSeconds(40), Gone), Is.False);
    }

    [Test]
    public void DrawingOnTakesTheMarkAway()
    {
        var m = Run();
        m.Put(Now, ExclusiveScreenMark.Taken);
        Assert.That(Draw(m, Now, 4.9), Is.False, "too early");
        Assert.That(m.Drawn(Now.AddSeconds(5)), Is.True);
        Assert.That((m.Set, Files), Is.EqualTo((false, 0)));
        Assert.That(m.Drawn(Now.AddSeconds(6)), Is.False, "nothing more to do");
    }

    [Test]
    public void OneLongLoadIsNotDrawingOn()
    {
        var m = Run();
        m.Put(Now, ExclusiveScreenMark.Taken);
        Assert.That(m.Drawn(Now.AddSeconds(60)), Is.False);
        Assert.That(Files, Is.EqualTo(1));
        Assert.That(Draw(m, Now.AddSeconds(60), 1), Is.True);
    }

    [Test]
    public void ANormalEndRightAfterTheChangeLeavesNothing()
    {
        var m = Run();
        m.Put(Now, ExclusiveScreenMark.Chosen);
        m.Clear();
        Assert.That(Files, Is.Zero);
        Assert.That(Run(200, 9000).LeftBehind(Now.AddSeconds(5), Gone), Is.False);
    }

    [Test]
    public void AChosenDisplayKeepsItsMarkWhileTheFocusChanges()
    {
        var m = Run();
        m.Put(Now, ExclusiveScreenMark.Chosen);
        m.Put(Now.AddSeconds(2), ExclusiveScreenMark.GivenBack);
        m.Put(Now.AddSeconds(3), ExclusiveScreenMark.Taken);
        Assert.That(Draw(m, Now.AddSeconds(3), 16.9), Is.False, "the question is still open");
        Assert.That(Draw(m, Now.AddSeconds(19.9), 1), Is.True);
        Assert.That(ExclusiveScreenMark.Chosen.TotalSeconds, Is.GreaterThan(Ms2.Formats.Options.GraphicOptionPage.KeepDisplaySeconds));
    }

    [Test]
    public void AnotherCopyOfTheGameIsLeftAloneUntilItHangs()
    {
        var first = Run();
        first.Put(Now, ExclusiveScreenMark.Taken);
        var second = Run(200, 9000);
        Assert.That(second.LeftBehind(Now.AddSeconds(3), Lives), Is.False);
        Assert.That(Files, Is.EqualTo(1));
        Assert.That(second.LeftBehind(Now.AddSeconds(31), Lives), Is.True, "it hangs, and the player started the game again beside it");
        first.Clear();     // it comes back after all
        Assert.That(Files, Is.Zero);
    }

    [Test]
    public void TheOwnMarkIsNotAnEarlierRunsUnlessTheIdIsUsedAgain()
    {
        var m = Run();
        m.Put(Now, ExclusiveScreenMark.Taken);
        Assert.That(m.LeftBehind(Now, Gone), Is.False);
        Assert.That(Run(100, 7777).LeftBehind(Now.AddMinutes(1), (_, start) => start == 7777), Is.True, "the same process id, another run");
    }

    [TestCase(""), TestCase("5000"), TestCase("5000 99999999999999999999"), TestCase("5000 9223372036854775807"), TestCase("a b")]
    public void AHalfWrittenMarkCounts(string text)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, ExclusiveScreenMark.Prefix + "100" + ExclusiveScreenMark.Extension), text);
        File.WriteAllText(Path.Combine(dir, "running-100.marker"), "5000");
        Assert.That(Run(200, 9000).LeftBehind(Now, Lives), Is.True);
        Assert.That(Directory.GetFiles(dir).Select(Path.GetFileName), Is.EqualTo(new[] { "running-100.marker" }), "only our own marks are touched");
    }
}
