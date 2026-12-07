using System.Numerics;
using Ms2.Formats.World;
using Ms2.Net;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Mode-5 action camera path evaluation (<see cref="ActionCameraPath"/>, camera.cpp:2384-2440, actioncameramode.cpp:60-97)
/// and non-target LocalCamera construction (<see cref="LocalCameraModes.FromNonTarget"/>, localtargetcameramode.cpp:119-129).
/// </summary>
public class ActionCameraPathTests
{
    [Test]
    public void MatrixToNegatedEulerDegRoundTripsCameraMathFromEuler()
    {
        var angles = new Vector3(15f, -25f, 40f);
        double[] m = new double[9];
        // FromEuler uses (+a, +b, +c); CActionCameraMode negates ToEulerAnglesXYZ, so verify with (-angles)
        CameraMath.FromEuler(-angles.X, -angles.Y, -angles.Z, m);
        var got = ActionCameraPath.MatrixToNegatedEulerDeg(m);
        Assert.That(got.X, Is.EqualTo(angles.X).Within(1e-3f));
        Assert.That(got.Y, Is.EqualTo(angles.Y).Within(1e-3f));
        Assert.That(got.Z, Is.EqualTo(angles.Z).Within(1e-3f));
    }

    [Test]
    public void SamplerClampsTimeAndKeepsStayLockedAndEndInterpolation()
    {
        var path = ActionCameraPath.FromSampler(2.0f, stayLocked: true, endInterpolation: 0.75f,
            t => (new Vector3(t * 100f, 0f, 50f), new Vector3(0f, 0f, t * 45f), 30f + t * 10f));

        Assert.That(path.HasCamera, Is.True);
        Assert.That(path.MaxTime, Is.EqualTo(2.0f));
        Assert.That(path.StayLocked, Is.True);
        Assert.That(path.EndInterpolation, Is.EqualTo(0.75f));

        var s0 = path.Sample(-1f);
        Assert.That(s0.Position, Is.EqualTo(new Vector3(0f, 0f, 50f)));
        Assert.That(s0.Fov, Is.EqualTo(30f));

        var sMid = path.Sample(1.0f);
        Assert.That(sMid.Position, Is.EqualTo(new Vector3(100f, 0f, 50f)));
        Assert.That(sMid.RotationDeg.Z, Is.EqualTo(45f));
        Assert.That(sMid.Fov, Is.EqualTo(40f));

        var sEnd = path.Sample(5.0f);
        Assert.That(sEnd.Position, Is.EqualTo(new Vector3(200f, 0f, 50f)));
        Assert.That(sEnd.Fov, Is.EqualTo(50f));
    }

    [Test]
    public void LocalCameraFromNonTargetPreservesPreviousModeAndLooseConstants()
    {
        var setting = new LocalCameraSetting(42f, 250f, 18000f, new Vector3(10f, 20f, 30f), new Vector3(5f, 10f, 90f));
        var prev = LocalCameraModes.FromNonTarget(4, setting, (2.5f, 3.0f, 1.5f), 150f, 1200f);

        Assert.That(prev.Type, Is.EqualTo(4));
        Assert.That(prev.Setting, Is.EqualTo(setting));
        Assert.That(prev.Shown.Position, Is.EqualTo(setting.Position));
        Assert.That(prev.Placed.Rotation, Is.EqualTo(setting.Rotation));
        Assert.That(prev.LooseFinal, Is.EqualTo(2.5f));
        Assert.That(prev.LooseNow, Is.EqualTo(3.0f));
        Assert.That(prev.LooseUpdate, Is.EqualTo(1.5f));

        var cam = new LocalTargetCamera(prev);
        Assert.That(cam.PreviousType, Is.EqualTo(4));
        Assert.That(cam.PreviousSetting, Is.EqualTo(setting));
    }
}
