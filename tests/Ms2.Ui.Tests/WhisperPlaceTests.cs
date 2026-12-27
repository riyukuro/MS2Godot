using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Where the whisper, gift and boss notes stand on a phone (<see cref="WhisperPlace"/>).</summary>
public class WhisperPlaceTests
{
    static readonly PhoneScreen Large = new(3120, 1440, 512, 145, 0, 0, 0);
    static readonly RectD Chat = new(2512, 182, 605, 141), Buttons = new(2100, 610, 1000, 800);

    [Test]
    public void HangsUnderTheChatLineAboveTheButtons()
    {
        var place = WhisperPlace.Of(Large, 1, 1, Chat, default, default, Buttons);
        Assert.That((place.X, place.AtLeft), Is.EqualTo((3117f, false)));
        Assert.That(place.Scale * NativeWhisperNotify.LetterSize, Is.GreaterThanOrEqualTo(33.99));
        Assert.That(place.Y, Is.GreaterThan(Chat.Y + Chat.H));
        Assert.That(place.Y + place.High, Is.LessThan(Buttons.Y));
        Assert.That(place.High, Is.GreaterThan(2 * NativeWhisperNotify.LeastBalloon * place.Scale), "two notes at least");
        Assert.That(place.X - place.Wide, Is.GreaterThan(Large.Width / 2 + 200), "clear of the character");
        Assert.That(place.LeastScale, Is.EqualTo(place.Scale));
        Assert.That(WhisperPlace.Of(Large, 1, 2, Chat, default, default, Buttons).LeastScale, Is.EqualTo(place.Scale / 2).Within(.001));
    }

    [Test]
    public void GoesUnderTheTickerAndTheEntrance()
    {
        var ticker = new RectD(2512, 339, 605, 141);
        var under = WhisperPlace.Of(Large, 1, 1, Chat, ticker, default, Buttons with { Y = 700 });
        Assert.That(under.Y, Is.GreaterThan(ticker.Y + ticker.H));
        var entrance = new RectD(2800, 330, 300, 110);
        Assert.That(WhisperPlace.Of(Large, 1, 1, Chat, default, entrance, Buttons).Y, Is.GreaterThan(entrance.Y + entrance.H));
        var lower = entrance with { Y = 500 };
        var over = WhisperPlace.Of(Large, 1, 1, Chat, default, lower, Buttons);
        Assert.That((over.Y < lower.Y, over.Y + over.High < lower.Y), Is.EqualTo((true, true)));
    }

    /// <summary>The ticker leaves no room above the buttons: the notes stand beside the chat line, clear of the character.</summary>
    [Test]
    public void StandsBesideTheChatLineWithNoRoomUnderTheTicker()
    {
        var screen = new PhoneScreen(2400, 1080, 405, 145, 0, 0, 0);
        RectD chat = new(1919, 182, 478, 112), ticker = new(1919, 306, 478, 100), buttons = new(1410, 423, 835, 601);
        var place = WhisperPlace.Of(screen, 1, 1.5, chat, ticker, default, buttons);
        Assert.That((place.X < chat.X, place.Y, place.Y + place.High < buttons.Y), Is.EqualTo((true, (float)chat.Y, true)));
        Assert.That((place.X - place.Wide > screen.Width / 2 + 150, place.X - place.Widest > screen.Width / 2 + 70), Is.EqualTo((true, true)), "a high one comes nearer to the character");
        Assert.That(place.Widest, Is.GreaterThan(place.Wide * 1.2));
        var alone = WhisperPlace.Of(screen, 1, 1.5, chat, default, default, buttons);
        Assert.That((alone.X, alone.Y > chat.Y + chat.H, alone.Widest > alone.Wide), Is.EqualTo((2397f, true, true)));
        RectD kills = new(1080, 145, 384, 114);
        var clear = WhisperPlace.Of(screen, 1, 1.5, chat, ticker, default, buttons, kills);
        Assert.That((clear.Y, clear.X - clear.Widest > kills.X + kills.W), Is.EqualTo((place.Y, true)), "narrower, before the kill count");
        var under = WhisperPlace.Of(screen, 1, 1.5, chat, ticker, default, buttons, kills with { W = 600 });
        Assert.That((under.X, under.Y > kills.Y + kills.H), Is.EqualTo((place.X, true)), "or under it");
    }

    /// <summary>The camera's hole at the right side moves the chat line in: there is less room beside it, but none under the ticker.</summary>
    [Test]
    public void StandsBesideTheChatLineWithTheSafeEdgeAtItsSide()
    {
        var screen = new PhoneScreen(2400, 1080, 405, 0, 0, 110, 0);
        RectD chat = new(1808, 182, 478, 112), ticker = new(1808, 306, 478, 100), buttons = new(1445, 423, 835, 601);
        foreach (var kills in new[] { default, new RectD(1008, 145, 384, 114) })
        {
            var place = WhisperPlace.Of(screen, 1, 1, chat, ticker, default, buttons, kills);
            Assert.That((place.X < chat.X, place.Y + place.High < buttons.Y), Is.EqualTo((true, true)), $"{place}");
            Assert.That(place.Wide, Is.GreaterThan(200 * place.Scale));
        }
    }

    /// <summary>A left-handed player's stick is under the chat line, the buttons are at the other side: the notes end above the stick.</summary>
    [Test]
    public void EndsAboveALeftHandedPlayersStick()
    {
        RectD stick = new(2420, 636, 443, 443), far = new(158, 608, 1055, 761), ticker = new(2512, 339, 605, 125);
        var place = WhisperPlace.Of(Large, 1, 1, Chat, default, default, far, default, stick);
        Assert.That((place.X, place.Y + place.High < stick.Y), Is.EqualTo((3117f, true)));
        var under = WhisperPlace.Of(Large, 1, 1, Chat, ticker, default, far, default, stick);
        Assert.That((under.X, under.Y > ticker.Y + ticker.H, under.Y + under.High < stick.Y), Is.EqualTo((3117f, true, true)));
        var small = new PhoneScreen(1280, 720, 210, 145, 0, 0, 0);
        RectD line = new(1030, 120, 248, 62), its = new(1030, 193, 248, 58), rest = new(908, 379, 182, 182);
        var beside = WhisperPlace.Of(small, .7f, 1.5, line, its, default, new(151, 376, 433, 312), default, rest);
        Assert.That(beside.Y + beside.High, Is.LessThan(rest.Y));
    }

    /// <summary>A small phone with a left-handed player's stick high up: too narrow beside the chat line by the usual measure, and no room
    /// under the ticker. The note comes nearer to the middle, but stays off the stick, which it would take the finger from.</summary>
    [Test]
    public void ComesNearerToTheMiddleBeforeItCoversTheStick()
    {
        var screen = new PhoneScreen(1280, 720, 270, 60, 0, 0, 0);
        RectD chat = new(959, 126.7, 318.9, 74.4), ticker = new(959, 209, 318.9, 66), stick = new(946.9, 304.9, 218.2, 218.2);
        var place = WhisperPlace.Of(screen, .7f, 1.5, chat, ticker, default, default, default, stick);
        Assert.That((place.X < chat.X, place.Y + place.High < stick.Y), Is.EqualTo((true, true)), $"{place}");
        Assert.That(place.X - place.Widest, Is.GreaterThan(screen.Width * .5), "on its own side of the character");
        Assert.That(place.Wide, Is.GreaterThan(180 * place.Scale));
        Assert.That(place.X, Is.LessThan(stick.X), "one that is higher than the room ends beside the stick");
        Assert.That(place.Widest, Is.GreaterThan(place.Wide));
    }

    /// <summary>A left-handed player's chat lines come up at that side too: a note beside the chat line ends above them, or as before where that leaves no room for one.</summary>
    [Test]
    public void EndsAboveTheChatsOwnLinesWhereThereIsRoom()
    {
        var screen = new PhoneScreen(2400, 1080, 405, 0, 0, 110, 0);
        RectD chat = new(1808, 182, 478, 112), ticker = new(1808, 306, 478, 100), stick = new(1860, 420, 400, 440), lines = new(1433, 616, 415, 167);
        var free = WhisperPlace.Of(screen, 1, 1.5, chat, ticker, default, default, default, stick);
        var over = WhisperPlace.Of(screen, 1, 1.5, chat, ticker, default, default, default, stick, lines);
        Assert.That((over.X, over.Y, over.Y + over.High < lines.Y, free.Y + free.High > lines.Y), Is.EqualTo((free.X, free.Y, true, true)));
        Assert.That(WhisperPlace.Of(screen, 1, 1.5, chat, ticker, default, default, default, stick, lines with { Y = 200 }).High, Is.EqualTo(free.High));
    }

    /// <summary>A mirrored layout has the chat line at the left: the notes begin where it does.</summary>
    [Test]
    public void FollowsAMirroredChatLineAndStandsAtTheEdgeWithoutOne()
    {
        var left = WhisperPlace.Of(Large, 1, 1, Chat with { X = 150 }, default, default, Buttons with { X = 20 });
        Assert.That((left.X, left.AtLeft), Is.EqualTo((150f, true)));
        Assert.That(left.X + left.Wide, Is.LessThan(Large.Width / 2 - 200));
        foreach (var screen in new[] { Large, new PhoneScreen(2400, 1080, 405, 0, 0, 110, 0), new PhoneScreen(1280, 720, 270, 0, 0, 0, 0) })
        {
            var place = WhisperPlace.Of(screen, .5f, 1, default, default, default, default);
            Assert.That((place.X < screen.Width - screen.Right, place.X - place.Wide > screen.Width / 2, place.Y > 0, place.Y + place.High < screen.Height), Is.EqualTo((true, true, true, true)));
        }
    }

    /// <summary>No room under the chat line nor beside it: they stay under it, with room for one.</summary>
    [Test]
    public void WithNoRoomAnywhereOneNoteStandsUnderTheChatLine()
    {
        RectD buttons = new(300, 340, 2800, 1000), stick = new(300, 200, 2200, 1000);
        var place = WhisperPlace.Of(Large, 1, 1, Chat, default, default, buttons, default, stick);
        Assert.That(place.X, Is.EqualTo(3117f));
        Assert.That(place.Y, Is.GreaterThan(Chat.Y + Chat.H));
        Assert.That(place.High, Is.EqualTo(NativeWhisperNotify.LeastBalloon * place.Scale).Within(.5));
    }
}
