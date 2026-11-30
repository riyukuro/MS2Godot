using NUnit.Framework;
namespace Ms2.Net.Tests;

public class CameraMathTests {
    static void Is3(float x, float y, float z, (float, float, float) e) {
        Assert.That(x, Is.EqualTo(e.Item1).Within(0.01)); Assert.That(y, Is.EqualTo(e.Item2).Within(0.01)); Assert.That(z, Is.EqualTo(e.Item3).Within(0.01));
    }

    [Test] public void DefaultFieldCameraGivesSniffedView() {
        // map 2000001 has no <camera> in fielddata, so hangle 45 / vangle 30 apply: the placed eye relative to the look point (MS2 axes, z up) is (-777.8, -777.8, 952.6)
        // (live run); the sniffs carry (90, 45, -40) on that map and on ~40 others, the int16 field truncating -40.89
        var (x, y, z) = CameraMath.Euler(-777.8, -777.8, 952.6, 0, 0, 0);
        Is3(x, y, z, (90f, 45f, -40.89f));
        Assert.That((short) z, Is.EqualTo((short) -40));
    }

    [Test] public void HangleZeroCameraGivesSniffedView() {
        // maps with <camera hangle="0" vangle="50"> carry (57, 90, 0) in the sniffs (2000290); the Field places the eye at (d sin yaw, d cos yaw, d cos pitch), yaw 180, pitch 50
        var (x, y, z) = CameraMath.Euler(0, -1, Math.Cos(50 * Math.PI / 180), 0, 0, 0);
        Is3(x, y, z, (57.27f, 90f, 0f));
        // vangle 90 (map 61000004): (90, 90, 0)
        (x, y, z) = CameraMath.Euler(0, -1, 0, 0, 0, 0);
        Is3(x, y, z, (90f, 90f, 0f));
    }
    [Test] public void Float32PerturbedHangleZeroEyeStaysAtPole() {
        var (x, y, z) = CameraMath.Euler(1e-7, -1, Math.Cos(50 * Math.PI / 180), 0, 0, 0);
        Is3(x, y, z, (57.27f, 90f, 0f));
    }
    [Test] public void NegativePoleGivesPositiveX() {
        var (x, y, z) = CameraMath.Euler(0, 1, Math.Cos(50 * Math.PI / 180), 0, 0, 0);
        Is3(x, y, z, (122.73f, -90f, 0f));
    }

    [Test] public void TopViewWithAYUpAxisGivesAQuarterTurn() {
        // the home top view: the eye straight over the look point (offset (0, 0, 1)) with the option row's up axis UNIT_Y (cameramode.cpp:316-331).
        // right = dir x up = (1, 0, 0), up' = (0, 1, 0): the matrix has m02 = 1, the +90 pole of ToEulerAnglesXYZ, so (0, 90, 0), not the (0, 0, 0) of a Z up axis.
        var (x, y, z) = CameraMath.Euler(0, 0, 1000, 0, 0, 0, 0, 1, 0);
        Is3(x, y, z, (0f, 90f, 0f));
        Is3(CameraMath.Euler(0, 0, 1000, 0, 0, 0).X, CameraMath.Euler(0, 0, 1000, 0, 0, 0).Y, CameraMath.Euler(0, 0, 1000, 0, 0, 0).Z, (0f, 0f, 0f));
        // a Z up axis through the long form is the short form
        Is3(CameraMath.Euler(-777.8, -777.8, 952.6, 0, 0, 0, 0, 0, 1).X, CameraMath.Euler(-777.8, -777.8, 952.6, 0, 0, 0, 0, 0, 1).Y,
            CameraMath.Euler(-777.8, -777.8, 952.6, 0, 0, 0, 0, 0, 1).Z, (90f, 45f, -40.89f));
        // the view along the up axis has no right vector
        Assert.That(CameraMath.Euler(0, 0, 1000, 0, 0, 0, 0, 0, 1), Is.EqualTo((0f, 0f, 0f)));
    }

    [Test] public void TheFramesCameraFieldAllocatesNothing() {
        // Field.Show computes this every frame (the sync record's camera field)
        double sink = 0;
        for (int i = 0; i < 100; i++) sink += CameraMath.Euler(-777.8, -777.8 + i, 952.6, 0, 0, 0, 0, 0, 1).X;   // warm up the JIT
        long least = long.MaxValue;
        for (int w = 0; w < 5; w++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) sink += CameraMath.Euler(-777.8, -777.8 + i, 952.6, 0, 0, 0, 0, 1, 0).Y;
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.That(least, Is.EqualTo(0), "the least of 5 windows of 1000 calls " + sink);
    }
}
