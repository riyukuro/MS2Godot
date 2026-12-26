using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>Port extension, not in the client: the notice lines (uisystemtext) in a size a phone can show
/// (<see cref="PhoneNotices"/>). Tablets and the desktop keep the client's.</summary>
public partial class HudScene
{
    readonly PhoneNotices phoneNotices = new();

    /// <summary>What hangs or stands beside the lines at the screen's upper edge; a mirrored layout has it on the other side.</summary>
    static readonly TouchHudPart[] BesideNotices =
        [TouchHudPart.QuestStrip, TouchHudPart.Party, TouchHudPart.Quests, TouchHudPart.ChatLine, TouchHudPart.Navigator, TouchHudPart.Minimap];

    /// <summary>Per frame, between the movie's frame and its drawing: a text the movie hands on in that frame is never drawn unfitted.
    /// Nothing is set while nothing changed, and nothing asked while no line shows.</summary>
    void TickPhoneNotices()
    {
        if (systemText is not { Released: false } m || SystemText.Native != null || m.Host?.Entity is not AsContainer entity) return;
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            if (m.Fitted == null) return;
            phoneNotices.Restore();
            m.FitTo(null);
            return;
        }
        if (phoneNotices.Idle(entity)) return;
        m.FitTo(phoneNotices.Place(entity, NoticeRoomNow(m, out _)));
    }

    /// <summary>The same for the lines the engine draws, after their step and before they are drawn.</summary>
    void TickNativeNotices()
    {
        if (systemText is not { Released: false } m || SystemText.Native is not { } part || m.Host?.Entity is not AsDisplayObject at) return;
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            part.PhoneRoom = null;
            m.FitTo(null);
            return;
        }
        if (!NativePhoneNotices.Showing(part)) return;
        var room = NoticeRoomNow(m, out _);
        part.PhoneRoom = room;
        m.FitTo(NativePhoneNotices.Place(room, at.x, at.y));
    }

    /// <summary>A notice line stands on a phone's screen.</summary>
    bool PhoneNoticeUp => SystemText?.Native is { } part ? part.PhoneRoom != null && NativePhoneNotices.Showing(part) : phoneNotices.Showing;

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
        var room = NoticeRoomNow(m, out float over).Announcement(screen, Settings.TextSize / 100.0, m.PcPlace.Scale, over);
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
        var place = TickerPlace.Of(PhoneUi.ScreenOf(GetWindow()), m.PcPlace.Scale, TickerBeside(TouchHudPart.ChatLine), TickerBeside(TouchHudPart.EventEntrance), TickerBeside(TouchHudPart.Buttons));
        part.Reach = place.Reach;
        m.FitTo(new FitPlace(place.Scale, place.X - (float)at.x * place.Scale, place.Y - (float)at.y * place.Scale));
    }

    RectD TickerBeside(TouchHudPart part)
    {
        if (!touchPlaced || PhoneWindows.Covers) return default;
        var b = TouchPlaceBox(part);
        return new(b.Position.X, b.Position.Y, b.Size.X, b.Size.Y);
    }

    /// <summary>The lowest pixel of the announcement on a phone, 0 without one: the lines stand under it.</summary>
    float AnnouncementFoot => TopLayer?.Native is { Frame: >= 0, PhoneRoom: { } room } part ? room.Top + (float)part.High * room.Scale : 0f;

    NoticeRoom NoticeRoomNow(MovieDialog m, out float over)
    {
        var screen = PhoneUi.ScreenOf(GetWindow());
        float left = screen.Left, right = screen.Width - screen.Right;
        over = Mathf.Max(FirstRunScaleBanner.Bottom, UpdateNoticeBanner.Bottom);
        float floor = screen.Height - TouchDisplay.Keyboard(GetViewport());
        if (touchPlaced && !PhoneWindows.Covers)    // a phone's window hides them all
        {
            foreach (var part in BesideNotices)
            {
                var box = TouchPlaceBox(part);
                if (box.Size.X <= 0f) continue;
                if (box.GetCenter().X < screen.Width * .5f) left = Mathf.Max(left, box.End.X);
                else right = Mathf.Min(right, box.Position.X);
            }
            if (PhoneHouseBox is { Size.X: > 0f } house) over = Mathf.Max(over, house.End.Y);
            if (TouchPlaceBox(TouchHudPart.BossBar) is { Size.X: > 0f } bar) over = Mathf.Max(over, bar.End.Y);
            if (TouchPlaceBox(TouchHudPart.Buttons) is { Size.X: > 0f } buttons) floor = Mathf.Min(floor, buttons.Position.Y);
        }
        return NoticeRoom.Of(screen, Settings.TextSize / 100.0, m.PcPlace.Scale, m == topLayer ? over : Mathf.Max(over, AnnouncementFoot), floor, left, right);
    }
}
