using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>
/// Port extension, not in the client: the small npc talk of a field quest on a phone. It comes by itself while the player goes on, so it
/// is no window in the middle of a darkened screen: it stands at the upper edge, clear of the stick, the buttons, the buffs and the other
/// parts of the display, with buttons a finger hits. The notice lines go under it.
/// </summary>
public partial class HudScene
{
    readonly PhoneHelp smallTalk = new();
    ((int, int, int, int, int), int) smallTalkScreen;
    int smallTalkRoom;
    readonly List<FitBox> smallTalkOver = [];
    bool smallTalkCovers;       // it lies over the quest strip, which is away meanwhile

    /// <summary>The height of its words in the window's units.</summary>
    const float SmallTalkLetter = 16f;

    /// <summary>Where the small talk lies on a phone's screen, empty while there is none.</summary>
    Rect2 SmallTalkBox => smallTalk.Movie == null ? default : new Rect2(smallTalk.At.X, smallTalk.At.Y, smallTalk.At.W, smallTalk.At.H);

    /// <summary>Per frame, after the lists of keys (<see cref="TickPhoneHelps"/>). Nothing is asked while no small talk is open.</summary>
    void TickPhoneTalk()
    {
        if (questPostBoxMovie?.QuestPost is { } post) post.Window.Fingers = PhoneHelps;
        var open = World.NpcTalk.Current?.PopupDialogShown;
        if (open?.SmallTalk is not { Entity: not null } host)
        {
            ForgetHelp(smallTalk);
            CoverQuests(false);
            return;
        }
        if (!PhoneHelps)
        {
            if (smallTalk.Movie == null) return;
            host.SetFingers(false);
            if (smallTalk.Movie == open) { open.PlacedByOwner = false; open.FitTo(null); }
            ForgetHelp(smallTalk);
            CoverQuests(false);
            return;
        }
        host.SetFingers(true);
        var (x, y, w, h) = host.RestBox;
        var own = new FitBox((float)x, (float)y, (float)w, (float)h);
        var screen = (PhoneUi.ScreenOf(GetWindow()).Layout, Settings.TextSize);
        TakePhoneHelpRoom();
        if (smallTalkRoom == helpRooms && smallTalk.Movie == open && smallTalk.Own == own && screen == smallTalkScreen) return;
        (smallTalk.Movie, smallTalk.Own, smallTalkScreen, smallTalkRoom) = (open, own, screen, helpRooms);
        var m = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth);
        float gap = m.Gap, least = m.Tap / (float)(PopupTalkWindow.ButtonHeight * PopupTalkWindow.FingerSize), scale = Mathf.Max(m.Least * Settings.TextSize / 100f / SmallTalkLetter, least);
        var area = new FitBox(m.SafeLeft + gap, m.SafeTop + gap, m.SafeRight - m.SafeLeft - 2 * gap, m.SafeBottom - m.SafeTop - 2 * gap);
        var beside = WindowFit.Upper(own, area, helpTaken, gap, scale, least);
        var over = beside == null ? OverTheQuests() : null;
        CoverQuests(over != null);
        var at = beside ?? over ?? WindowFit.Clear(own, area, helpTaken, gap, scale) ?? WindowFit.One(own, own, area, scale);
        open.PlacedByOwner = true;
        open.FitTo(at);
        smallTalk.At = at.Of(own);

        // On a small phone with large words nothing is left beside the quest strip: rather over that than with buttons a finger misses.
        FitPlace? OverTheQuests()
        {
            var strip = TouchPlaceBox(TouchHudPart.QuestStrip);
            smallTalkOver.Clear();
            foreach (var box in helpTaken) if (box != new FitBox(strip.Position.X, strip.Position.Y, strip.Size.X, strip.Size.Y)) smallTalkOver.Add(box);
            return WindowFit.Upper(own, area, smallTalkOver, gap, scale, least);
        }
    }

    void CoverQuests(bool covers)
    {
        if (smallTalkCovers == covers) return;
        smallTalkCovers = covers;
        FoldTouchMovies();
    }
}
