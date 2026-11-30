using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class CameraZoomInputTests
{
    [Test]
    public void ZoomInWinsOverZoomOutWhetherItComesFromTheWheelOrAHeldKey()
    {
        Assert.That(CameraZoomInput.Axis(0, false, false), Is.EqualTo(0));
        Assert.That(CameraZoomInput.Axis(0, true, false), Is.EqualTo(1), "the held zoom in key");
        Assert.That(CameraZoomInput.Axis(0, false, true), Is.EqualTo(-1), "the held zoom out key");
        Assert.That(CameraZoomInput.Axis(0, true, true), Is.EqualTo(1), "both held: in wins (the first ask)");
        Assert.That(CameraZoomInput.Axis(1, false, true), Is.EqualTo(1), "a wheel notch in against a held out key");
        Assert.That(CameraZoomInput.Axis(-1, true, false), Is.EqualTo(1), "a held in key against a wheel notch out");
        Assert.That(CameraZoomInput.Axis(-1, false, false), Is.EqualTo(-1));
        Assert.That(CameraZoomInput.ZoomInAction, Is.EqualTo(300008));
        Assert.That(CameraZoomInput.ZoomOutAction, Is.EqualTo(300009));
    }
}
