using System;
using System.Numerics;
using NUnit.Framework;
using static Ms2.Ui.Tests.CubeLiftStepTests;

namespace Ms2.Ui.Tests;

/// <summary>The construction guide's rise: FUN_1410a77e0's speed (10 at the create, cubecraft_1.cpp:550; +-6 from a lift
/// step, cubecraft_2.cpp:1191-1196, :1213-1218) played out by StateFloat (FUN_1417c85d0, statefloat.cpp:97-145) to the next
/// band, held to the build cells (CConstructionGuideObject::vfunc_68, cubecraft_1.cpp:864-885); the craft's cell, which the
/// drawn guide follows, is the guide's (Update, cubecraft_2.cpp:1557-1561).</summary>
public class CubeGuideFloatTests
{
    static void Settle(CubeCraftState c)
    {
        for (int i = 0; i < 600 && Math.Abs(c.Guide.RiseSpeed) > 0f; i++) c.FloatStep(1.0 / 60);
    }

    [Test]
    public void ALiftStepGivesTheGuideItsRiseSpeed()
    {
        var c = BuildMode(new Owner { Point = At(11, 11, 1) }, Plot());
        c.Guide.RiseSpeed = 0f;
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(0));
        Assert.That(c.Guide.RiseSpeed, Is.EqualTo(CubeCraftState.LiftRiseSpeed));
        // a refused step leaves the speed
        c.Guide.RiseSpeed = 0f;
        Assert.That(c.LiftStep(false, 2, 2), Is.EqualTo(CubeCraftState.LiftDownRefusedText));
        Assert.That(c.Guide.RiseSpeed, Is.EqualTo(0f));
    }

    [Test]
    public void TheGuideStopsAtTheTopBuildCell()
    {
        // made over cell 4, the top of heightLimit 3 + 1: the guide at z 810, 10 into band 4
        var c = BuildMode(new Owner { Point = new Vector3(11 * 150, 11 * 150, 760f) }, Plot());
        c.Guide.RiseSpeed = 0f;
        Assert.That(GuideLayer(c), Is.EqualTo(4));
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(CubeCraftState.LiftUpRefusedText));
        Assert.That(c.Current.Lift, Is.EqualTo(0f));
        // two down (cell 2) is a build cell: the guide sinks (-6) by a band
        Assert.That(c.LiftStep(false, 2, 2), Is.EqualTo(0));
        Assert.That(c.Guide.RiseSpeed, Is.EqualTo(-CubeCraftState.LiftRiseSpeed));
        Settle(c);
        Assert.That(GuideLayer(c), Is.EqualTo(3));
        // a massive construction passes the sweep anywhere (FUN_1408a07b0)
        c.Guide.Position = At(30, 30, 9);
        c.Guide.RiseSpeed = 0f;
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(CubeCraftState.LiftUpRefusedText));
        c.BuildContext.Massive = true;
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(0));
    }

    [Test]
    public void TheGuideRisesABandAndTheCraftCellFollows()
    {
        var o = new Owner { Point = At(11, 11, 1) };
        var c = BuildMode(o, Plot());
        // the create's rise (10) lifts the guide out of its band and stops 50 to 100 into the next
        Assert.That(c.Guide.RiseSpeed, Is.EqualTo(CubeCraftState.CreateRiseSpeed));
        Settle(c);
        Assert.That(c.Guide.RiseSpeed, Is.EqualTo(0f));
        Assert.That(GuideLayer(c), Is.EqualTo(1));
        float into = (c.Guide.Position.Z - 200f) % 150f;
        Assert.That(into, Is.GreaterThan(50f).And.LessThan(100f));
        c.Update();
        float before = c.Current.Cell.Z;
        Assert.That(c.LiftStep(true, 2, 2), Is.EqualTo(0));
        Settle(c);
        c.Update();
        Assert.That(GuideLayer(c), Is.EqualTo(2));
        Assert.That(c.Current.Cell.Z, Is.EqualTo(before + 150f), "the craft's cell (and the drawn guide) takes the risen guide's cell");
        // the float is held under the top build cell: a rise there is put back each frame (vfunc_68)
        c.Guide.Position = At(11, 11, 4) + new Vector3(0f, 0f, 340f);
        c.Guide.RiseSpeed = 10f;
        for (int i = 0; i < 120; i++) c.FloatStep(1.0 / 60);
        Assert.That(GuideLayer(c), Is.EqualTo(4));
        Assert.That(c.Guide.RiseSpeed, Is.EqualTo(10f));
    }
}
