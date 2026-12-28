using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>HeldThreads: a program started by a thread kept on some processors, and the restarted game, have all of them.</summary>
[NonParallelizable]
public class HeldThreadsTests
{
    [TearDown] public void Back() => HeldThreads.Undo();

    /// <summary>The test on a thread of its own, held to one of two processors by turns.</summary>
    static void OnHeldThread(Action<HeldThreads, int[], int[][]> test)
    {
        if (!OperatingSystem.IsLinux()) Assert.Ignore("Linux threads");
        Exception fault = null;
        var t = new Thread(() =>
        {
            try
            {
                var all = HeldThreads.Of(HeldThreads.Here);
                if (all.Length < 3) Assert.Ignore("fewer than three processors here");
                int[][] groups = [[all[0]], [all[1]]];
                test(new HeldThreads([HeldThreads.Here], all, groups), all, groups);
            }
            catch (Exception e) { fault = e; }
        });
        t.Start();
        t.Join();
        if (fault != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(fault);
    }

    [DllImport("libc")] static extern int sched_setaffinity(int thread, nint size, ulong[] mask);

    /// <summary>What a thread of the engine or the driver has from the start when a held thread started it; the runtime gives its
    /// own threads all processors.</summary>
    static void AsStartedOn(int[] group)
    {
        var mask = new ulong[16];
        foreach (int c in group) mask[c >> 6] |= 1UL << (c & 63);
        Assert.That(sched_setaffinity(0, 128, mask), Is.Zero);
    }

    static int[] Mine => HeldThreads.Of(HeldThreads.Here);

    /// <summary>The processors a program started now has.</summary>
    static int[] Child()
    {
        using var p = Process.Start(new ProcessStartInfo("sed", ["-n", "s/^Cpus_allowed_list:[[:space:]]*//p", "/proc/self/status"]) { RedirectStandardOutput = true });
        string list = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return CacheGroups.Cpus(list);
    }

    [Test]
    public void AProgramStartedMeanwhileHasAllProcessors() => OnHeldThread((held, all, groups) =>
    {
        Assert.That(held.Take(0), Is.True);
        Assert.That(Mine, Is.EqualTo(groups[0]));
        Assert.That(Child(), Is.EqualTo(groups[0]), "what a start past it would get");
        int[] child = null;
        HeldThreads.WhileFree(() =>
        {
            Assert.That(held.Group, Is.EqualTo(-1));
            Assert.That(held.Take(1), Is.True, "a look in the middle of the start");
            child = Child();
        });
        Assert.That(child, Is.EqualTo(all));
        Assert.That((held.Group, Mine.Length), Is.EqualTo((-1, all.Length)), "free until the next look");
        Assert.That(held.Take(0), Is.True);
        Assert.That((held.Group, Mine[0], Mine.Length), Is.EqualTo((0, groups[0][0], 1)));
        Assert.Throws<InvalidOperationException>(() => HeldThreads.WhileFree(() => throw new InvalidOperationException()));
        held.Take(1);
        Assert.That(held.Group, Is.EqualTo(1), "also after a start that failed");
    });

    [Test]
    public void AThreadStartedMeanwhileGoesFree() => OnHeldThread((held, all, groups) =>
    {
        void Other(int[] group, Action<int> then)
        {
            using ManualResetEventSlim up = new(), end = new();
            int id = 0;
            var t = new Thread(() => { AsStartedOn(group); id = HeldThreads.Here; up.Set(); end.Wait(); });
            t.Start();
            up.Wait();
            try { then(id); } finally { end.Set(); t.Join(); }
        }
        held.Take(0);
        Other(groups[0], id =>
        {
            Assert.That(HeldThreads.Of(id), Is.EqualTo(groups[0]));
            held.Take(1);
            held.FreeOthers();
            Assert.That(HeldThreads.Of(id), Is.EqualTo(all), "started on the group before");
            Assert.That(Mine, Is.EqualTo(groups[1]));
        });
        held.Take(0);
        Other(groups[0], id => { held.Take(-1); held.FreeOthers(); Assert.That(HeldThreads.Of(id), Is.EqualTo(all), "and when they are let go"); });
        held.Take(0);
        int[] child = null;
        var worker = new Thread(() => { AsStartedOn(groups[0]); HeldThreads.WhileFree(() => child = Child()); });
        worker.Start();
        worker.Join();
        Assert.That(child, Is.EqualTo(all), "a program started by such a thread");
    });

    [Test]
    public void AfterTheEndTheyStayFree() => OnHeldThread((held, all, groups) =>
    {
        held.Take(0);
        HeldThreads.End();
        Assert.That((held.Group, Mine.Length), Is.EqualTo((-1, all.Length)));
        Assert.That(held.Take(0), Is.True);
        Assert.That((held.Group, Mine.Length), Is.EqualTo((-1, all.Length)), "a look after it");
    });

    [Test]
    public void AGroupTheSystemRefusesLeavesThemFree() => OnHeldThread((_, all, groups) =>
    {
        var held = new HeldThreads([HeldThreads.Here], all, [groups[0], [1023]]);
        held.Take(0);
        Assert.That(held.Take(1), Is.False);
        Assert.That((held.Group, Mine.Length), Is.EqualTo((-1, all.Length)), "free, and it says so");
    });

    /// <summary>Every start of a program in the game and its libraries passes HeldThreads (the test scenes apart).</summary>
    [Test]
    public void EveryProgramIsStartedWhileTheThreadsAreFree()
    {
        string root = TestContext.CurrentContext.TestDirectory;
        while (root != null && !File.Exists(Path.Combine(root, "game", "project.godot"))) root = Path.GetDirectoryName(root);
        Assert.That(root, Is.Not.Null);
        char s = Path.DirectorySeparatorChar;
        string[] apart = [$"{s}.godot{s}", $"{s}bin{s}", $"{s}obj{s}", $"{s}game{s}tests{s}"];
        var bare = new List<string>();
        int starts = 0;
        foreach (var f in new[] { "game", "src" }.SelectMany(d => Directory.EnumerateFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories)))
        {
            if (apart.Any(f.Contains)) continue;
            string before = "";
            foreach (var line in File.ReadLines(f).Select(l => l.Trim()))
            {
                if (line.StartsWith("//", StringComparison.Ordinal)) continue;
                if (Start.IsMatch(line)) { starts++; if (!Passes(line, before)) bare.Add(Path.GetFileName(f) + ": " + line); }
                before = line;
            }
        }
        Assert.That(starts, Is.GreaterThan(8), "the scan finds the known ones");
        Assert.That(bare, Is.Empty, "the new program would keep the processors of a held thread: HeldThreads.WhileFree or RuntimeStderr.ForChild, HeldThreads.End before a restart");
    }

    static readonly Regex Start = new(@"\bProcess\.Start\(|\bnew (System\.Diagnostics\.)?Process\b|\bOS\.(ShellOpen|ShellShowInFileManager|Execute|ExecuteWithPipe|CreateProcess|CreateInstance|Alert|MoveToTrash|SetRestartOnExit)\(");
    static readonly Regex Free = new(@"\b(ForChild|WhileFree)\(\(\) => ");

    static bool Passes(string line, string before) => line.Contains("SetRestartOnExit(")
        ? before.EndsWith("HeldThreads.End();", StringComparison.Ordinal)
        : Start.Matches(line).All(m => Free.Matches(line).Any(g => g.Index < m.Index));

    [Test]
    public void TheScanKnowsABareStart()
    {
        foreach (var bad in new[] { "OS.ShellOpen(url);", "Godot.OS.Execute(\"x\", a);", "using var p = Process.Start(psi);", "var p = new Process { StartInfo = i };", "OS.SetRestartOnExit(true, a);", "OS.ShellOpen(a); ForChild(() => OS.ShellOpen(b));" })
            Assert.That(Start.IsMatch(bad) && !Passes(bad, "x();"), Is.True, bad);
        Assert.That(Passes("RuntimeStderr.ForChild(() => OS.ShellOpen(url));", ""), Is.True);
        Assert.That(Passes("OS.SetRestartOnExit(true, a);", "HeldThreads.End();"), Is.True);
        Assert.That(Start.IsMatch("var psi = new ProcessStartInfo(exe)"), Is.False);
    }
}
