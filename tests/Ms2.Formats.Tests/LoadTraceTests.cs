using System;
using System.IO;
using System.Linq;
using System.Threading;
using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The load's diagnostic trace: it costs nothing while it is off, and a file it cannot write ends the trace, not the game.</summary>
[NonParallelizable]   // the trace is one for the process
public class LoadTraceTests
{
    [Test]
    public void OffAStepAllocatesNothing()
    {
        Assert.That(LoadTrace.On, Is.False);
        Steps(10);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Steps(10_000);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }

    static void Steps(int n)
    {
        for (int i = 0; i < n; i++)
        {
            LoadTrace.Mark("mark");
            using var step = LoadTrace.In("step", "name", i) with { Out = i };
        }
    }

    [Test]
    public void ARowForEachStep()
    {
        var path = Path.GetTempFileName();
        try
        {
            LoadTrace.Start(path);
            Steps(3);
            LoadTrace.Flush();
            LoadTrace.Stop();
            Steps(3);
            Assert.That(LoadTrace.On, Is.False);
            var rows = File.ReadAllLines(path).Select(l => l.Split('\t')).ToList();
            Assert.That(rows.Select(r => r[5]), Is.EqualTo(new[] { "mark", "step", "mark", "step", "mark", "step" }));
            Assert.That(rows, Has.All.Length.EqualTo(10));
            Assert.That(rows[5][6..8], Is.EqualTo(new[] { "2", "2" }));
        }
        finally
        {
            LoadTrace.Stop();
            File.Delete(path);
        }
    }

    /// <summary>A table read by a worker and closed by the main thread: the two threads' own counters say nothing about it.</summary>
    [Test]
    public void AStepEndedByAnotherThreadHasNoThreadNumbers()
    {
        var path = Path.GetTempFileName();
        try
        {
            LoadTrace.Start(path);
            LoadTrace.Span step = default;
            var worker = new Thread(() => { GC.KeepAlive(new byte[1 << 20]); step = LoadTrace.In("step", "name", 5); });
            worker.Start();
            worker.Join();
            step.Dispose();
            LoadTrace.Flush();
            var row = File.ReadAllLines(path).Single().Split('\t');
            Assert.That((row[2], row[6], row[8]), Is.EqualTo(("0", "5", "0")));
        }
        finally
        {
            LoadTrace.Stop();
            File.Delete(path);
        }
    }

    /// <summary>The rows are written on a timer: an error left there would end the process.</summary>
    [Test]
    [Platform("Linux")]
    public void AFullDiskEndsTheTrace()
    {
        LoadTrace.Start("/dev/full");
        try
        {
            Steps(3);
            Assert.DoesNotThrow(LoadTrace.Flush);
            Assert.That(LoadTrace.On, Is.False);
            Steps(3);   // steps begun before the end and after it
            Assert.DoesNotThrow(LoadTrace.Flush);
        }
        finally { LoadTrace.Stop(); }
    }
}
