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

    /// <summary>The box the HUD gives for a part it does not show: no size, at the screen's corner, and yet not the empty box.</summary>
    static readonly RectD Hidden = new(0, 0, 0, 0);

    /// <summary>A small phone HUD shows no chat line: the small map is in that corner, with the event's cards beside it and the buttons close below.</summary>
    [Test]
    public void StandsBesideTheSmallMapWhereNoChatLineIs()
    {
        var screen = new PhoneScreen(1280, 720, 270, 0, 0, 0, 0);
        RectD map = new(1096, 0, 184, 122), cards = new(1012, 0, 60, 80), buttons = new(690, 138, 590, 530), boss = new(440, 0, 400, 62);
        foreach (var bar in new[] { default, boss })
        foreach (var signs in new[] { default, Hidden, cards })
        foreach (var away in new[] { default, Hidden })
        {
            var place = TickerPlace.Of(screen, .5f, away, away, buttons, map, signs, bar);
            var box = Box(place);
            double high = place.Reach * place.Scale, top = box.Y + box.H / 2 - high / 2;
            Assert.That(box.X + box.W, Is.LessThan(signs.W > 0 ? signs.X : map.X).And.GreaterThan((signs.W > 0 ? signs.X : map.X) - 20));
            Assert.That(top, Is.GreaterThanOrEqualTo(bar.H - 1));
            Assert.That(top + high, Is.LessThanOrEqualTo(buttons.Y + 1));
            Assert.That(high, Is.GreaterThanOrEqualTo(box.H - .01));
            if (bar.W <= 0) Assert.That(high, Is.GreaterThanOrEqualTo(PhoneMetrics.TapMm * screen.Dpi / 25.4 - 1));
        }
        Assert.That(TickerPlace.Corner(map, Hidden), Is.EqualTo(map));
        Assert.That(TickerPlace.Corner(Hidden, cards), Is.EqualTo(cards));
        Assert.That(TickerPlace.Corner(Hidden, Hidden).IsEmpty);
        Assert.That(TickerPlace.Corner(map, cards), Is.EqualTo(map.Union(cards)));
        // a row so long that no line fits beside it: the line is under the row, whole and on the screen
        foreach (var beside in new[] { map, default })
        {
            RectD row = new(300, 0, (beside.W > 0 ? 1080 : 1280) - 300, 80);
            var under = Box(TickerPlace.Of(screen, .5f, default, default, buttons, beside, row));
            Assert.That(under.X, Is.GreaterThanOrEqualTo(0));
            Assert.That(under.X + under.W, Is.LessThanOrEqualTo(beside.W > 0 ? beside.X : 1280));
            Assert.That(under.Y, Is.GreaterThanOrEqualTo(row.H));
            Assert.That(under.Y + under.H, Is.LessThanOrEqualTo(buttons.Y));
        }
        // a map at the other edge, and a chat line: both as before
        var free = Box(TickerPlace.Of(screen, .5f, default, default, default, map with { X = 0 }, cards with { X = 190 }));
        Assert.That(free, Is.EqualTo(Box(TickerPlace.Of(screen, .5f, default, default, default))));
        Assert.That(TickerPlace.Of(Large, 1, Chat, default, Buttons, new(2600, 0, 520, 180)), Is.EqualTo(TickerPlace.Of(Large, 1, Chat, default, Buttons)));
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
