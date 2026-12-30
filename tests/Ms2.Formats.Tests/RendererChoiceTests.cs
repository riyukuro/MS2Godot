using System;
using System.IO;
using Ms2.Formats.Options;
using Ms2Godot;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Which renderer a phone starts with (<see cref="RendererChoice"/>), and what of the warm-up's keys goes with it.</summary>
public class RendererChoiceTests
{
    const string Faulty = "Qualcomm Technologies Inc. Adreno Vulkan Driver Driver Build: 1, Date: 01/01/21, Compiler Version: EV031.32.02.02, Driver Branch: ";
    const string Later = "Qualcomm Technologies Inc. Adreno Vulkan Driver Driver Build: 1, Date: 01/01/23, Compiler Version: EV031.35.01.12, Driver Branch: ";
    const string Phone = "Adreno (TM) 640 | Qualcomm | 1.1.128 | " + Later + " | e1f2";
    static readonly DateTime Now = new(2026, 12, 30, 6, 5, 0, DateTimeKind.Utc);
    string dir;

    [SetUp] public void Make() => dir = Directory.CreateTempSubdirectory("renderer").FullName;
    [TearDown] public void Remove() => Directory.Delete(dir, true);

    static string Method(int wanted, string driver, string failed = null) => RendererChoice.Decide(wanted, driver, failed).Method;

    [TestCase(Later)]
    [TestCase("Mali-G710 v1.r38p1")]
    [TestCase("")]
    [TestCase(null)]
    public void WorkingPhonesKeepForwardPlus(string driver) => Assert.That(Method(RendererChoice.Auto, driver), Is.EqualTo("forward_plus"));

    [Test]
    public void FaultyCompilerTakesMobile() => Assert.That(Method(RendererChoice.Auto, Faulty), Is.EqualTo("mobile"));

    [Test]
    public void DeathInSetupTakesMobile() => Assert.That(Method(RendererChoice.Auto, Later, "2026-12-30 06:05 UTC"), Is.EqualTo("mobile"));

    [Test]
    public void ThePlayersChoiceWins()
    {
        Assert.That(Method(RendererChoice.ForwardPlus, Faulty, "2026-12-30 06:05 UTC"), Is.EqualTo("forward_plus"));
        Assert.That(Method(RendererChoice.Mobile, Later), Is.EqualTo("mobile"));
    }

    [TestCase("forward_plus", "forward_plus", null, false)]
    [TestCase("mobile", "forward_plus", null, true)]
    [TestCase("mobile", "mobile", "mobile", false)]
    [TestCase("mobile", "forward_plus", "mobile", false)]       // the engine took another: no second try
    [TestCase("forward_plus", "mobile", "mobile", true)]        // the options changed, the system started the game as it was
    public void StartsAgainOnce(string method, string running, string asked, bool again) =>
        Assert.That(RendererChoice.StartsAgain(method, running, asked), Is.EqualTo(again));

    [Test]
    public void FailureCountsForItsDriverAndEngine()
    {
        Assert.That(RendererChoice.FailedSince(dir, Phone), Is.Null);
        Assert.That(RendererChoice.Failed(dir, Phone, Now), Is.True);
        Assert.That(RendererChoice.FailedSince(dir, Phone), Is.EqualTo("2026-12-30 06:05 UTC"));
        Assert.That(RendererChoice.FailedSince(dir, Phone.Replace("EV031.35", "EV031.36")), Is.Null);
        Assert.That(RendererChoice.FailedSince(dir, Phone.Replace("e1f2", "e1f3")), Is.Null);
    }

    [TestCase(null, "Auto")]
    [TestCase(" Forward_Plus ", "Forward+")]
    [TestCase("mobile", "Mobile")]
    public void SettingText(string text, string label)
    {
        int value = RendererChoice.Parse(text, out bool known);
        Assert.That(known, Is.True);
        Assert.That(RendererChoice.Labels[Array.IndexOf(RendererChoice.Values, value)], Is.EqualTo(label));
        Assert.That(RendererChoice.Parse(RendererChoice.ConfigName(value), out _), Is.EqualTo(value));
    }

    [Test]
    public void UnknownTextIsAuto()
    {
        Assert.That(RendererChoice.Parse("vulkan", out bool known), Is.EqualTo(RendererChoice.Auto));
        Assert.That(known, Is.False);
    }

    // ---- the warm-up's keys

    const string Forward = Phone + " | shaders 0123 | msaa 0 | pt 0", Mobile = Phone + " | shaders 0123 | mobile | msaa 0 | pt 0";

    [Test]
    public void DevicePartIsTheSameForBoth()
    {
        Assert.That(PipelineWarmupStamp.Device(Forward), Is.EqualTo(Phone));
        Assert.That(PipelineWarmupStamp.Device(Mobile), Is.EqualTo(Phone));
        Assert.That(PipelineWarmupStamp.IsMobile(Mobile), Is.True);
        Assert.That(PipelineWarmupStamp.IsMobile(Forward), Is.False);
    }

    [Test]
    public void ForwardPlusEndingTheGameLeavesMobilesWarmupOn()
    {
        PipelineWarmupGuard.Begin(dir, 4711, 5000, Forward);
        PipelineWarmupGuard.Settle(dir, (_, _) => true, Now);
        Assert.That(PipelineWarmupStamp.IsMobile(PipelineWarmupGuard.SkippedKey(dir)), Is.False);
        Assert.That(PipelineWarmupStamp.Device(PipelineWarmupGuard.SkippedKey(dir)), Is.EqualTo(Phone));
        Assert.That(PipelineWarmupGuard.Skipped(dir, Forward), Is.Not.Null);
        Assert.That(PipelineWarmupGuard.Skipped(dir, Mobile), Is.Null);
        Assert.That(PipelineWarmupStamp.Due(Forward, Mobile), Is.True);
    }

    [Test]
    public void PhoneThatFinishedOneWithForwardPlusIsKnown()
    {
        Assert.That(PipelineWarmupStamp.ForwardPlusRan(null, Forward), Is.False);
        Assert.That(PipelineWarmupStamp.ForwardPlusRan(Mobile + "\n", Forward), Is.False);
        Assert.That(PipelineWarmupStamp.ForwardPlusRan("Adreno (TM) 640 | Qualcomm | 1.1.128 |  | e1f1 | shaders 9 | msaa 0 | pt 0\n", Forward), Is.True, "an older build's, without a driver");
        Assert.That(PipelineWarmupStamp.ForwardPlusRan(Forward.Replace("640", "730"), Forward), Is.False);
    }

    [Test]
    public void TryingTheOtherRendererKeepsTheFirstOnesStamp()
    {
        string stamp = PipelineWarmupStamp.Next(PipelineWarmupStamp.Next(null, Forward), Mobile);
        Assert.That(PipelineWarmupStamp.Due(stamp, Forward), Is.False, "back on Forward+: no second warm-up");
        Assert.That(PipelineWarmupStamp.ForwardPlusRan(stamp, Forward), Is.True);
        stamp = PipelineWarmupStamp.Next(stamp, Mobile.Replace("0123", "4567"));
        Assert.That(PipelineWarmupStamp.Due(stamp, Mobile), Is.True, "Mobile's own older build goes");
        Assert.That(PipelineWarmupStamp.ForwardPlusRan(stamp, Forward), Is.True, "a phone that has run Forward+ stays known through updates");
        Assert.That(PipelineWarmupStamp.Next(stamp, Mobile.Replace("640", "730")), Does.Not.Contain("640"), "another GPU's lines go");
    }
}
