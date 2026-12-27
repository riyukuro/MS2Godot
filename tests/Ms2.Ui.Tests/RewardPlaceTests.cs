using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Where the reward toasts stand on a phone (<see cref="RewardPlace"/>).</summary>
public class RewardPlaceTests
{
    static readonly PhoneScreen Large = new(3120, 1440, 512, 145, 0, 0, 0);
    static readonly RectD Globe = new(1400, 1150, 320, 230), Buttons = new(1907, 608, 1055, 761), Stick = new(180, 800, 560, 560);

    /// <summary>The part of the field the toast is seen in.</summary>
    static RectD Box(RewardPlace p, double title)
    {
        double w = Math.Max(RewardPlace.Band, title);
        return new(p.X + (NativeRewardNotify.Bounds.W - w) / 2 * p.Scale, p.Y, w * p.Scale, NativeRewardNotify.Bounds.H * p.Scale);
    }

    [Test]
    public void StandsInTheMiddleOverTheGlobe()
    {
        var place = RewardPlace.Of(Large, 1, 1, 100, Stick, Buttons, [Globe, default]);
        var box = Box(place, 100);
        Assert.That(box.X + box.W / 2, Is.EqualTo(1560).Within(1));
        Assert.That(box.Y + box.H, Is.LessThan(Globe.Y));
        Assert.That(place.Scale * 16, Is.GreaterThanOrEqualTo(34));
        Assert.That(place.Reach * place.Scale, Is.GreaterThanOrEqualTo(141));
        Assert.That(NativeRewardNotify.Button.Y * place.Scale + place.Y + (NativeRewardNotify.Button.H + place.Reach) / 2 * place.Scale, Is.LessThan(Globe.Y), "the button's reach");
    }

    [Test]
    public void ALongTitleGivesWayToTheButtonsAndKeepsOffTheStick()
    {
        foreach (bool mirrored in new[] { false, true })
        {
            RectD At(RectD b) => mirrored ? b with { X = Large.Width - b.X - b.W } : b;
            var (stick, buttons) = (At(Stick), At(Buttons));
            var box = Box(RewardPlace.Of(Large, 1, 1, 470, stick, buttons, [Globe]), 470);
            var (first, second) = mirrored ? (buttons, stick) : (stick, buttons);
            Assert.That(box.X, Is.GreaterThan(first.X + first.W));
            Assert.That(box.X + box.W, Is.LessThan(second.X));
        }
    }

    /// <summary>On a small phone with large text a title is wider than the room between the stick and the buttons.</summary>
    [Test]
    public void ATitleWiderThanTheRoomStandsOverBoth()
    {
        var small = new PhoneScreen(1280, 720, 210, 145, 0, 0, 0);
        RectD stick = new(190, 379, 182, 182), buttons = new(697, 376, 433, 312), globe = new(592, 559, 98, 140);
        foreach (double title in new[] { 468.0, 703 })
        {
            var box = Box(RewardPlace.Of(small, 1, 1, title, stick, buttons, [globe]), title);
            Assert.That(box.Y + box.H, Is.LessThan(376), $"title {title}");
            Assert.That(box.X, Is.GreaterThanOrEqualTo(145), $"title {title}");
            Assert.That(box.X + box.W, Is.LessThanOrEqualTo(1280), $"title {title}");
        }
        var narrow = Box(RewardPlace.Of(small, 1, 1, 200, stick, buttons, [globe]), 200);
        Assert.That(narrow.Y + narrow.H, Is.GreaterThan(376).And.LessThan(559), "a short one keeps its place");
    }

    /// <summary>The widest title fits between the kill count and the buttons under it, on either hand.</summary>
    [Test]
    public void TheWidestTitleStandsUnderTheKillCount()
    {
        var phone = new PhoneScreen(2400, 1080, 405, 145, 0, 0, 0);
        RectD kills = new(1080, 145, 384, 114), stick = new(232, 436, 351, 351), buttons = new(1410, 423, 836, 602), globe = new(1129, 850, 144, 200);
        foreach (bool mirrored in new[] { false, true })
        {
            RectD At(RectD b) => mirrored ? b with { X = phone.Width - b.X - b.W } : b;
            var box = Box(RewardPlace.Of(phone, 1, 1, 592, At(stick), At(buttons), [globe], button: false), 592);
            Assert.That(box.Y, Is.GreaterThanOrEqualTo(kills.Y + kills.H));
            Assert.That(box.Y + box.H, Is.LessThan(buttons.Y));
        }
    }

    /// <summary>Large text: a title that would not fit is drawn smaller, down to plain letters, and keeps its place over the globe.</summary>
    [Test]
    public void ALargeTitleIsDrawnSmallerBeforeItLeavesItsPlace()
    {
        var phone = new PhoneScreen(2400, 1080, 405, 145, 0, 0, 0);
        RectD stick = new(232, 436, 351, 351), buttons = new(1410, 423, 836, 602), globe = new(1129, 850, 144, 200);
        var place = RewardPlace.Of(phone, 1, 1.5, 703, stick, buttons, [globe]);
        var box = Box(place, 703);
        Assert.That(box.X, Is.GreaterThan(583));
        Assert.That(box.X + box.W, Is.LessThan(1410));
        Assert.That(box.Y, Is.GreaterThan(540));
        Assert.That(place.Scale * 16 * 1.5, Is.GreaterThanOrEqualTo(34 * .75), "letters");
        Assert.That(place.Scale, Is.LessThan(RewardPlace.Of(phone, 1, 1.5, 300, stick, buttons, [globe]).Scale));
        Assert.That(place.Reach * place.Scale, Is.GreaterThanOrEqualTo(111), "a finger, whatever the scale");
    }

    /// <summary>A bar at the upper edge, or beside the toast, does not lift it.</summary>
    [Test]
    public void OnlyWhatIsUnderItLiftsIt()
    {
        float alone = RewardPlace.Of(Large, 1, 1, 100, default, default, []).Y;
        Assert.That(RewardPlace.Of(Large, 1, 1, 100, default, default, [new(1400, 40, 300, 80), new(200, 1000, 300, 80)]).Y, Is.EqualTo(alone));
        Assert.That(RewardPlace.Of(Large, 1, 1, 100, default, default, [new(1500, 1000, 300, 80)]).Y, Is.LessThan(alone));
    }

    /// <summary>A title no size makes narrow enough stands in the middle between the screen's edges, over the buttons.</summary>
    [Test]
    public void ATitleWiderThanAllStandsBetweenTheEdges()
    {
        foreach (var screen in new[] { Large, new PhoneScreen(3120, 1440, 512, 0, 0, 145, 0), new PhoneScreen(3120, 1440, 512, 0, 0, 0, 0) })
        {
            var place = RewardPlace.Of(screen, 1, 1, 1000, Stick, Buttons, [Globe]);
            var box = Box(place, 1000);
            double middle = (screen.Left + screen.Width - screen.Right) / 2.0;
            Assert.That(box.X, Is.GreaterThanOrEqualTo(screen.Left));
            Assert.That(box.X + box.W, Is.LessThanOrEqualTo(screen.Width - screen.Right));
            Assert.That(box.Y + box.H, Is.LessThan(Buttons.Y));
            var wider = Box(RewardPlace.Of(screen, 1, 1, 1600, Stick, Buttons, [Globe]), 1600);
            Assert.That(wider.X + wider.W / 2, Is.EqualTo(middle).Within(1.5), "too wide for the screen: as much is lost at either side");
        }
    }

    /// <summary>A long title over the buttons moves aside from the quest list, whichever side that has; without the room it keeps the middle.</summary>
    [Test]
    public void ALongTitleMovesAsideFromTheQuestList()
    {
        var screen = new PhoneScreen(3120, 1440, 512, 145, 0, 0, 0);
        RectD stick = new(256, 636, 443, 443), buttons = new(1907, 608, 1054, 761), quests = new(148, 48, 625, 585);
        var box = Box(RewardPlace.Of(screen, 1, 1, 772, stick, buttons, [], false, quests), 772);
        Assert.That(box.X, Is.GreaterThanOrEqualTo(quests.X + quests.W));
        Assert.That(box.X + box.W, Is.LessThanOrEqualTo(3120));
        Assert.That(box.Y + box.H, Is.LessThanOrEqualTo(buttons.Y));
        var mirrored = new PhoneScreen(3120, 1440, 512, 0, 0, 145, 0);
        RectD Turn(RectD r) => r with { X = 3120 - r.X - r.W };
        var other = Box(RewardPlace.Of(mirrored, 1, 1, 772, Turn(stick), Turn(buttons), [], false, Turn(quests)), 772);
        Assert.That(other.X + other.W, Is.LessThanOrEqualTo(Turn(quests).X));
        Assert.That(other.X, Is.GreaterThanOrEqualTo(0));
        var middle = Box(RewardPlace.Of(screen, 1, 1, 772, stick, buttons, [], false), 772);
        var without = Box(RewardPlace.Of(screen, 1, 1, 772, stick, buttons, [], false, quests with { W = 1600 }), 772);
        Assert.That(without, Is.EqualTo(middle), "no room beside it");
        var above = Box(RewardPlace.Of(screen, 1, 1, 772, stick, buttons, [], false, quests with { H = 200 }), 772);
        Assert.That(above, Is.EqualTo(middle), "a short list ends above it");
    }

    /// <summary>Without the stick and the buttons there is nothing to give way to.</summary>
    [Test]
    public void AHiddenStickTakesNoRoom()
    {
        var screen = new PhoneScreen(3120, 1440, 512, 0, 0, 0, 0);
        foreach (double title in new double[] { 100, 700, 1300 })
        {
            var box = Box(RewardPlace.Of(screen, 1, 1, title, default, default, []), title);
            Assert.That(box.X + box.W / 2, Is.EqualTo(1560).Within(1.5), "title " + title);
        }
    }
}
