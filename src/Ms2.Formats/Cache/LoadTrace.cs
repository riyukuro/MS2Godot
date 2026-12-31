using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Ms2.Formats.Cache;

/// <summary>
/// Diagnostic, off unless <see cref="Start"/> was called (MS2_LOADTRACE=&lt;tsv path&gt;): what a load does with the game's files, a row
/// for each step on the thread that does it:
/// <code>start us  wall us  thread CPU us  thread  main 0/1  step  bytes in  bytes out  allocated bytes  name</code>
/// Steps inside others are rows of their own: what a step took alone is its time without the rows inside it on the same thread.
/// A step another thread ended than began it (a table read ahead) has no processor time and no allocated bytes: both are a thread's own counts.
/// Off, a step costs the test of a static field.
/// </summary>
public static class LoadTrace
{
    static List<Row> rows;
    static StreamWriter file;
    static int main;
    static Timer timer;
    static readonly object gate = new(), writing = new();   // the rows; the file, taken before the rows

    struct Row { public long At, Wall, Cpu, In, Out, Alloc; public int Thread; public string Step, Name; }

    public static bool On => rows != null;

    /// <summary>Begins to write into <paramref name="path"/>; the caller's thread counts as the main one.</summary>
    public static void Start(string path)
    {
        file = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 16);
        main = Environment.CurrentManagedThreadId;
        rows = new List<Row>(1 << 16);
        timer = new Timer(static _ => Flush(), null, 1000, 1000);
    }

    /// <summary>No more rows; those since the last write are dropped.</summary>
    internal static void Stop()
    {
        lock (writing)
        {
            timer?.Dispose();
            lock (gate) rows = null;
            try { file?.Dispose(); }
            catch (IOException) { }
            file = null;
        }
    }

    /// <summary>A moment of the load, with no length. Its processor time is what the thread ran so far and its bytes in are the
    /// microseconds the thread stood ready but had no processor so far: between two marks, the time in neither is time the
    /// thread waited for something else.</summary>
    public static void Mark(string name)
    {
        if (rows == null) return;
        Add(new Row { At = Stopwatch.GetTimestamp(), Cpu = ThreadCpu(), In = Queued(), Step = "mark", Name = name, Thread = Environment.CurrentManagedThreadId });
    }

    public static Span In(string step, string name = null, long bytesIn = 0) => rows == null ? default : new Span(step, name, bytesIn);

    public struct Span : IDisposable
    {
        readonly string step, name;
        readonly long at, cpu, alloc, bytesIn;
        readonly int thread;
        /// <summary>The bytes the step gave.</summary>
        public long Out;

        internal Span(string step, string name, long bytesIn)
        {
            (this.step, this.name, this.bytesIn) = (step, name, bytesIn);
            Out = 0;
            thread = Environment.CurrentManagedThreadId;
            alloc = GC.GetAllocatedBytesForCurrentThread();
            cpu = ThreadCpu();
            at = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (step == null) return;
            long end = Stopwatch.GetTimestamp();
            int ender = Environment.CurrentManagedThreadId;
            bool same = ender == thread;
            Add(new Row
            {
                At = at, Wall = end - at, Cpu = same ? ThreadCpu() - cpu : 0, In = bytesIn, Out = Out,
                Alloc = same ? GC.GetAllocatedBytesForCurrentThread() - alloc : 0,
                Thread = ender, Step = step, Name = name,
            });
        }
    }

    static void Add(in Row r) { lock (gate) rows?.Add(r); }

    internal static void Flush()
    {
        lock (writing)
        {
            Row[] take;
            lock (gate)
            {
                if (rows == null) return;
                take = rows.ToArray();
                rows.Clear();
            }
            double us = 1e6 / Stopwatch.Frequency;
            try
            {
                foreach (var r in take)
                    file.Write(string.Create(CultureInfo.InvariantCulture,
                        $"{r.At * us:F0}\t{r.Wall * us:F0}\t{r.Cpu / 1000}\t{r.Thread}\t{(r.Thread == main ? 1 : 0)}\t{r.Step}\t{r.In}\t{r.Out}\t{r.Alloc}\t{r.Name}\n"));
                file.Flush();
            }
            catch (IOException) { Stop(); }   // a full disk: thrown on the timer's thread it would end the game
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TimeSpec { public nint Seconds, Nanoseconds; }

    [DllImport("libc", EntryPoint = "clock_gettime")]
    static extern int ClockGetTime(int clock, out TimeSpec time);

    /// <summary>What this thread ran on a processor so far, in nanoseconds (0 where the system does not say).</summary>
    static long ThreadCpu()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid()) return 0;
        return ClockGetTime(3, out var t) == 0 ? t.Seconds * 1000000000L + t.Nanoseconds : 0;   // CLOCK_THREAD_CPUTIME_ID
    }

    /// <summary>How long this thread stood ready without a processor so far, in microseconds (0 where the system does not say).</summary>
    static long Queued()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid()) return 0;
        try
        {
            var f = File.ReadAllText("/proc/thread-self/schedstat").Split(' ');   // ran ns, stood ready ns, times it ran
            return f.Length > 1 && long.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out long ns) ? ns / 1000 : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }
}
