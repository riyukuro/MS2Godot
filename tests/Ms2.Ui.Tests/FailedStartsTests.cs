using System;
using System.IO;
using Ms2.Ui;
using Ms2.Ui.DebugInfo;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The starts that died with the compiled libraries in the bug report text (<see cref="FailedStarts"/>).</summary>
public class FailedStartsTests
{
    static readonly DateTime At = new(2026, 12, 30, 14, 5, 7, DateTimeKind.Utc);
    string dir;

    [SetUp] public void Make() => dir = Directory.CreateTempSubdirectory("failed-starts").FullName;
    [TearDown] public void Remove() => Directory.Delete(dir, true);

    [Test]
    public void TheReportNamesCountVersionAndDevice()
    {
        FailedStarts.Keep(dir, FailedStarts.Text(1, "0123abc", "Phone One", "Android 14", At.AddDays(-1)));
        FailedStarts.Keep(dir, FailedStarts.Text(2, "0123abc", "Phone One", "Android 14", At));
        Assert.That(DebugInfoText.BuildSystem(new DebugInfoReport { FailedStarts = FailedStarts.Kept(dir) }), Does.Contain(
            "\nfailed starts: 2 in a row with the compiled libraries, so the start at 2026-12-30 14:05:07 UTC ran without them; app 0123abc, Phone One, Android 14\n"));
    }

    [Test]
    public void WithoutOneTheReportHasNoSuchLine()
    {
        Assert.That(FailedStarts.Kept(dir), Is.Null);
        Assert.That(DebugInfoText.BuildSystem(new DebugInfoReport { FailedStarts = FailedStarts.Kept(dir) }), Does.Not.Contain("failed starts"));
    }

    [Test]
    public void AFolderThatIsNotThereStopsNothing()
    {
        string none = Path.Combine(dir, "none");
        Assert.DoesNotThrow(() => FailedStarts.Keep(none, "x"));
        Assert.That(FailedStarts.Kept(none), Is.Null);
    }
}
