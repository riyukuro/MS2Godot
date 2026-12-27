using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Where the one-line ticker stands on a phone (<see cref="TickerPlace"/>).</summary>
public class TickerPlaceTests
{
    static readonly PhoneScreen Large = new(3120, 1440, 512, 145, 0, 0, 0);
    static readonly RectD Chat = new(2512, 182, 605, 141), Buttons = new(2100, 610, 1000, 800);

    static RectD Box(TickerPlace p) => new(p.X, p.Y, NativeCommunityPopup.Panel.W * p.Scale, NativeCommunityPopup.Panel.H * p.Scale);

    [Test]
    public void HangsUnderTheChatLineAtItsWidth()
    {
        var place = TickerPlace.Of(Large, 1, Chat, default, Buttons);
        var box = Box(place);
        Assert.That((box.X, box.W), Is.EqualTo((Chat.X, Chat.W)).Using<double>((a, b) => Math.Abs(a - b) <= 1 ? 0 : 1));
        Assert.That(place.Scale * 16, Is.GreaterThanOrEqualTo(34));
        Assert.That(place.Reach * place.Scale, Is.GreaterThanOrEqualTo(141));
        double top = box.Y + box.H / 2 - place.Reach * place.Scale / 2, foot = top + place.Reach * place.Scale;
        Assert.That(top, Is.GreaterThanOrEqualTo(Chat.Y + Chat.H - 1));
        Assert.That(foot, Is.LessThan(Buttons.Y));
    }

    [Test]
    public void GoesUnderTheEntranceAndStaysOverTheButtons()
    {
        var entrance = new RectD(2800, 330, 300, 110);
        Assert.That(Box(TickerPlace.Of(Large, 1, Chat, entrance, Buttons)).Y, Is.GreaterThan(entrance.Y + entrance.H));
        var high = new RectD(2100, 420, 1000, 1000);
        var box = Box(TickerPlace.Of(Large, 1, Chat, default, high));
        Assert.That(box.Y + box.H, Is.LessThan(high.Y));
    }

    /// <summary>A mirrored layout has the chat line at the left: the ticker starts where it does.</summary>
    [Test]
    public void FollowsAMirroredChatLineAndStandsAtTheEdgeWithoutOne()
    {
        var left = Chat with { X = 150 };
        Assert.That(Box(TickerPlace.Of(Large, 4, left, default, default)).X, Is.EqualTo(150));
        foreach (var screen in new[] { Large, new PhoneScreen(2400, 1080, 405, 0, 0, 110, 0), new PhoneScreen(1280, 720, 270, 0, 0, 0, 0) })
        {
            var box = Box(TickerPlace.Of(screen, .5f, default, default, default));
            Assert.That(box.X, Is.Positive);
            Assert.That(box.X + box.W, Is.LessThan(screen.Width - screen.Right));
            Assert.That(box.Y, Is.Positive);
        }
    }

    /// <summary>A wide chat line has a wide ticker under it, a larger one ends where the chat line does.</summary>
    [Test]
    public void IsInLineWithTheChatLineAtItsOuterEdge()
    {
        var wide = new RectD(2200, 182, 900, 141);
        var box = Box(TickerPlace.Of(Large, 1, wide, default, default));
        Assert.That((box.X, box.W), Is.EqualTo((2200d, 900d)).Using<double>((a, b) => Math.Abs(a - b) <= 1 ? 0 : 1));
        box = Box(TickerPlace.Of(Large, 4, Chat, default, default));
        Assert.That(box.W, Is.GreaterThan(Chat.W + 100));
        Assert.That(box.X + box.W, Is.EqualTo(Chat.X + Chat.W).Within(1));
    }

    /// <summary>Buttons up to the upper edge do not push it off the screen.</summary>
    [Test]
    public void StaysOnTheScreen()
    {
        var place = TickerPlace.Of(Large, 1, Chat, default, new RectD(2100, 60, 1000, 1300));
        var box = Box(place);
        Assert.That(box.Y + box.H / 2 - place.Reach * place.Scale / 2, Is.GreaterThanOrEqualTo(-1));
    }
}
