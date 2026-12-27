using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Where the notice tab stands on a phone (<see cref="NoticeTabPlace"/>).</summary>
public class NoticeTabPlaceTests
{
    static readonly PhoneScreen Large = new(3120, 1440, 512, 145, 0, 0, 0), Middling = new(2400, 1080, 405, 0, 0, 110, 0), Small = new(1280, 720, 270);

    [TestCase(1f, 0, 1)]
    [TestCase(1f, 1, 1)]
    [TestCase(1f, 2, 1)]
    [TestCase(1.5f, 0, 1.5)]
    [TestCase(1.5f, 1, 1.5)]
    [TestCase(1.5f, 2, 1.5)]
    public void TheHandleStandsAtTheSafeEdgeLargeEnoughForAFinger(float pcScale, int which, double least)
    {
        var screen = new[] { Large, Middling, Small }[which];
        var place = NoticeTabPlace.Of(screen, pcScale, 0, 40);
        double tap = PhoneMetrics.TapMm * screen.Dpi / 25.4;
        Assert.That(place.Scale, Is.GreaterThanOrEqualTo(least));
        Assert.That(place.HandleBox.X, Is.EqualTo(screen.Left).Within(1));
        Assert.That(place.HandleBox.W, Is.GreaterThanOrEqualTo(tap - 1));
        Assert.That(place.HandleBox.H, Is.GreaterThanOrEqualTo(tap - 1));
        Assert.That(place.HandleBox.Y, Is.GreaterThanOrEqualTo(0));
        Assert.That(place.HandleBox.Y + place.HandleBox.H, Is.LessThanOrEqualTo(screen.Height - 40));
        // the panel's middle is the middle of the room above the bars
        Assert.That(place.Y + NativeNoticeDialog.Panel.H / 2 * place.Scale, Is.EqualTo((screen.Height - 40) / 2.0).Within(1));
        Assert.That(place.Room * place.Scale, Is.EqualTo(screen.Height - 40).Within(.1));
        Assert.That(place.Room, Is.GreaterThanOrEqualTo(419.9));
    }

    [Test]
    public void KeepsTheEdgeTheOtherControlsKeep() =>
        Assert.That(NoticeTabPlace.Of(Middling, 1, 48, 0).HandleBox.X, Is.EqualTo(48).Within(1));

    /// <summary>A large interface scale on a low screen does not take the room of the page.</summary>
    [Test]
    public void ALowScreenKeepsRoomForThePage() =>
        Assert.That(NoticeTabPlace.Of(Small, 4, 0, 40).Room, Is.EqualTo(420).Within(.1));
}
