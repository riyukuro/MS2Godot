using System;
using System.IO;
using Ms2Godot;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The skip of a warm-up that ends the game (game/scripts/PipelineWarmupGuard.cs), in a folder of its own.</summary>
public class PipelineWarmupGuardTests
{
    const string Phone = "Adreno (TM) 640 | Qualcomm | 1.1.128 | 512.502 | e1f2 | shaders 0123";
    static readonly DateTime Now = new(2026, 12, 29, 14, 5, 0, DateTimeKind.Utc);
    static string Key(string machine, int msaa = 0) => $"{machine} | msaa {msaa} | pt 0";
    string dir;

    [SetUp] public void Make() => dir = Directory.CreateTempSubdirectory("warmup-guard").FullName;
    [TearDown] public void Remove() => Directory.Delete(dir, true);

    [Test]
    public void FirstStartRunsIt()
    {
        Assert.That(PipelineWarmupGuard.Settle(dir, (_, _) => throw new InvalidOperationException("no mark, no question"), Now), Is.False);
        Assert.That(PipelineWarmupGuard.Skipped(dir, Key(Phone)), Is.Null);
    }

    [Test]
    public void DiedInItIsSkippedFromTheNextStartOn()
    {
        PipelineWarmupGuard.Begin(dir, 4711, 5000, Key(Phone));
        Assert.That(PipelineWarmupGuard.Settle(dir, (pid, start) => pid == 4711 && start == 5000, Now), Is.True);
        Assert.That(PipelineWarmupGuard.Skipped(dir, Key(Phone)), Is.EqualTo("2026-12-29 14:05 UTC"));
        Assert.That(PipelineWarmupGuard.Settle(dir, (_, _) => false, Now), Is.False, "said once");
        Assert.That(PipelineWarmupGuard.Skipped(dir, Key(Phone)), Is.Not.Null, "and still skipped at the start after");
        Assert.That(PipelineWarmupGuard.Skipped(dir, Key(Phone, 2)), Is.Not.Null, "whatever the settings");
        Assert.That(Directory.GetFiles(dir), Has.Length.EqualTo(1), "the mark is gone");
    }

    [Test]
    public void NewBuildOrDriverTriesAgain()
    {
        PipelineWarmupGuard.Begin(dir, 4711, 5000, Key(Phone));
        PipelineWarmupGuard.Settle(dir, (_, _) => true, Now);
        Assert.That(PipelineWarmupGuard.Skipped(dir, Key(Phone.Replace("512.502", "530.1"))), Is.Null);
        Assert.That(PipelineWarmupGuard.Skipped(dir, Key(Phone.Replace("shaders 0123", "shaders 4567"))), Is.Null);
    }

    [Test]
    public void NormalEndLeavesNothing()
    {
        PipelineWarmupGuard.Begin(dir, 4711, 5000, Key(Phone));
        PipelineWarmupGuard.End(dir);
        Assert.That(Directory.GetFiles(dir), Is.Empty);
        Assert.That(PipelineWarmupGuard.Settle(dir, (_, _) => true, Now), Is.False);
    }

    [Test]
    public void ClosedByThePlayerRunsAgain()
    {
        PipelineWarmupGuard.Begin(dir, 4711, 5000, Key(Phone));
        Assert.That(PipelineWarmupGuard.Settle(dir, (_, _) => false, Now), Is.False);
        Assert.That(Directory.GetFiles(dir), Is.Empty);
    }

    [Test]
    public void SecondCopyLeavesTheMark()
    {
        PipelineWarmupGuard.Begin(dir, 4711, 5000, Key(Phone));
        Assert.That(PipelineWarmupGuard.Settle(dir, (_, _) => null, Now), Is.False);
        Assert.That(PipelineWarmupGuard.Settle(dir, (_, _) => true, Now), Is.True, "the run beside it died later");
    }

    [Test]
    public void BrokenMarkSkipsNothing()
    {
        File.WriteAllText(Path.Combine(dir, PipelineWarmupGuard.RunningName), "47 1");
        Assert.That(PipelineWarmupGuard.Settle(dir, (_, _) => true, Now), Is.False);
        Assert.That(Directory.GetFiles(dir), Is.Empty);
    }

    [Test]
    public void DesktopSkipsItAfterTheSecondDeathInARow()
    {
        bool Dies(string key)
        {
            PipelineWarmupGuard.Begin(dir, 4711, 5000, key);
            return PipelineWarmupGuard.Settle(dir, (_, _) => true, Now, PipelineWarmupGuard.DesktopDeaths);
        }
        Assert.That(Dies(Key(Phone)), Is.False, "a power cut, or the game ended from outside");
        Assert.That(PipelineWarmupGuard.Skipped(dir, Key(Phone)), Is.Null);
        Assert.That(PipelineWarmupGuard.SkippedKey(dir), Is.Null);
        PipelineWarmupGuard.Done(dir);
        Assert.That(Directory.GetFiles(dir), Is.Empty, "one that came to its end takes the death before it away");
        Assert.That(Dies(Key(Phone)), Is.False);
        Assert.That(Dies(Key(Phone.Replace("0123", "4567"))), Is.False, "another build starts from none");
        Assert.That(Dies(Key(Phone.Replace("0123", "4567"))), Is.True);
        Assert.That(PipelineWarmupGuard.Skipped(dir, Key(Phone.Replace("0123", "4567"))), Is.EqualTo("2026-12-29 14:05 UTC"));
        PipelineWarmupGuard.Done(dir);
        Assert.That(PipelineWarmupGuard.Skipped(dir, Key(Phone.Replace("0123", "4567"))), Is.Not.Null, "another setting's end leaves the skip");
    }

    [Test]
    public void TheRunIsNamedByItsMark()
    {
        Assert.That(PipelineWarmupGuard.RunningIn(dir), Is.Null);
        PipelineWarmupGuard.Begin(dir, 4711, 5000, Key(Phone));
        Assert.That(PipelineWarmupGuard.RunningIn(dir), Is.EqualTo((4711, 5000L)));
    }
}
