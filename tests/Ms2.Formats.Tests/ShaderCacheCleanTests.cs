using System;
using System.IO;
using System.Linq;
using Ms2Godot;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Removing the shader cache of earlier engine builds (game/scripts/ShaderCacheClean.cs), with made-up folders and keys.</summary>
public class ShaderCacheCleanTests
{
    const long Old = 1_700_000_000, Start = 1_800_000_000, Now = Start + 90;
    static readonly long Cutoff = Start - ShaderCacheClean.MarginSeconds;
    string tmp, root;

    [SetUp]
    public void SetUp()
    {
        tmp = Directory.CreateTempSubdirectory("shadercache").FullName;
        root = Path.Combine(tmp, "shader_cache");
        Directory.CreateDirectory(root);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(tmp, true);
    }

    static string Hex(char c, int n) => new(c, n);
    static DateTime At(long unix) => DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime;

    string Group(string cls, char g, long when, params (string name, long time)[] files)
    {
        string dir = Path.Combine(root, cls, Hex(g, 64));
        Directory.CreateDirectory(dir);
        foreach (var (name, time) in files)
        {
            string f = Path.Combine(dir, name);
            File.WriteAllText(f, "cache");
            File.SetLastWriteTimeUtc(f, At(time));
        }
        Directory.SetLastWriteTimeUtc(dir, At(when));
        return dir;
    }

    static string Sha(char c) => Hex(c, 40) + ".vulkan.cache";

    [Test]
    public void RemovesOldBuildsAndKeepsTheRunningOnesForeignFilesAndLinks()
    {
        string oldDir = Group("SceneShaderRD", 'a', Old, (Sha('1'), Old), (Sha('2'), Old));
        string curDir = Group("SceneShaderRD", 'b', Start + 5, (Sha('1'), Start + 5));
        string mixed = Group("SceneShaderRD", 'c', Old, (Sha('1'), Old), ("notes.txt", Old));
        string youngFile = Group("BlitShaderRD", 'd', Old, (Sha('1'), Old), (Sha('2'), Start + 1));
        string emptyOld = Group("BlitShaderRD", 'e', Old);
        string gles = Group("BlitShaderGLES3", 'f', Old, (Hex('3', 40) + ".cache", Old));
        string odd = Path.Combine(root, "SceneShaderRD", "not-a-group");
        Directory.CreateDirectory(odd);
        File.WriteAllText(Path.Combine(odd, Sha('1')), "x");
        File.SetLastWriteTimeUtc(Path.Combine(odd, Sha('1')), At(Old));

        // links: a group folder and a file that point outside; their targets must stay whole
        string outside = Path.Combine(tmp, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, Sha('9')), "outside");
        File.SetLastWriteTimeUtc(Path.Combine(outside, Sha('9')), At(Old));
        Directory.SetLastWriteTimeUtc(outside, At(Old));
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(Path.Combine(root, "SceneShaderRD", Hex('7', 64)), outside);
            File.CreateSymbolicLink(Path.Combine(oldDir, Sha('8')), Path.Combine(outside, Sha('9')));
        }

        var r = ShaderCacheClean.Run(root, Cutoff, Now);

        Assert.That(r.Skipped | r.Deferred, Is.False, r.Why);
        Assert.That(Directory.Exists(curDir) && Directory.GetFiles(curDir).Length == 1, "the running build's folder stays whole");
        Assert.That(File.Exists(Path.Combine(outside, Sha('9'))), "a link is never followed");
        Assert.That(Directory.Exists(mixed) && File.Exists(Path.Combine(mixed, "notes.txt")), "a foreign file keeps its folder");
        Assert.That(File.Exists(Path.Combine(mixed, Sha('1'))), Is.False, "the engine's old file in it goes");
        Assert.That(File.Exists(Path.Combine(youngFile, Sha('2'))), "a file newer than the cutoff stays");
        Assert.That(Directory.Exists(emptyOld), Is.False, "an empty old group folder goes");
        Assert.That(Directory.GetFiles(gles), Has.Length.EqualTo(1), "GLES3 classes are other cache and stay");
        Assert.That(File.Exists(Path.Combine(odd, Sha('1'))), "a folder that is not a group is not touched");
        Assert.That(Directory.Exists(oldDir), Is.EqualTo(!OperatingSystem.IsWindows()), "a folder with a link in it stays (the link is not ours)");
        Assert.That(File.Exists(Path.Combine(oldDir, Sha('1'))), Is.False);
        Assert.That(r.Files, Is.GreaterThanOrEqualTo(4));
        Assert.That(r.Bytes, Is.EqualTo(r.Files * 5L));
    }


    [Test]
    public void AFileThatCannotBeRemovedStaysAndIsCounted()
    {
        string dir = Group("SceneShaderRD", 'a', Old, (Sha('1'), Old));
        string good = Group("SceneShaderRD", 'b', Old, (Sha('1'), Old));
        Group("SceneShaderRD", 'c', Start + 1, (Sha('1'), Start + 1));
        FileStream lockFile = null;
        if (OperatingSystem.IsWindows()) lockFile = new FileStream(Path.Combine(dir, Sha('1')), FileMode.Open, FileAccess.Read, FileShare.None);
        else
        {
            if (Environment.UserName == "root") Assert.Ignore("root removes from read-only folders");
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }
        try
        {
            var r = ShaderCacheClean.Run(root, Cutoff, Now);
            Assert.That(File.Exists(Path.Combine(dir, Sha('1'))), "the locked file stays");
            Assert.That(r.Failed, Is.GreaterThanOrEqualTo(1));
            Assert.That(Directory.Exists(good), Is.False, "the others are cleaned all the same");
        }
        finally
        {
            lockFile?.Dispose();
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(dir, (UnixFileMode)0b111_111_111);
        }
    }

    [Test]
    public void NothingGoesWithoutAFolderOfTheRunningBuild()
    {
        string dir = Group("SceneShaderRD", 'a', Old, (Sha('1'), Old));
        var r = ShaderCacheClean.Run(root, Cutoff, Now);
        Assert.That(r.Skipped, Is.True, "the cutoff may be wrong (a clock that was set): in doubt, no clean");
        Assert.That(File.Exists(Path.Combine(dir, Sha('1'))));
    }

    [Test]
    public void ARunningBuildFolderOlderThanTheCutoffNeverGoesOnAClockStep()
    {
        // the clock went forward after the renderer made its folders: the cutoff is later than the running build's folders
        string running = Group("SceneShaderRD", 'a', Start - 3600, (Sha('1'), Start - 3600));
        Assert.That(ShaderCacheClean.Witness(root, Cutoff, Now), Is.False);
        var d = ShaderCacheClean.Observe("seen aaaa\n", null, "bbbb", Start, Now, c => ShaderCacheClean.Witness(root, c, Now));
        Assert.That(d.CleanBefore, Is.EqualTo(0));
        Assert.That(File.Exists(Path.Combine(running, Sha('1'))));
    }

    [Test]
    public void ACutoffAfterNowOrAnUnreadableClockCleansNothing()
    {
        Group("SceneShaderRD", 'a', Old, (Sha('1'), Old));
        Group("SceneShaderRD", 'b', Start + 5, (Sha('1'), Start + 5));
        Assert.That(ShaderCacheClean.Run(root, Cutoff, Cutoff - 1).Skipped, Is.True, "clock went back past the cutoff");
        Assert.That(ShaderCacheClean.Run(root, 0, Now).Skipped, Is.True);
        var d = ShaderCacheClean.Observe("seen aaaa\n", null, "bbbb", -1, Now, _ => true);
        Assert.That(d.CleanBefore, Is.EqualTo(0));
        d = ShaderCacheClean.Observe("seen aaaa\n", null, "bbbb", Start, Start - 1, _ => true);
        Assert.That(d.CleanBefore, Is.EqualTo(0), "now before the process start");
    }

    [Test]
    public void TheStartIsTheEarlierOfTheProcessAndTheEngine()
    {
        // engine started 100 s ago (tick count in ms), the process start read says 40 s ago: the engine's is earlier
        Assert.That(ShaderCacheClean.Start(Now - 40, Now, 100_000), Is.EqualTo(Now - 100));
        // a process start read earlier than the engine's (a phone's app process forks early): the process start
        Assert.That(ShaderCacheClean.Start(Now - 500, Now, 100_000), Is.EqualTo(Now - 500));
        // the process start cannot be read (or is not positive): the engine's alone
        Assert.That(ShaderCacheClean.Start(-1, Now, 100_000), Is.EqualTo(Now - 100));
        Assert.That(ShaderCacheClean.Start(0, Now, 100_000), Is.EqualTo(Now - 100));
        // the engine's clock is unusable: the process start alone; neither: -1
        Assert.That(ShaderCacheClean.Start(Now - 40, Now, -1), Is.EqualTo(Now - 40));
        Assert.That(ShaderCacheClean.Start(-1, Now, -1), Is.EqualTo(-1));
        Assert.That(ShaderCacheClean.Start(-1, 5, 100_000), Is.EqualTo(-1), "an engine start before the epoch is not a start");
    }

    [Test]
    public void AnUnreadableProcessStartStillCleansFromTheEnginesOwnStart()
    {
        string old = Group("SceneShaderRD", 'a', Old, (Sha('1'), Old));
        string run = Group("SceneShaderRD", 'b', Now - 20, (Sha('1'), Now - 20));
        long start = ShaderCacheClean.Start(-1, Now, 60_000);
        var d = ShaderCacheClean.Observe("seen aaaa\n", null, "bbbb", start, Now, c => ShaderCacheClean.Witness(root, c, Now));
        Assert.That(d.CleanBefore, Is.Not.EqualTo(0), d.Why);
        var r = ShaderCacheClean.Run(root, d.CleanBefore, Now);
        Assert.That(Directory.Exists(old), Is.False);
        Assert.That(File.Exists(Path.Combine(run, Sha('1'))));
    }

    [Test]
    public void TheProcessStartReadNeverThrows()
    {
        Assert.DoesNotThrow(() => ShaderCacheClean.ProcessStart());
    }

    [Test]
    public void AnotherRunningClientDefersTheClean()
    {
        string leases = Path.Combine(tmp, "users");
        string dir = Group("SceneShaderRD", 'a', Old, (Sha('1'), Old));
        Group("SceneShaderRD", 'b', Start + 5, (Sha('1'), Start + 5));
        using var other = ShaderCacheClean.Lease(leases);
        using var own = ShaderCacheClean.Lease(leases);
        Assert.That(other, Is.Not.Null);
        var r = ShaderCacheClean.Run(root, Cutoff, Now, () => ShaderCacheClean.OthersRunning(leases, own));
        Assert.That(r.Deferred, Is.True);
        Assert.That(File.Exists(Path.Combine(dir, Sha('1'))));
        other.Dispose();
        r = ShaderCacheClean.Run(root, Cutoff, Now, () => ShaderCacheClean.OthersRunning(leases, own));
        Assert.That(r.Deferred, Is.False, "the other client ended");
        Assert.That(File.Exists(Path.Combine(dir, Sha('1'))), Is.False);
    }

    [Test]
    public void AStaleLeaseOfACrashedClientIsRemoved()
    {
        string leases = Path.Combine(tmp, "users");
        Directory.CreateDirectory(leases);
        File.WriteAllText(Path.Combine(leases, "1-2.lease"), "");
        Assert.That(ShaderCacheClean.OthersRunning(leases, null), Is.False);
        Assert.That(Directory.GetFiles(leases), Is.Empty);
    }

    // ---- the decision at start -------------------------------------------------------------------------------------------

    static string Key(string engine) => $"RTX 3060 | NVIDIA | Vulkan 1.4 | 580.1 | {engine} | shaders 0123 | msaa 0 | pt 0";
    static ShaderCacheClean.Decision Start_(string state, string stamp, string engine, long now = Now, bool witness = true) =>
        ShaderCacheClean.Observe(state, stamp, engine, Start, now, _ => witness);

    [Test]
    public void EngineIsTheLastFieldOfTheDevicePart() => Assert.That(ShaderCacheClean.Engine(Key("e1f2")), Is.EqualTo("e1f2"));

    [Test]
    public void FirstStartWithoutLedgerOrStampCleansNothingAndSeedsTheLedger()
    {
        var d = Start_(null, null, "aaaa");
        Assert.That(d.CleanBefore, Is.EqualTo(0));
        Assert.That(ShaderCacheClean.State.Parse(d.State).Seen, Is.EqualTo(new[] { "aaaa" }));
        // the same build's stamp names it: it ran before, whatever the ledger says
        d = Start_(null, Key("aaaa") + "\n", "aaaa");
        Assert.That(d.CleanBefore, Is.EqualTo(0));
    }

    [Test]
    public void FirstStartWithoutLedgerCleansWhenTheStampShowsAnEarlierBuild()
    {
        var d = Start_(null, Key("aaaa") + "\n", "bbbb");
        Assert.That(d.CleanBefore, Is.EqualTo(Cutoff));
        var s = ShaderCacheClean.State.Parse(d.State);
        Assert.That(s.Seen, Is.EquivalentTo(new[] { "aaaa", "bbbb" }));
        Assert.That((s.Pending, s.PendingSince), Is.EqualTo(("bbbb", Cutoff)));
    }

    [Test]
    public void GoingBackToAnEarlierBuildNeverCleans()
    {
        // A runs (seeded), B is new (clean pending, then done), A returns: A's own folders are older than this start
        var a = Start_(null, null, "aaaa");
        var b = Start_(a.State, Key("aaaa") + "\n", "bbbb");
        Assert.That(b.CleanBefore, Is.EqualTo(Cutoff));
        var done = ShaderCacheClean.State.Parse(b.State);
        done.Pending = null;
        var back = Start_(done.ToString(), Key("bbbb") + "\n", "aaaa", Now + 1000);
        Assert.That(back.CleanBefore, Is.EqualTo(0));
        Assert.That(ShaderCacheClean.State.Parse(back.State).Pending, Is.Null);
        // and again B, with the clean of B still pending in the file: A must not go on with B's cutoff
        var backWithPending = Start_(b.State, Key("bbbb") + "\n", "aaaa", Now + 1000);
        Assert.That(backWithPending.CleanBefore, Is.EqualTo(0), "a pending clean belongs to its own build");
        Assert.That(ShaderCacheClean.State.Parse(backWithPending.State).Pending, Is.Null);
    }

    [Test]
    public void TwoCopiesSideBySideNeverCleanEachOther()
    {
        string state = Start_(null, null, "aaaa").State;
        state = Start_(state, null, "bbbb").State; // B is new on a ledger: pending
        var s = ShaderCacheClean.State.Parse(state);
        s.Pending = null;
        state = s.ToString();
        for (int i = 0; i < 4; i++)
        {
            Assert.That(Start_(state, null, i % 2 == 0 ? "aaaa" : "bbbb", Now + i).CleanBefore, Is.EqualTo(0));
        }
    }

    [Test]
    public void AnInterruptedCleanResumesWithItsOwnCutoffAtTheNextStart()
    {
        var b = Start_("seen aaaa\n", null, "bbbb");
        // the game ended before the clean was done: the state still has the pending line; the next process starts later
        var again = ShaderCacheClean.Observe(b.State, null, "bbbb", Start + 600, Now + 600, _ => false);
        Assert.That(again.CleanBefore, Is.EqualTo(Cutoff), "the cutoff of the first start, not of this one");
        // the clock went back past that cutoff meanwhile: dropped, not resumed
        var back = ShaderCacheClean.Observe(b.State, null, "bbbb", Cutoff - 5000, Cutoff - 4990, _ => true);
        Assert.That(back.CleanBefore, Is.EqualTo(0));
        Assert.That(ShaderCacheClean.State.Parse(back.State).Pending, Is.Null);
    }

    [Test]
    public void ANewBuildNeedsAFolderOfItsOwnAtTheCutoff()
    {
        Assert.That(Start_("seen aaaa\n", null, "bbbb", witness: false).CleanBefore, Is.EqualTo(0));
    }

    [Test]
    public void AFullLedgerCleansNothing()
    {
        string full = string.Concat(Enumerable.Range(0, ShaderCacheClean.MaxSeen).Select(i => $"seen h{i}\n"));
        var d = Start_(full, null, "new");
        Assert.That(d.CleanBefore, Is.EqualTo(0));
        Assert.That(ShaderCacheClean.State.Parse(d.State).Seen, Has.Count.EqualTo(ShaderCacheClean.MaxSeen), "no build is dropped from the ledger");
    }

    [Test]
    public void ClockThatDidNotKeepPaceWithTheMonotonicOneIsNotSteady()
    {
        Assert.That(ShaderCacheClean.ClockSteady(1000, 5000, 1060, 65_000), Is.True);
        Assert.That(ShaderCacheClean.ClockSteady(1000, 5000, 1060 + 3600, 65_000), Is.False, "set forward");
        Assert.That(ShaderCacheClean.ClockSteady(1000, 5000, 900, 65_000), Is.False, "set back");
    }
}
