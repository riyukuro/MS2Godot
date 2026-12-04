using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// flash.display.Graphics paths: moveTo / lineTo / curveTo are recorded as the client's DrawingContext records them
/// (sfr_gfx_06e.cpp), a fill closes its path and fills even-odd, a lineStyle strokes the path and widens the bounds by half
/// its width, and the shape hit test (HitTestShapes, the client's DefPointTestLocal) tests the filled path, not its
/// rectangle. Each case also runs one census caller's draw sequence as the movie runs it: the pop-up blocker
/// (PopUpManager), the matinee bars (entity.Matinee), the minimap storm ring (controls.Storm) and the trigger editor's
/// connection curves (TriggerState).
/// </summary>
public class GraphicsPathTests
{
    static (Runtime rt, Player p) Empty()
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        return (rt, p);
    }

    static AsSprite OnStage(Runtime rt, Player p, double x = 0, double y = 0)
    {
        var s = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        s.x = x; s.y = y;
        p.Stage.addChild(s);
        return s;
    }

    static void AreBounds(RectD b, double x, double y, double w, double h)
    {
        Assert.That(b.X, Is.EqualTo(x).Within(0.06), $"x of {b}");
        Assert.That(b.Y, Is.EqualTo(y).Within(0.06), $"y of {b}");
        Assert.That(b.W, Is.EqualTo(w).Within(0.06), $"width of {b}");
        Assert.That(b.H, Is.EqualTo(h).Within(0.06), $"height of {b}");
    }

    [Test]
    public void AFilledLinePathHitsInsideOnly()
    {
        var (rt, p) = Empty();
        var g = OnStage(rt, p).graphics;
        g.beginFill(0xff0000);
        g.moveTo(0, 0); g.lineTo(100, 0); g.lineTo(100, 100); g.lineTo(0, 100);
        // no endFill and no closing lineTo: the fill closes the path itself
        Assert.That(p.HitTestShapes(50, 50), Is.True, "inside the square");
        Assert.That(p.HitTestShapes(150, 50), Is.False, "right of the square");
        AreBounds(g.Bounds, 0, 0, 100, 100);
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void ATriangleHitsByItsOutlineNotItsRectangle()
    {
        var (rt, p) = Empty();
        var g = OnStage(rt, p, 100, 100).graphics;
        g.beginFill(0x00ff00);
        g.moveTo(0, 0); g.lineTo(100, 0); g.lineTo(0, 100); g.endFill();
        Assert.That(p.HitTestShapes(120, 120), Is.True, "inside the triangle");
        Assert.That(p.HitTestShapes(190, 190), Is.False, "inside the rectangle, outside the triangle");
        Assert.That(p.HitTestShapes(250, 150), Is.False, "outside both");
    }

    [Test]
    public void AStrokedLineWidensItsBoundsAndDoesNotHit()
    {
        var (rt, p) = Empty();
        var g = OnStage(rt, p).graphics;
        g.lineStyle(4.0, 0xff0000u);
        g.moveTo(10, 10); g.lineTo(110, 10);
        AreBounds(g.Bounds, 8, 8, 104, 4);
        // the client's shape test reads fills only: a stroke alone is not hit
        Assert.That(p.HitTestShapes(60, 10), Is.False);
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void ACurveFillsItsOutline()
    {
        var (rt, p) = Empty();
        var g = OnStage(rt, p).graphics;
        g.beginFill(0x0000ff);
        g.moveTo(0, 0); g.curveTo(100, 100, 0, 200); g.endFill();
        // the curve's furthest point is x 50 at y 100 (half of the control point's 100)
        Assert.That(p.HitTestShapes(40, 100), Is.True, "inside the curve");
        Assert.That(p.HitTestShapes(60, 100), Is.False, "between the curve and its control point");
        Assert.That(p.HitTestShapes(40, 20), Is.False, "outside the curve near its start");
        AreBounds(g.Bounds, 0, 0, 50, 200);
    }

    [Test]
    public void OneFillOverTwoRectanglesIsEvenOdd()
    {
        var (rt, p) = Empty();
        var g = OnStage(rt, p).graphics;
        g.beginFill(0);
        g.drawRect(0, 0, 100, 100);
        g.drawRect(25, 25, 50, 50);
        g.endFill();
        Assert.That(p.HitTestShapes(10, 10), Is.True, "in the frame");
        Assert.That(p.HitTestShapes(50, 50), Is.False, "in the hole");
    }

    /// <summary>PopUpManager's modal blocker: a hairline of alpha 0 and an alpha 0 fill over the stage, hit everywhere.</summary>
    [Test]
    public void PopUpBlockerHitsOverTheStage()
    {
        var (rt, p) = Empty();
        var g = OnStage(rt, p).graphics;
        g.lineStyle(0.0, 0xffffffu, 0.0);
        g.beginFill(0xffffff, 0);
        g.drawRect(0, 0, 800, 600);
        g.endFill();
        Assert.That(p.HitTestShapes(400, 300), Is.True);
        Assert.That(p.HitTestShapes(799, 599), Is.True);
        AreBounds(g.Bounds, 0, 0, 800, 600);
    }

    /// <summary>entity.Matinee.onAddedToStage: lineStyle(1); beginFill(0); drawRect(0, 0, stageWidth + 10, height), no endFill.</summary>
    [Test]
    public void MatineeBarCarriesItsHairline()
    {
        var (rt, p) = Empty();
        var bar = OnStage(rt, p, -5, 0);
        var g = bar.graphics;
        g.lineStyle(1.0);
        g.beginFill(0);
        g.drawRect(0, 0, 810, 60);
        AreBounds(g.Bounds, -0.5, -0.5, 811, 61);
        Assert.That(p.HitTestShapes(400, 30), Is.True, "on the bar");
        Assert.That(p.HitTestShapes(400, 80), Is.False, "below the bar");
    }

    /// <summary>controls.Storm.drawCircle: beginFill(0, 0); lineStyle(3, m_color); drawCircle(0, 0, r); endFill.</summary>
    [Test]
    public void StormRingStrokesAndHitsInside()
    {
        var (rt, p) = Empty();
        var g = OnStage(rt, p, 200, 200).graphics;
        g.clear();
        g.beginFill(0, 0);
        g.lineStyle(3.0, 0xffu);
        g.drawCircle(0, 0, 100);
        g.endFill();
        AreBounds(g.Bounds, -101.5, -101.5, 203, 203);
        Assert.That(p.HitTestShapes(200, 200), Is.True, "the alpha 0 fill is hit");
        Assert.That(p.HitTestShapes(280, 280), Is.False, "inside the circle's rectangle, outside the circle");
    }

    /// <summary>TriggerState's connection line: lineStyle(2, 0x004DFF, 1); moveTo; curveTo, a stroke with no fill.</summary>
    [Test]
    public void TriggerConnectionCurveBoundsFollowTheCurve()
    {
        var (rt, p) = Empty();
        var g = OnStage(rt, p).graphics;
        g.lineStyle(2.0, 0x004dffu, 1.0);
        g.moveTo(0, 0); g.curveTo(50, 100, 100, 0);
        AreBounds(g.Bounds, -1, -1, 102, 52);
        Assert.That(p.HitTestShapes(50, 25), Is.False, "a stroke alone is not hit");
    }

    [Test]
    public void ClearEndsThePaths()
    {
        var (rt, p) = Empty();
        var g = OnStage(rt, p).graphics;
        g.beginFill(0); g.drawRect(0, 0, 100, 100); g.endFill();
        Assert.That(p.HitTestShapes(50, 50), Is.True);
        g.clear();
        Assert.That(p.HitTestShapes(50, 50), Is.False);
        Assert.That(g.Bounds, Is.EqualTo(RectD.None));
    }

    static void Triangle(AsGraphics g)
    {
        g.beginFill(0x00ff00);
        g.moveTo(0, 0); g.lineTo(100, 0); g.lineTo(0, 100); g.endFill();
    }

    /// <summary>The mouse walk (TopMost, MouseTarget) tests a script drawing by its fills, as Sprite::PointTestLocal
    /// with HitTest_TestShape does: a click inside the drawn triangle's rectangle but outside the triangle goes to the
    /// sprite below.</summary>
    [Test]
    public void AClickOnADrawnTrianglesCornerGoesBelow()
    {
        var (rt, p) = Empty();
        var below = OnStage(rt, p);
        below.graphics.beginFill(0x0000ff); below.graphics.drawRect(0, 0, 400, 400); below.graphics.endFill();
        var tri = OnStage(rt, p, 100, 100);
        Triangle(tri.graphics);
        Assert.That(p.MouseTarget(120, 120), Is.SameAs(tri), "inside the triangle");
        Assert.That(p.MouseTarget(190, 190), Is.SameAs(below), "in the triangle's rectangle, outside the triangle");
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>A script Shape's drawing (ShapeObject::PointTestLocal, the drawing first): its transparent corner gives
    /// no hit to its sprite, and getObjectsUnderPoint (sfr_as3_18.cpp:1261, the shape tested) leaves it out there.</summary>
    [Test]
    public void AScriptShapesTriangleHitsByItsFill()
    {
        var (rt, p) = Empty();
        var below = OnStage(rt, p);
        below.graphics.beginFill(0x0000ff); below.graphics.drawRect(0, 0, 400, 400); below.graphics.endFill();
        var holder = OnStage(rt, p, 100, 100);
        var sh = (AsShape)rt.GetClass("flash.display.Shape").Construct();
        holder.addChild(sh);
        Triangle(sh.graphics);
        Assert.That(p.MouseTarget(120, 120), Is.SameAs(holder), "inside the triangle");
        Assert.That(p.MouseTarget(190, 190), Is.SameAs(below), "outside the triangle");
        Assert.That(p.ObjectsUnder(holder, 120, 120), Does.Contain(sh));
        Assert.That(p.ObjectsUnder(holder, 190, 190), Does.Not.Contain(sh));
    }

    /// <summary>A script mask drawn as a triangle clips the hit by its shape (sfr_gfx_06d.cpp:318, PointTestLocal with
    /// HitTest_TestShape), not by its rectangle.</summary>
    [Test]
    public void ATriangleMaskClipsTheHitByItsShape()
    {
        var (rt, p) = Empty();
        var masked = OnStage(rt, p, 100, 100);
        masked.graphics.beginFill(0xff0000); masked.graphics.drawRect(0, 0, 100, 100); masked.graphics.endFill();
        // the mask off the display list, so only the masked sprite can take the hit
        var m = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        m.x = 100; m.y = 100;
        Triangle(m.graphics);
        masked.mask = m;
        Assert.That(p.MouseTarget(120, 120), Is.SameAs(masked), "inside the mask's triangle");
        Assert.That(p.MouseTarget(190, 190), Is.Not.SameAs(masked), "in the mask's rectangle, outside its triangle");
    }
}
