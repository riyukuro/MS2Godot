using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// GitHub issue #54: a right-button drag turns the preview character on the character select and character creation
/// screens by UICameraEditDialog's rule (uicameraeditdialog.cpp:334-356 and :420-429): (x - pressed x) / 256 * 180 degrees
/// added to the rotation at the press, the face toward the drag. Both screens share <see cref="PreviewTurn"/>.
/// </summary>
[TestFixture]
public class PreviewTurnTests
{
    const float Rate = 180f / 256f;

    /// <summary>Where a character that faces +Z (toward a camera looking down -Z, whose right is +X) faces after the turn.</summary>
    static (float x, float z) Face(PreviewTurn t) => (MathF.Sin(t.YawRadians), MathF.Cos(t.YawRadians));

    /// <summary>The rate is the client's 180 degrees per 256 pixels (this compiles on the earlier 0.8 rate and fails by value there);
    /// the sign and the press-point angle are checked through the scene's input path by the headless lobby_turn check.</summary>
    [Test]
    public void TheRateIs180DegreesPer256Pixels() => Assert.That(PreviewTurn.DegreesPerPixel, Is.EqualTo(180f / 256f));

    [Test]
    public void ARightDragOf100PixelsTurnsTheFaceTowardTheDragByTheClientRate()
    {
        var t = new PreviewTurn();
        t.Button(PreviewTurn.RightButton, true, 500);
        for (int x = 510; x <= 600; x += 10) t.Move(x);
        t.Move(600);
        Assert.That(t.Yaw, Is.EqualTo(100 * Rate).Within(1e-3), "70.3125 degrees: dx / 256 * 180");
        Assert.That(t.YawRadians, Is.EqualTo(100 * Rate * MathF.PI / 180f).Within(1e-5));
        var (fx, fz) = Face(t);
        Assert.That(fx, Is.GreaterThan(0.9f), "toward the right of a camera facing the character");
        Assert.That(fz, Is.GreaterThan(0f));
    }

    [Test]
    public void ALeftDragTurnsTheFaceTowardTheLeft()
    {
        var t = new PreviewTurn();
        t.Button(PreviewTurn.RightButton, true, 500);
        t.Move(400);
        Assert.That(t.Yaw, Is.EqualTo(360 - 100 * Rate).Within(1e-3), "a negative angle wraps by 360, as the client does");
        Assert.That(Face(t).x, Is.LessThan(-0.9f));
    }

    [Test]
    public void TheAngleIsAbsoluteFromThePressPoint()
    {
        var t = new PreviewTurn();
        t.Button(PreviewTurn.RightButton, true, 500);
        t.Move(700);
        t.Move(600);   // the pointer came back part of the way: the angle follows the pointer, it does not add steps
        Assert.That(t.Yaw, Is.EqualTo(100 * Rate).Within(1e-3));
    }

    [Test]
    public void ANewPressStartsFromTheAngleKeptAndItsOwnPointer()
    {
        var t = new PreviewTurn();
        t.Button(PreviewTurn.RightButton, true, 500);
        t.Move(600);
        t.Button(PreviewTurn.RightButton, false, 600);
        Assert.That(t.Move(900), Is.EqualTo(100 * Rate).Within(1e-3), "a move without the button turns nothing, no snap back");
        t.Button(PreviewTurn.RightButton, true, 300);
        t.Move(400);
        Assert.That(t.Yaw, Is.EqualTo(200 * Rate).Within(1e-3));
    }

    [Test]
    public void OtherButtonsDoNothing()
    {
        var t = new PreviewTurn();
        t.Button(1, true, 100);   // left
        t.Button(3, true, 100);   // middle
        Assert.That(t.Dragging, Is.False);
        Assert.That(t.Move(300), Is.EqualTo(0f));
        Assert.That(t.Yaw, Is.EqualTo(0f));
    }

    [Test]
    public void ANewCharacterStartsAtTheSpawnFacing()
    {
        var t = new PreviewTurn();
        t.Button(PreviewTurn.RightButton, true, 0);
        t.Move(300);
        t.Reset();   // a new job, gender or random look at creation, a new preview at select
        Assert.That(t.Yaw, Is.EqualTo(0f));
        Assert.That(t.Dragging, Is.False, "the press belonged to the old preview");
        Assert.That(t.Move(310), Is.EqualTo(0f));
    }
}
