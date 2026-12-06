using System.Numerics;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The follow camera on Cherry Blossom Hill (2000290: camera distance 1000, hangle 0, vangle 50, no fov) against the client's
/// view matrices captured at the same spot (pc at -1488 -124): at the field distance and at the farthest zoom the eye sits
/// 1000 and 1200 behind the pc, 32.73 degrees above the look point both times (FUN_14183ce10 holds the angle at vangle past
/// the field distance, targetcameramode.cpp:696-705; FUN_14183bfd0 places the eye, :498-531), and the zoom-out raises the eye
/// 116.9. The fov is 40, and 52 with click-to-move on (the mouse mode's fov step defaults to 130, gameoptionstruct.cpp:1125;
/// WorldService::FUN_141bcfc50, worldservice_1.cpp:5815-5827).
/// </summary>
[DataFixture]
public class CherryBlossomHillCameraTests
{
    const float ClientDepression = 32.73f, ClientRise = 116.9f;

    static FieldData Hill()
    {
        var fd = FieldData.FindByXBlock(new PackSet(DataSets.Dir()), "02000290_BF");
        Assert.That(fd, Is.Not.Null);
        return fd;
    }

    static Vector3 Eye(TargetCameraZoom z, float dist, out float depressionDeg)
    {
        float yaw = (z.Setting.HAngleDeg + 180f) * MathF.PI / 180f;   // Field: the eye sits at hangle + 180 about the target
        z.Place(Vector3.Zero, dist, yaw, out var eye, out _, out var offset);
        float ground = MathF.Sqrt(offset.X * offset.X + offset.Z * offset.Z);
        Assert.That(ground, Is.EqualTo(dist).Within(0.01f), "the distance is the eye's ground distance");
        Assert.That(offset.X, Is.EqualTo(0f).Within(0.01f), "hangle 0: straight behind on the map's y");
        Assert.That(offset.Z, Is.EqualTo(dist).Within(0.01f));
        depressionDeg = MathF.Atan2(offset.Y, ground) * 180f / MathF.PI;
        return eye;
    }

    [Test]
    [GameData]
    public void TheFieldDistanceAndTheFarthestZoomMatchTheClientCapture()
    {
        var fd = Hill();
        Assert.That(fd.Camera.Distance, Is.EqualTo(1000f));
        Assert.That(fd.Camera.HAngleDeg, Is.EqualTo(0f));
        Assert.That(fd.Camera.VAngleDeg, Is.EqualTo(50f));
        var z = new TargetCameraZoom { Setting = fd.Camera };
        z.Reset();
        Assert.That(z.Distance, Is.EqualTo(1000f), "the field load puts the zoom at the field distance");
        var near = Eye(z, 1000f, out float depNear);
        var far = Eye(z, 1000f + TargetCameraZoom.DefaultExtraDistance, out float depFar);
        Assert.That(depNear, Is.EqualTo(ClientDepression).Within(0.01f));
        Assert.That(depFar, Is.EqualTo(ClientDepression).Within(0.01f), "the angle stays at vangle past the field distance");
        Assert.That(far.Y - near.Y, Is.EqualTo(ClientRise).Within(0.2f));
    }

    [Test]
    [GameData]
    public void TheFovIs40AndClickToMoveMakesIt52()
    {
        var fd = Hill();
        var c = new GameOption.Camera();
        Assert.That(CameraOptions.FieldFov(fd, c, mouseMode: false), Is.EqualTo(40f).Within(1e-4f));
        Assert.That(CameraOptions.FieldFov(fd, c, mouseMode: true), Is.EqualTo(52f).Within(1e-4f));
    }
}
