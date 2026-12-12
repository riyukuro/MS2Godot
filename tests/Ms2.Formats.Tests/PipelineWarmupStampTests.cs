using Ms2Godot;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Setup's pipeline warm-up stamp (game/scripts/PipelineWarmupStamp.cs), with made-up keys.</summary>
public class PipelineWarmupStampTests
{
    const string Gpu = "RTX 3060 | NVIDIA | Vulkan 1.4 | 580.1 | e1f2 | shaders 0123456789abcdef";
    static string Key(string machine, int msaa, int pt) => $"{machine} | msaa {msaa} | pt {pt}";

    [Test]
    public void MissingStampIsDue()
    {
        Assert.That(PipelineWarmupStamp.Due(null, Key(Gpu, 0, 0)), Is.True);
        Assert.That(PipelineWarmupStamp.Due("", Key(Gpu, 0, 0)), Is.True);
    }

    [Test]
    public void SameKeyIsNotDue()
    {
        string stamp = PipelineWarmupStamp.Next(null, Key(Gpu, 0, 0));
        Assert.That(PipelineWarmupStamp.Due(stamp, Key(Gpu, 0, 0)), Is.False);
        Assert.That(PipelineWarmupStamp.Due(stamp, Key(Gpu, 2, 0)), Is.True, "another setting");
    }

    [Test]
    public void PtSwitchKeepsBothKeys()
    {
        string stamp = PipelineWarmupStamp.Next(null, Key(Gpu, 0, 0));
        stamp = PipelineWarmupStamp.Next(stamp, Key(Gpu, 0, 1));
        Assert.That(PipelineWarmupStamp.Due(stamp, Key(Gpu, 0, 0)), Is.False, "path tracing off again: no second warm-up");
        Assert.That(PipelineWarmupStamp.Due(stamp, Key(Gpu, 0, 1)), Is.False);
        string again = PipelineWarmupStamp.Next(stamp, Key(Gpu, 0, 0));
        Assert.That(again.Split('\n', System.StringSplitOptions.RemoveEmptyEntries), Has.Length.EqualTo(2), "a key is kept once");
    }

    [Test]
    public void NewDriverDropsOldKeys()
    {
        string stamp = PipelineWarmupStamp.Next(PipelineWarmupStamp.Next(null, Key(Gpu, 0, 0)), Key(Gpu, 0, 1));
        string driver = Gpu.Replace("580.1", "590.2");
        stamp = PipelineWarmupStamp.Next(stamp, Key(driver, 0, 0));
        Assert.That(stamp, Is.EqualTo(Key(driver, 0, 0) + "\n"));
        Assert.That(PipelineWarmupStamp.Due(stamp, Key(Gpu, 0, 1)), Is.True, "back on the old driver: its pipelines may be gone");
        string shaders = Gpu.Replace("0123456789abcdef", "fedcba9876543210");
        Assert.That(PipelineWarmupStamp.Next(stamp, Key(shaders, 0, 0)), Is.EqualTo(Key(shaders, 0, 0) + "\n"), "a shader change too");
    }

    [Test]
    public void TrailingNewlineIgnored()
    {
        string key = Key(Gpu, 4, 0);
        Assert.That(PipelineWarmupStamp.Due(key + "\n", key), Is.False);
        Assert.That(PipelineWarmupStamp.Due(key + "\r\n\n", key), Is.False, "a stamp written on another system");
        Assert.That(PipelineWarmupStamp.Due(key, key + " "), Is.False);
    }

    [Test]
    public void PrefixIsTheMachinePart()
    {
        Assert.That(PipelineWarmupStamp.Prefix(Key(Gpu, 2, 1)), Is.EqualTo(Gpu));
        Assert.That(PipelineWarmupStamp.Prefix("old key without settings"), Is.EqualTo("old key without settings"));
    }
}
