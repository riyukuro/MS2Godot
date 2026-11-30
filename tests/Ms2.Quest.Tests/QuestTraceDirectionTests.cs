using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>The quest guide arrow's direction: the client adds the field's camera horizontal angle to the look-at yaw
/// (UIQuestGuideDialog::GetNavigation, uiquesteventlistener.cpp:1285-1313) and the movie rotates its arrow by the negative of
/// that (clockwise-positive Flash rotation, 0 = up). MS2 is z-up: x east, y north; the camera at horizontal angle h looks
/// along the bearing h clockwise from +y.</summary>
public class QuestTraceDirectionTests
{
    static readonly (string Name, double X, double Y)[] Compass =
    {
        ("N", 0, 1), ("NE", 1, 1), ("E", 1, 0), ("SE", 1, -1), ("S", 0, -1), ("SW", -1, -1), ("W", -1, 0), ("NW", -1, 1),
    };

    static double Norm(double deg) { deg %= 360; return deg < 0 ? deg + 360 : deg; }

    /// <summary>The arrow's Flash rotation in degrees the movie shows for a target at (dx, dy) from the player.</summary>
    static double ArrowRotation(double dx, double dy, double hAngle) =>
        Norm(-(QuestTrace.BeamYaw((0, 0, 0), (dx * 10, dy * 10, 0)) + hAngle));

    [Test]
    public void ArrowPointsAtTheTargetOnScreenForEveryCompassDirectionAndCameraAngle()
    {
        int checkedCount = 0;
        foreach (double h in new[] { 0.0, 45, 135, 200 })
            foreach (var (name, dx, dy) in Compass)
            {
                // screen angle clockwise from up = the target's bearing minus the camera's bearing
                double bearing = Math.Atan2(dx, dy) * 180 / Math.PI;
                double expected = Norm(bearing - h);
                double got = ArrowRotation(dx, dy, h);
                double diff = Math.Abs(got - expected);
                Assert.That(Math.Min(diff, 360 - diff), Is.LessThan(1e-6), $"{name} with camera angle {h}: arrow {got}, expected {expected}");
                checkedCount++;
            }
        Assert.That(checkedCount, Is.EqualTo(32));
    }

    [Test]
    public void TargetOnTheCameraLeftPointsLeftAndTheRightPointsRight()
    {
        // the default camera angle 45 looks along the bearing 45: its left is the bearing 315, its right the bearing 135
        Assert.That(ArrowRotation(-Math.Sqrt(0.5), Math.Sqrt(0.5), 45), Is.EqualTo(270).Within(1e-6));   // left
        Assert.That(ArrowRotation(Math.Sqrt(0.5), -Math.Sqrt(0.5), 45), Is.EqualTo(90).Within(1e-6));    // right
        Assert.That(ArrowRotation(Math.Sqrt(0.5), Math.Sqrt(0.5), 45), Is.EqualTo(0).Within(1e-6));      // ahead (up)
        Assert.That(ArrowRotation(-Math.Sqrt(0.5), -Math.Sqrt(0.5), 45), Is.EqualTo(180).Within(1e-6));  // behind (down)
    }

    /// <summary>The 3D beam: CQuestNavigator::FUN_140c99ee0 (questnavigator.cpp:234) sets the root of Eff_Quest_Navigation.nif to
    /// EulerToMatrix (0x140b86230) of the trace's angles, i.e. MakeZRotation(-yaw) applied to column vectors, a counter-clockwise
    /// turn by the yaw. The nif's arrow head (Pyramid01) lies on its +Y, so +Y turned by the yaw points at the target.</summary>
    [Test]
    public void BeamArrowHeadPointsAtTheTargetInEveryCompassDirection()
    {
        foreach (var (name, dx, dy) in Compass)
        {
            double a = -QuestTrace.BeamYaw((0, 0, 0), (dx * 10, dy * 10, 0)) * Math.PI / 180;
            double s = Math.Sin(a), c = Math.Cos(a);
            // MakeZRotation(a): rows (c, s, 0), (-s, c, 0), (0, 0, 1); times the column (0, 1, 0)
            double hx = s, hy = c;
            double len = Math.Sqrt(dx * dx + dy * dy);
            Assert.That(hx, Is.EqualTo(dx / len).Within(1e-9), $"{name}: arrow head x");
            Assert.That(hy, Is.EqualTo(dy / len).Within(1e-9), $"{name}: arrow head y");
        }
    }
}
