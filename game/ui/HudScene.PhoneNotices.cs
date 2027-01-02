using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>Port extension, not in the client: the notice lines (uisystemtext) in a size a phone can show
/// (<see cref="PhoneNotices"/>). Tablets and the desktop keep the client's.</summary>
public partial class HudScene
{
    readonly PhoneNotices phoneNotices = new();

    static uint WarningHoldNow => PhoneWindows.Form == WindowForm.Phone ? SystemTextController.PhoneWarningHoldMs : SystemTextController.WarningHoldMs;

    /// <summary>What hangs or stands beside the lines at the screen's upper edge; a mirrored layout has it on the other side.</summary>
    static readonly TouchHudPart[] BesideNotices =
        [TouchHudPart.QuestStrip, TouchHudPart.Party, TouchHudPart.Quests, TouchHudPart.ChatLine, TouchHudPart.Navigator, TouchHudPart.Minimap];

    /// <summary>Per frame, between the movie's frame and its drawing: a text the movie hands on in that frame is never drawn unfitted.
    /// Nothing is set while nothing changed, and nothing asked while no line shows.</summary>
    void TickPhoneNotices()
    {
        if (systemText is not { Released: false } m || SystemText.Native != null || m.Host?.Entity is not AsContainer entity) return;
        SystemText.WarningHold = WarningHoldNow;
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            if (m.Fitted == null) return;
            phoneNotices.Restore();
            m.FitTo(null);
            return;
        }
        if (phoneNotices.Idle(entity)) return;
        m.FitTo(phoneNotices.Place(entity, NoticeRoomNow(m, LineTop, out _)));
    }

    /// <summary>The same for the lines the engine draws, after their step and before they are drawn.</summary>
    void TickNativeNotices()
    {
        if (systemText is not { Released: false } m || SystemText.Native is not { } part || m.Host?.Entity is not AsDisplayObject at) return;
        SystemText.WarningHold = WarningHoldNow;
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            part.PhoneRoom = null;
            m.FitTo(null);
            return;
        }
        if (!NativePhoneNotices.Showing(part)) return;
        var room = NoticeRoomNow(m, LineTop, out _);
        part.PhoneRoom = room;
        m.FitTo(NativePhoneNotices.Place(room, at.x, at.y));
    }

    /// <summary>A notice line, the announcement or a whisper, gift or boss note stands on a phone's screen.</summary>
    bool PhoneNoticeUp => TopLayer?.Native is { Frame: >= 0, PhoneRoom: not null } || whisperNotify?.Native is { PhoneRoom: not null, Rows.Count: > 0 }
        || (SystemText?.Native is { } part ? part.PhoneRoom != null && NativePhoneNotices.Showing(part) : phoneNotices.Showing);

    /// <summary>The announcement over all windows, the same way.</summary>
    void TickNativeAnnouncement()
    {
        if (topLayer is not { Released: false } m || TopLayer?.Native is not { Frame: >= 0 } part || m.Host?.Entity is not AsDisplayObject at) return;
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            part.PhoneRoom = null;
            m.FitTo(null);
            return;
        }
        var screen = PhoneUi.ScreenOf(GetWindow());
        var room = NoticeRoomNow(m, PhoneTopsAbove(PhoneTop.Notices), out float over).Announcement(screen, Settings.TextSize / 100.0, m.PcPlace.Scale, over);
        part.PhoneRoom = room;
        m.FitTo(NoticeFit.AnnouncementPlace(room, at.x, at.y));
    }

    /// <summary>The ticker: on a phone it stands under the chat line and is as wide, on the same side, above the buttons.</summary>
    void TickNativeTicker()
    {
        if (communityPopup is not { Released: false } m || CommunityPopup?.Native is not { } part || m.Host?.Entity is not AsDisplayObject at) return;
        part.Step();
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            part.Reach = 0;
            m.FitTo(null);
            return;
        }
        var place = TickerPlaceOn(m);
        part.Reach = place.Reach;
        var panel = NativeCommunityPopup.Panel;
        double more = (place.Reach - panel.H) / 2;
        tickerBox = new(place.X, place.Y - more * place.Scale, panel.W * place.Scale, place.Reach * place.Scale);
        m.FitTo(new FitPlace(place.Scale, place.X - (float)at.x * place.Scale, place.Y - (float)at.y * place.Scale));
    }

    /// <summary>Where a line of one row stands on a phone: the ticker's place, which the server's lines share.</summary>
    TickerPlace TickerPlaceOn(MovieDialog m) => TickerPlace.Of(PhoneUi.ScreenOf(GetWindow()), m.PcPlace.Scale, TickerBeside(TouchHudPart.ChatLine), EntranceBeside(TickerBeside),
        TickerBeside(TouchHudPart.Buttons), TickerBeside(TouchHudPart.Minimap), CornerSigns, TouchBossAway ? default : TickerBeside(TouchHudPart.BossBar));

    /// <summary>The corner the notes hang in: the chat line's box, or the small map's with the cards beside it where no chat line is shown.</summary>
    RectD NotesCorner => TickerBeside(TouchHudPart.ChatLine) is { W: > 0 } chat ? chat : TickerPlace.Corner(TickerBeside(TouchHudPart.Minimap), CornerSigns);

    /// <summary>What stands beside the small map: the menu's cards while it shows them, and the events' tiles.</summary>
    RectD CornerSigns => PhoneWindows.Covers ? default : TickerPlace.Corner(TickerBeside(TouchHudPart.Navigator), eventTilesBox);

    /// <summary>What a finger hits of the ticker on a phone, in pixels.</summary>
    RectD tickerBox;
    /// <summary>What the notes below were placed for, and how small they are to fit.</summary>
    (WhisperPlace Place, NativeWhisperNotify.Row Newest, int Version, float Scale) notesPlaced;

    /// <summary>The whisper, gift and boss notes: on a phone they hang under the chat line and the ticker, above the buttons. A note that
    /// is higher than that alone is drawn smaller, down to the smallest letters of a phone.</summary>
    void TickNativeWhisperNotes()
    {
        if (whisperNotifyMovie is not { Released: false } m || whisperNotify?.Native is not { } part) return;
        part.Step();
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            part.PhoneRoom = null;
            m.FitTo(null);
            notesPlaced = default;
            return;
        }
        if (part.Rows.Count == 0 || m.Host?.Entity is not AsDisplayObject at) return;
        var place = WhisperPlace.Of(PhoneUi.ScreenOf(GetWindow()), m.PcPlace.Scale, Settings.TextSize / 100.0, NotesCorner,
            TickerBoxNow.Union(ServerLinesBox), EntranceBeside(TickerBeside), TickerBeside(TouchHudPart.Buttons),
            TickerBeside(TouchHudPart.KillCount), TickerBeside(TouchHudPart.Stick), TickerBeside(TouchHudPart.ChatText));
        var newest = part.Rows[^1];
        if (notesPlaced.Place != place || notesPlaced.Newest != newest || notesPlaced.Version != newest.Version)
        {
            float scale = place.Scale, wide = place.Wide;
            while (true)
            {
                part.PhoneRoom = (wide / scale, place.High / scale, place.AtLeft);
                if (newest.Height * scale <= place.High) break;
                if (wide < place.Widest) wide = place.Widest;       // first wider, then smaller
                else if (scale > place.LeastScale) scale = Mathf.Max(place.LeastScale, scale * .9f);
                else break;
            }
            notesPlaced = (place, newest, newest.Version, scale);
        }
        m.FitTo(new FitPlace(notesPlaced.Scale, place.X - (float)at.x * notesPlaced.Scale, place.Y - (float)at.y * notesPlaced.Scale));
    }

    /// <summary>What the notes take on a phone, in pixels; empty without one.</summary>
    RectD WhisperNotesBox
    {
        get
        {
            if (PhoneWindows.Form != WindowForm.Phone || whisperNotify?.Native is not { Rows.Count: > 0, PhoneRoom: not null } part) return default;
            var taken = part.Taken;
            var (place, scale) = (notesPlaced.Place, notesPlaced.Scale);
            return new(place.X + taken.X * scale, place.Y, taken.W * scale, taken.H * scale);
        }
    }

    Rect2 rewardToastBox;       // where a reward toast stands on a phone

    /// <summary>The reward toasts drawn by the engine: a frame of theirs, and on a phone their place over the health globe.</summary>
    void TickNativeRewards()
    {
        rewardToastBox = default;
        if (rewardNotify?.Native is not { } part) return;
        part.Step();
        if (rewardNotifyMovie is not { Released: false } m) return;
        if (PhoneWindows.Form != WindowForm.Phone) { part.Reach = 0; m.FitTo(null); return; }
        if (part.Shown == null || m.Host?.Entity is not AsDisplayObject at) return;
        ReadOnlySpan<RectD> below = [TickerBeside(TouchHudPart.StatBar), TickerBeside(TouchHudPart.CastBar), TickerBeside(TouchHudPart.Buffs), TickerBeside(TouchHudPart.Debuffs), TickerBeside(TouchHudPart.MenuIcons), TickerBeside(TouchHudPart.MenuRow),
            HighlightRow(), smartPushBox];
        var place = RewardPlace.Of(PhoneUi.ScreenOf(GetWindow()), m.PcPlace.Scale, Settings.TextSize / 100.0, part.TitleWidth, TickerBeside(TouchHudPart.Stick), TickerBeside(TouchHudPart.Buttons), below, part.HasButton, TickerBeside(TouchHudPart.QuestStrip));
        part.Reach = place.Reach;
        var field = NativeRewardNotify.Bounds;
        float wide = (float)Mathf.Max(part.TitleWidth, RewardPlace.Band) * place.Scale;
        rewardToastBox = new(place.X + ((float)field.W * place.Scale - wide) / 2, place.Y, wide, (float)field.H * place.Scale);
        m.FitTo(new FitPlace(place.Scale, place.X - (float)at.x * place.Scale, place.Y - (float)at.y * place.Scale));
    }

    /// <summary>The notice buttons over the health globe, in pixels; none while there are none: a toast stands above them.</summary>
    /// <param name="under">Also while a phone's window lies over them, as <see cref="HudBeside"/>.</param>
    RectD HighlightRow(bool under = false)
    {
        if (!touchPlaced || PhoneWindows.Covers && !under || highlightMenu?.Native is not HighlightBarHost { Bar: { Count: > 0 } row }) return default;
        if (highlightMenuMovie is not { Released: false, Visible: true, View: { } view } m || m.Host?.Entity is not AsDisplayObject at) return default;
        var (panel, toScreen) = (row.Panel, view.GetGlobalTransformWithCanvas());
        var (x, y) = at.LocalToGlobal(panel.X, panel.Y);
        var (right, foot) = at.LocalToGlobal(panel.X + panel.W, panel.Y + panel.H);
        Vector2 from = toScreen * new Vector2((float)x, (float)y), to = toScreen * new Vector2((float)right, (float)foot);
        return new(from.X, from.Y, to.X - from.X, to.Y - from.Y);
    }

    /// <summary>The box of a part for a notice, which comes in front of a phone's window: under one there is nothing to keep off.</summary>
    RectD TickerBeside(TouchHudPart part) => PhoneWindows.Covers ? default : HudBeside(part);

    /// <summary>The box of a part for what stands among the parts itself: under a window all of them stay where they are.</summary>
    RectD HudBeside(TouchHudPart part)
    {
        if (!touchPlaced) return default;
        var b = TouchPlaceBox(part);
        return new(b.Position.X, b.Position.Y, b.Size.X, b.Size.Y);
    }

    /// <summary>The lowest pixel of the announcement on a phone, 0 without one.</summary>
    float AnnouncementFoot => TopLayer?.Native is { Frame: >= 0, PhoneRoom: { } room } part ? room.Top + (float)part.High * room.Scale : 0f;

    /// <summary>What the lines stand under: the title and the timers, and the announcement, which itself stands under those.</summary>
    float LineTop => Mathf.Max(PhoneTopsAbove(PhoneTop.Notices), AnnouncementFoot);

    /// <summary>How far the parts at both sides of the upper edge leave the middle free.</summary>
    void BesideMiddle(float middle, ref float left, ref float right)
    {
        foreach (var part in BesideNotices)
        {
            var box = TouchPlaceBox(part);
            if (box.Size.X <= 0f) continue;
            if (box.GetCenter().X < middle) left = Mathf.Max(left, box.End.X);
            else right = Mathf.Min(right, box.Position.X);
        }
    }

    NoticeRoom NoticeRoomNow(MovieDialog m, float above, out float over) => NoticeRoomNow(m, Settings.TextSize / 100.0, above, out over);

    /// <param name="above">The lowest pixel of the scene's own parts at the middle of the upper edge that stand above this one.</param>
    /// <param name="over">The lowest pixel of all that is above it.</param>
    NoticeRoom NoticeRoomNow(MovieDialog m, double textScale, float above, out float over)
    {
        var screen = PhoneUi.ScreenOf(GetWindow());
        (float left, float right, over, float floor) = FreeAbove(screen, above);
        return NoticeRoom.Of(screen, textScale, m.PcPlace.Scale, over, floor, left, right);
    }

    /// <summary>What of a phone's screen is free for what comes in over the game: the edges of what stands beside it, the lowest pixel
    /// of what hangs from the upper edge, the highest of what stands below.</summary>
    /// <param name="over">The lowest pixel of what the scene itself has at the middle of the upper edge.</param>
    (float Left, float Right, float Over, float Floor) FreeAbove(PhoneScreen screen, float over)
    {
        float left = screen.Left, right = screen.Width - screen.Right, floor = screen.Height - TouchDisplay.Keyboard(GetViewport());
        over = Mathf.Max(over, Mathf.Max(FirstRunScaleBanner.Bottom, UpdateNoticeBanner.Bottom));
        if (touchPlaced && !PhoneWindows.Covers)    // a phone's window hides them all
        {
            BesideMiddle(screen.Width * .5f, ref left, ref right);
            over = Mathf.Max(over, PhoneCardsFoot);
            if (PhoneFurnitureBox is { Size.X: > 0f } strip) floor = Mathf.Min(floor, strip.Position.Y);
            if (SmallTalkBox is { Size.X: > 0f } talk) over = Mathf.Max(over, talk.End.Y);
            over = Mathf.Max(over, SideTalkFoot);
            if (TouchPlaceBox(TouchHudPart.BossBar) is { Size.X: > 0f } bar) over = Mathf.Max(over, bar.End.Y);
            over = Mathf.Max(over, fightBarsFoot);
            if (TouchPlaceBox(TouchHudPart.Buttons) is { Size.X: > 0f } buttons) floor = Mathf.Min(floor, buttons.Position.Y);
        }
        return (left, right, over, floor);
    }
}
