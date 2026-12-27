using System;
using System.Numerics;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public sealed class SunShadowBoxTests
{
    [TestCase(2, true)]      // follow
    [TestCase(3, false)]     // fly-by
    [TestCase(4, false)]     // lock
    [TestCase(5, false)]     // action
    [TestCase(6, false)]     // tool
    [TestCase(0x10, true)]   // local
    [TestCase(HomeCameraMode.ModeId, true)]
    [TestCase(0x12, true)]   // boss
    [TestCase(0x13, true)]   // look-center
    public void The_cameras_with_a_target_take_the_square(int mode, bool square) => Assert.That(SunShadowBox.FollowsTarget(mode), Is.EqualTo(square));

    [Test]
    public void The_push_ahead_is_not_made_longer_again()
    {
        var view = Vector3.Normalize(new Vector3(0, -3, -4));   // 0.8 of it lies on the ground
        var c = SunShadowBox.Center(new Vector3(10, 20, 30), view);
        Assert.That(Vector3.Distance(c, new Vector3(10, 20, 30 - 1200)), Is.LessThan(0.01f));
        Assert.That(SunShadowBox.Center(new Vector3(10, 20, 30), -Vector3.UnitY), Is.EqualTo(new Vector3(10, 20, 30)));
    }

    [Test]
    public void The_filter_is_three_of_the_clients_texels_wide()
    {
        Assert.That(2 * SunShadowBox.FilterHalf, Is.EqualTo(5.859f).Within(0.001f));
    }

    [TestCase(1100, 30)]
    [TestCase(1500, 45)]
    [TestCase(700, 60)]
    public void Every_zoom_of_the_follow_camera_keeps_the_square_and_a_wider_range_leaves_it(float distance, float vangle)
    {
        var cam = new FieldCamera { Distance = distance, VAngleDeg = vangle };
        float far = SunShadowBox.FarthestEye(cam, TargetCameraZoom.DefaultExtraDistance);
        var zoom = new TargetCameraZoom { Setting = cam };
        zoom.Reset();
        float Eye(float d)
        {
            zoom.Place(Vector3.Zero, d, 0.7f, out var eye, out _, out _);
            return eye.Length();
        }
        for (float d = TargetCameraZoom.Nearest; d <= distance + TargetCameraZoom.DefaultExtraDistance; d += 10)
            Assert.That(SunShadowBox.Reaches(false, Eye(d), far), Is.True, $"at {d}");
        zoom.ZoomOutScale = 2f;
        Assert.That(SunShadowBox.Reaches(true, Eye(2 * distance), far), Is.False);
        // at the limit the square is neither lost nor taken again
        Assert.That(SunShadowBox.Reaches(true, 1.05f * far, far), Is.True);
        Assert.That(SunShadowBox.Reaches(false, 1.05f * far, far), Is.False);
    }
}
