using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Where the bar at the top stands on a phone with its menu open (<see cref="UpperHudPlace"/>).</summary>
public class UpperHudPlaceTests
{
    static readonly (PhoneScreen Screen, RectD Quests, RectD Chat)[] Phones =
    [
        (new(3120, 1440, 512, 145, 0, 0, 0), new(148, 48, 625, 585), new(2512, 182, 605, 141)),
        (new(2400, 1080, 405, 0, 0, 110, 0), new(148, 48, 494, 386), new(1918, 182, 479, 112)),
        (new(1280, 720, 270), new(147, 33, 256, 248), new(1000, 121, 270, 75)),
    ];

    /// <summary>Between the corners and inside the safe area on both hands, with buttons for a finger and letters that can be read.</summary>
    [Test]
    public void StandsBetweenTheCorners([Values] bool mirrored, [Values] bool cornersThere)
    {
        foreach (var (screen, quests, chat) in Phones)
        {
            RectD Of(RectD b) => !cornersThere ? default : mirrored ? b with { X = screen.Width - b.X - b.W } : b;
            var p = UpperHudPlace.Of(screen, 1, [Of(quests), Of(chat)], []);
            var box = new RectD(p.X, p.Y, p.Widest * p.Scale, 2 * NativeUpperHud.FingerButton * p.Scale);
            string at = $"{screen.Width}: {box}";
            Assert.That(box.X, Is.GreaterThanOrEqualTo(screen.Left), at);
            Assert.That(box.X + box.W, Is.LessThanOrEqualTo(screen.Width - screen.Right), at);
            foreach (var c in new[] { Of(quests), Of(chat) })
                if (c.W > 0) Assert.That(box.X >= c.X + c.W || box.X + box.W <= c.X, Is.True, at);
            // the amounts, and below them all the buttons there can be at once
            Assert.That(p.Widest, Is.GreaterThan(6 * NativeUpperHud.FingerButton), at);
            Assert.That(NativeUpperHud.FingerButton * p.Scale, Is.GreaterThanOrEqualTo(PhoneMetrics.TapMm * screen.Dpi / 25.4 - .1), at);
            Assert.That(16 * p.Scale, Is.GreaterThanOrEqualTo(34.0 * screen.Height / 1440), at);
        }
    }

    [Test]
    public void GoesUnderWhatStandsInTheMiddle()
    {
        var (screen, quests, chat) = Phones[0];
        var free = UpperHudPlace.Of(screen, 1, [quests, chat], []);
        var under = UpperHudPlace.Of(screen, 1, [quests, chat], [new(1200, 20, 700, 120), default]);
        Assert.That(under.Y, Is.GreaterThan(140));
        Assert.That((under.X, under.Widest), Is.EqualTo((free.X, free.Widest)));
        Assert.That(UpperHudPlace.Of(screen, 1, [quests, chat], [new(1200, 20, 700, 120), new(1300, 160, 500, 200)]).Y, Is.GreaterThan(360));
    }

    /// <summary>Where the lower place would lie between the stick and the buttons without room, the bar stays at the upper edge.</summary>
    [Test]
    public void StaysUpWhereTheLowerPlaceHasNoRoom()
    {
        PhoneScreen screen = new(1280, 720, 294, 60, 0, 60, 0);
        RectD quests = new(63, 33, 357, 41), chat = new(871, 127, 347, 81), stick = new(117, 278, 229, 229), buttons = new(640, 269, 573, 413), kills = new(506, 101, 268, 80);
        var free = UpperHudPlace.Of(screen, 1, [quests, chat, stick, buttons], []);
        Assert.That(UpperHudPlace.Of(screen, 1, [quests, chat, stick, buttons], [kills]), Is.EqualTo(free));
        Assert.That(free.X + free.Widest * free.Scale, Is.LessThanOrEqualTo(chat.X));
        // a larger phone has the room: beside the buttons
        var (large, _, _) = Phones[0];
        RectD right = new(1908, 609, 1053, 759), left = new(256, 636, 443, 443);
        var under = UpperHudPlace.Of(large, 1, [Phones[0].Quests, Phones[0].Chat, left, right], [new(1200, 20, 700, 240)]);
        Assert.That(under.Y, Is.GreaterThan(260));
        Assert.That(under.X + under.Widest * under.Scale, Is.LessThanOrEqualTo(right.X));
    }

    /// <summary>The notice tab stands at the upper edge or under the quest strip, by the screen; what is lower does not count.</summary>
    [Test]
    public void MakesRoomForWhatItReachesDownTo()
    {
        var (screen, quests, chat) = Phones[0];
        var free = UpperHudPlace.Of(screen, 1, [quests, chat], []);
        double foot = free.Y + NativeUpperHud.Tallest * free.Scale;
        Assert.That(UpperHudPlace.Of(screen, 1, [quests, chat, new(900, foot + 1, 400, 300)], []), Is.EqualTo(free));
        Assert.That(UpperHudPlace.Of(screen, 1, [quests, chat, new(900, foot - 60, 100, 300)], []).X, Is.GreaterThan(1000));
        // reached only because a boss's bar pushes it down
        Assert.That(UpperHudPlace.Of(screen, 1, [quests, chat, new(900, foot + 60, 100, 300)], [new(1200, 20, 700, 120)]).X, Is.GreaterThan(1000));
    }
}
