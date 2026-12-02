using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The guide balloons' screen fit and one-at-a-time rule (a deviation from the client, which has neither:
/// uiguideeventarrow.cpp:519-600, guideentity_1b.cpp:350-440). Godot-free and data-free.</summary>
public class GuideBalloonLayoutTests
{
    [TestCase(100, 200, 1920, 0)]          // inside: untouched
    [TestCase(-30, 200, 1920, 30)]         // cut at the left edge: moved right
    [TestCase(1800, 355, 1920, -235)]      // cut at the right edge: moved left until the edge
    [TestCase(10, 3000, 1920, -10)]        // wider than the screen: starts at the edge
    [TestCase(1565, 355, 1920, 0)]         // ends exactly at the edge
    public void ShiftIn(double pos, double size, double screen, double expected) =>
        Assert.That(GuideBalloonLayout.ShiftIn(pos, size, screen), Is.EqualTo(expected).Within(1e-9));

    [Test]
    public void KeepOnScreenShiftsBothAxes()
    {
        var (dx, dy) = GuideBalloonLayout.KeepOnScreen(new BalloonBox(1700, -20, 355, 136), 1920, 1080);
        Assert.That((dx, dy), Is.EqualTo((-135.0, 20.0)));
    }

    [Test]
    public void TheArrowMovesBackByTheShiftInsideTheBody()
    {
        // body 355 long, arrow 50: its place was 152 (centered); the balloon moved left by 135 -> the arrow moves right
        Assert.That(GuideBalloonLayout.ArrowAfterShift(152, -135, 355, 50), Is.EqualTo(287).Within(1e-9));
        // a shift past the body's end stops at the body's last arrow place
        Assert.That(GuideBalloonLayout.ArrowAfterShift(152, -400, 355, 50), Is.EqualTo(305).Within(1e-9));
        Assert.That(GuideBalloonLayout.ArrowAfterShift(152, 400, 355, 50), Is.EqualTo(0).Within(1e-9));
        Assert.That(GuideBalloonLayout.ArrowAfterShift(152, 0, 355, 50), Is.EqualTo(152).Within(1e-9));
    }

    [Test]
    public void BoxesThatOnlyTouchDoNotOverlap()
    {
        var a = new BalloonBox(0, 0, 100, 50);
        Assert.That(a.Overlaps(new BalloonBox(100, 0, 100, 50)), Is.False);
        Assert.That(a.Overlaps(new BalloonBox(99, 49, 100, 50)), Is.True);
        Assert.That(a.Overlaps(new BalloonBox(0, 50, 100, 50)), Is.False);
    }

    [Test]
    public void OfOverlappingBalloonsTheLowestIdShowsAndTheOthersWait()
    {
        var c = new List<(int, BalloonBox)>
        {
            (70000, new BalloonBox(1500, 800, 355, 136)),
            (10553, new BalloonBox(1560, 800, 355, 136)),
            (10740, new BalloonBox(1530, 800, 355, 136)),
            (10650, new BalloonBox(20, 30, 300, 100)),     // far away: shows too
        };
        var shown = GuideBalloonLayout.ChooseShown(c, new HashSet<int>());
        Assert.That(shown, Is.EquivalentTo(new[] { 10553, 10650 }));
    }

    [Test]
    public void ABalloonAlreadyShowingKeepsItsPlaceOverALowerId()
    {
        var c = new List<(int, BalloonBox)>
        {
            (10553, new BalloonBox(1560, 800, 355, 136)),
            (10740, new BalloonBox(1530, 800, 355, 136)),
        };
        Assert.That(GuideBalloonLayout.ChooseShown(c, new HashSet<int> { 10740 }), Is.EquivalentTo(new[] { 10740 }));
        // the shown one closes: the waiting one shows
        Assert.That(GuideBalloonLayout.ChooseShown(c.Skip(1).ToList(), new HashSet<int> { 10740 }), Is.EquivalentTo(new[] { 10740 }));
        Assert.That(GuideBalloonLayout.ChooseShown(c.Take(1).ToList(), new HashSet<int>()), Is.EquivalentTo(new[] { 10553 }));
    }
}
