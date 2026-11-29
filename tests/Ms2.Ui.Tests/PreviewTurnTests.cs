using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// GitHub issue #54: a right-button drag turns the preview character on the character select screen. Before, nothing
/// turned it.
/// </summary>
[TestFixture]
public class PreviewTurnTests
{
    [Test]
    public void RightDragTurnsByTheRatePerPixel()
    {
        var t = new PreviewTurn();
        t.Button(PreviewTurn.RightButton, true);
        float sum = 0;
        for (int i = 0; i < 10; i++) sum += t.Move(10);
        Assert.That(sum, Is.EqualTo(100 * PreviewTurn.DegreesPerPixel).Within(1e-3));
        Assert.That(t.Yaw, Is.EqualTo(sum).Within(1e-3));
    }

    [Test]
    public void DragLeftTurnsBackAndTheAngleKeepsAfterRelease()
    {
        var t = new PreviewTurn();
        t.Button(PreviewTurn.RightButton, true);
        t.Move(100);
        t.Button(PreviewTurn.RightButton, false);
        Assert.That(t.Move(50), Is.EqualTo(0f), "a move without the button turns nothing");
        Assert.That(t.Yaw, Is.EqualTo(100 * PreviewTurn.DegreesPerPixel).Within(1e-3), "no snap back");
        t.Button(PreviewTurn.RightButton, true);
        t.Move(-100);
        Assert.That(t.Yaw, Is.EqualTo(0f).Within(1e-3));
    }

    [Test]
    public void OtherButtonsDoNothing()
    {
        var t = new PreviewTurn();
        t.Button(1, true);   // left
        t.Button(3, true);   // middle
        Assert.That(t.Dragging, Is.False);
        Assert.That(t.Move(100), Is.EqualTo(0f));
        Assert.That(t.Yaw, Is.EqualTo(0f));
    }

    [Test]
    public void ANewPreviewStartsAtTheSpawnFacing()
    {
        var t = new PreviewTurn();
        t.Button(PreviewTurn.RightButton, true);
        t.Move(300);
        t.Reset();
        Assert.That(t.Yaw, Is.EqualTo(0f));
        Assert.That(t.Dragging, Is.False, "the press belonged to the old preview");
        Assert.That(t.Move(10), Is.EqualTo(0f));
    }
}
