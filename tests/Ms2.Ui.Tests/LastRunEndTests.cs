using System;
using System.IO;
using Ms2.Ui;
using Ms2.Ui.DebugInfo;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The last run's end in the bug report text (<see cref="LastRunEnd"/>).</summary>
public class LastRunEndTests
{
    static readonly DateTime At = new(2026, 12, 29, 14, 5, 7, DateTimeKind.Utc);
    string dir;

    [SetUp] public void Make() => dir = Directory.CreateTempSubdirectory("last-end").FullName;
    [TearDown] public void Remove() => Directory.Delete(dir, true);

    [Test]
    public void TheNewestStepIsReadBack()
    {
        Assert.That(LastRunEnd.ReadStep(dir), Is.Null);
        using (var w = new LastRunEnd.Writer(dir, 4711))
        {
            w.Set("setup: a long step name, 1200 MB free", At);
            w.Set("field: shown", At.AddSeconds(3));
            Assert.That(LastRunEnd.ReadStep(dir), Is.EqualTo(new LastRunEnd.Step(4711, At.AddSeconds(3), "field: shown")), "nothing of the longer line stays, and it is there while the run goes on");
        }
        Assert.That(new FileInfo(Path.Combine(dir, LastRunEnd.StepName)).Length, Is.EqualTo(LastRunEnd.StepBytes));
    }

    [Test]
    public void ARunThatEndsInOrderLeavesNoStep()
    {
        var w = new LastRunEnd.Writer(dir, 4711);
        w.Set("start", At);
        w.Finish();
        Assert.That(LastRunEnd.ReadStep(dir), Is.Null);
    }

    [Test]
    public void ALongStepIsCut()
    {
        using (var w = new LastRunEnd.Writer(dir, 1)) w.Set(new string('é', 400), At);
        Assert.That(LastRunEnd.ReadStep(dir)?.Text, Does.StartWith("éé").And.Not.Contain("\uFFFD"));
    }

    [Test]
    public void ABrokenFileIsNoStep()
    {
        File.WriteAllText(Path.Combine(dir, LastRunEnd.StepName), "x\ty\tz");
        Assert.That(LastRunEnd.ReadStep(dir), Is.Null);
    }

    [Test]
    public void TextNamesReasonMemoryAndStep()
    {
        var step = new LastRunEnd.Step(1, At.AddSeconds(-4), "warm-up field: the map enters the scene, 640 MB free");
        Assert.That(LastRunEnd.Text(new LastRunEnd.Exit(3, 0, 100, 1536 * 1024, 2048 * 1024, At, null, true), step, At), Is.EqualTo(
            "2026-12-29 14:05:07 UTC: low memory (3/0), importance 100, PSS 1536 MB, RSS 2048 MB; in step: warm-up field: the map enters the scene, 640 MB free, for 4 s"));
        Assert.That(LastRunEnd.Text(new LastRunEnd.Exit(5, 11, 100, 0, 0, At, "crash", null), null, At), Is.EqualTo("2026-12-29 14:05:07 UTC: crash in native code (5/11), importance 100, \"crash\""));
        Assert.That(LastRunEnd.Text(null, null, At), Is.EqualTo("found 2026-12-29 14:05:07 UTC: the system tells no reason"));
    }

    [TestCase(null, true)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    public void SignalNineMayBeAMemoryKill(bool? tells, bool maybe) =>
        Assert.That(LastRunEnd.Text(new LastRunEnd.Exit(2, 9, 100, 0, 0, At, null, tells), null, At).Contains("want of memory"), Is.EqualTo(maybe));

    [Test]
    public void TheReportHasTheLineOnlyAfterSuchAnEnd()
    {
        Assert.That(LastRunEnd.Kept(dir), Is.Null);
        Assert.That(DebugInfoText.BuildSystem(new DebugInfoReport()), Does.Not.Contain("last end").And.Not.Contain("warm-up"));
        LastRunEnd.Keep(dir, "low memory /data/user/0/app/files/x");
        string t = DebugInfoText.BuildSystem(new DebugInfoReport { LastEnd = LastRunEnd.Kept(dir), WarmupSkipped = "2026-12-29 14:05 UTC" });
        Assert.That(t, Does.Contain("last end without a quit: low memory <path>/x\n").And.Contain("graphics warm-up: skipped, it ended the game (found 2026-12-29 14:05 UTC)\n"));
    }
}
