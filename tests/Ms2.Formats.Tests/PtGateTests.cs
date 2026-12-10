using System;
using Ms2Godot;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The path tracer's gate (game/scripts/PtGate.cs): the engine switch, the device's ray tracing features and the
/// GPU vendor, with the device and vendor injected.</summary>
public class PtGateTests
{
    static Func<string> Vendor(string v) => () => v;

    [Test]
    public void NvidiaWithFeaturesTraces()
    {
        Assert.That(PtGate.Refusal(true, () => true, Vendor("NVIDIA Corporation")), Is.Null);
        Assert.That(PtGate.Refusal(true, () => true, Vendor("nvidia")), Is.Null, "the vendor name's case does not matter");
    }

    [TestCase("AMD")]
    [TestCase("Advanced Micro Devices, Inc.")]
    [TestCase("Intel")]
    [TestCase("")]
    [TestCase(null)]
    public void OtherVendorStaysRasterized(string vendor)
    {
        string why = PtGate.Refusal(true, () => true, Vendor(vendor));
        Assert.That(why, Does.Contain("NVIDIA GPUs only"), "a non-NVIDIA GPU with the features is untested with the fork's tracer");
    }

    [Test]
    public void NoFeaturesStaysRasterized()
    {
        Assert.That(PtGate.Refusal(true, () => false, Vendor("NVIDIA Corporation")), Does.Contain("no ray tracing pipeline"));
    }

    /// <summary>With the engine switch off neither the device nor the vendor is asked; without the features the vendor is not.</summary>
    [Test]
    public void AsksOnlyWhatItNeeds()
    {
        Func<bool> noDevice = () => throw new AssertionException("device asked with the engine switch off");
        Func<string> noVendor = () => throw new AssertionException("vendor asked");
        Assert.That(PtGate.Refusal(false, noDevice, noVendor), Does.Contain("next start"));
        Assert.That(PtGate.Refusal(true, () => false, noVendor), Does.Contain("no ray tracing pipeline"));
    }
}
