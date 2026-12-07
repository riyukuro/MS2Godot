using System.Numerics;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Trigger type 6 look-center camera (<see cref="TriggerObjects.ReadLookCenterCamera"/>, triggerservice.cpp:451-492;
/// <see cref="TargetLookCenterCamera"/>, targetlookcentercameramode.cpp:1-480).
/// </summary>
public class TargetLookCenterCameraTests
{
    [Test]
    public void TriggerType6DecodesAllThreeSubsAndIsNoLongerNotPorted()
    {
        Assert.That(TriggerObjects.NotPorted(TriggerObjects.TargetLookCenterCamera), Is.False);

        // Sub 0: center (1, 2, 3), outer 7, inner 7
        var r0 = new ByteReader(Convert.FromHexString("000000803F00000040000040400700000007000000"));
        var c0 = TriggerObjects.ReadLookCenterCamera(r0);
        Assert.That(c0.Sub, Is.EqualTo(0));
        Assert.That(c0.Center, Is.EqualTo(new Vector3(1f, 2f, 3f)));
        Assert.That(c0.OuterRadius, Is.EqualTo(7f));
        Assert.That(c0.InnerRadius, Is.EqualTo(7f));
        Assert.That(r0.Available, Is.EqualTo(0));

        // Sub 1: inner check bool
        var r1 = new ByteReader(Convert.FromHexString("0101"));
        var c1 = TriggerObjects.ReadLookCenterCamera(r1);
        Assert.That(c1.Sub, Is.EqualTo(1));
        Assert.That(c1.Flag, Is.True);
        Assert.That(r1.Available, Is.EqualTo(0));

        // Sub 2: fixed yaw bool + radian float 1.5
        var r2 = new ByteReader(Convert.FromHexString("02010000C03F"));
        var c2 = TriggerObjects.ReadLookCenterCamera(r2);
        Assert.That(c2.Sub, Is.EqualTo(2));
        Assert.That(c2.Flag, Is.True);
        Assert.That(c2.Radian, Is.EqualTo(1.5f).Within(1e-5f));
        Assert.That(r2.Available, Is.EqualTo(0));
    }

    [Test]
    public void RingCheckFixedYawAndTransitionWindowMatchClient()
    {
        var start = new LocalCameraSetting(34f, 250f, 18000f, new Vector3(0, 0, 800), Vector3.Zero);
        var prev = new LocalCameraPrev { Type = 2, Distance = 800f, Yaw = 0f, Pitch = 0.7853982f, Nearest = 150f, Farthest = 1000f };
        var cam = new TargetLookCenterCamera(start, prev, (2f, 2f, 1f));

        cam.ApplyCommand(new TriggerLookCenterCamera(0, new Vector3(100, 0, 0), OuterRadius: 500f, InnerRadius: 200f), 1000);
        Assert.That(cam.HasCenter, Is.True);
        // InnerCheck is false: inside outer radius is allowed, outside outer radius is not
        Assert.That(cam.IsInsideAllowedRing(new Vector3(400, 0, 0)), Is.True);
        Assert.That(cam.IsInsideAllowedRing(new Vector3(700, 0, 0)), Is.False);

        // InnerCheck true: only inside innerRadius is allowed; ring between inner and outer updates yaw toward center
        cam.ApplyCommand(new TriggerLookCenterCamera(1, Flag: true), 2000);
        Assert.That(cam.IsInsideAllowedRing(new Vector3(250, 0, 0)), Is.True);
        Assert.That(cam.IsInsideAllowedRing(new Vector3(400, 0, 0)), Is.False);
        Assert.That(cam.IsYawTransitionActive(2500), Is.True);
        Assert.That(cam.IsYawTransitionActive(3600), Is.False);

        // Fixed yaw transitions smoothly at 3 rad/s during the 1500 ms window, then snaps after window
        cam.ApplyCommand(new TriggerLookCenterCamera(2, Flag: true, Radian: 1.5f), 4000);
        cam.Frame(0.1f, new Vector3(400, 0, 0), 4100);
        Assert.That(cam.Yaw, Is.EqualTo(0.3f).Within(1e-3f));

        cam.Frame(0.1f, new Vector3(400, 0, 0), 6000);
        Assert.That(cam.Yaw, Is.EqualTo(1.5f).Within(1e-3f));
    }
}
