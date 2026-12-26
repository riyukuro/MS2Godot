using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the revival dialog (<see cref="Native.RevivalCanvas"/>, on a touch screen
/// <see cref="Native.PhoneRevivalCanvas"/>) and of the countdown of a field that revives by itself
/// (<see cref="Native.AutoReviveCanvas"/>), and when the movie shows instead, as the guild window's.</summary>
public partial class HudScene
{
    readonly MailPictures revivalArt = new(Native.RevivalCanvas.Movie, Native.RevivalCanvas.Ask);
    readonly MailPictures autoReviveArt = new(Native.AutoReviveCanvas.Movie, Native.AutoReviveCanvas.Ask);
    bool revivalPhoneBroken;
    bool RevivalPhoneChosen => !revivalPhoneBroken && PhoneUi.Chosen(GetWindow());

    void PrepareRevivalArt()
    {
        if (!RevivalPhoneChosen) revivalArt.Prepare(assets);
        autoReviveArt.Prepare(assets);
    }

    MovieDialog NewRevivalView(RevivalDialogController c)
    {
        c.Native = null;
        if (NewPhoneRevivalView(c) is { } phone) return phone;
        var art = revivalArt.Finish(assets);
        var native = art == null ? null : new RevivalWindowHost(c);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: native);
        if (m.View != null && native != null)
            m.View.ShowNative(new Native.RevivalCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                revivalArt.Refuse(what);
                if (revivalMovie == m && IsInsideTree()) ReplaceRevival();
            }));
        return m;
    }

    MovieDialog NewPhoneRevivalView(RevivalDialogController c)
    {
        if (!RevivalPhoneChosen || PhoneUi.For(assets, GetWindow(), PhoneRevivalWindow.LayoutWidth) is not { } set) return null;
        var host = new PhoneRevivalHost(c, new PhoneRevivalWindow(set.Kit()));
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: host);
        m.View?.ShowNative(new Native.PhoneRevivalCanvas(host, assets, set, m.View.ResolveImage, what =>
        {
            GD.PushWarning($"revival: the desktop's window opens, the phone's lacks a picture ({what})");
            revivalPhoneBroken = true;
            if (revivalMovie == m && IsInsideTree()) ReplaceRevival();
        }));
        phoneRevivalRoom = default;
        PlacePhoneRevival(host.Window);
        return m;
    }

    MovieDialog NewAutoReviveView(AutoReviveCountDownController c)
    {
        c.Native = null;
        var art = autoReviveArt.Finish(assets);
        var native = art == null ? null : new AutoReviveHost(c);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: native);
        if (m.View != null && native != null)
            m.View.ShowNative(new Native.AutoReviveCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                autoReviveArt.Refuse(what);
                if (autoReviveMovie == m && IsInsideTree()) ReplaceAutoRevive();
            }));
        return m;
    }

    /// <summary>The revival card for fingers while it is open.</summary>
    PhoneRevivalWindow PhoneRevival =>
        RevivalOpen && IsInstanceValid(revivalMovie) && revivalMovie.View?.Native is Native.PhoneRevivalCanvas c ? c.Window : null;

    Rect2 PhoneRevivalBox => PhoneRevival is { Card.Hidden: false } card ? Of(card.Card.Box) : default;

    /// <summary>Another screen: laid out for it.</summary>
    void RelayoutPhoneRevival()
    {
        if (PhoneRevival != null) ReplaceRevival();
    }

    /// <summary>The open dialog and the running countdown in the form that is chosen now.</summary>
    void ShowRevivalWindows()
    {
        if (RevivalOpen && revivalMovie != null && (RevivalPhoneChosen || revivalArt.Finish(assets) != null) != (revival.Native != null)) ReplaceRevival();
        if (autoRevive is { IsClosed: false } && autoReviveMovie != null && autoReviveArt.Finish(assets) != null != (autoRevive.Native != null)) ReplaceAutoRevive();
    }

    void ReplaceRevival() => revivalMovie = revivalMovie.ReplacedBy(() => NewRevivalView(revival));
    void ReplaceAutoRevive() => autoReviveMovie = autoReviveMovie.ReplacedBy(() => NewAutoReviveView(autoRevive));

    // ---- where the phone's card stands

    PhoneRect phoneRevivalRoom;
    readonly List<PhoneRect> phoneRevivalTaken = new(), phoneRevivalNow = new();

    /// <summary>Per frame: beside the boss's bar, the own bars, the minimap and the menu's button, and over the quests where nothing
    /// else is free. The stick and the skills need no room: a dead player has no use for them.</summary>
    void PlacePhoneRevival(PhoneRevivalWindow w)
    {
        var m = w.M;
        var now = phoneRevivalNow;
        now.Clear();
        int needed = 0;
        if (touchPlaced)
        {
            Take(TouchPlaceBox(TouchHudPart.BossBar));
            Take(TouchPlaceBox(TouchHudPart.StatBar));
            Take(touchMenuBox);
            needed = now.Count;
            foreach (var part in BesideNotices) Take(TouchPlaceBox(part));
        }
        int top = System.Math.Max(m.SafeTop, Mathf.CeilToInt(Mathf.Max(FirstRunScaleBanner.Bottom, UpdateNoticeBanner.Bottom))) + m.Gap;
        var room = new PhoneRect(m.SafeLeft + m.Gap, top, m.SafeRight - m.SafeLeft - 2 * m.Gap, m.SafeBottom - m.Gap - top);
        if (room == phoneRevivalRoom && Same(now, phoneRevivalTaken)) return;
        phoneRevivalRoom = room;
        phoneRevivalTaken.Clear();
        phoneRevivalTaken.AddRange(now);
        w.Place(room, phoneRevivalTaken, needed);

        void Take(Rect2 box) { if (box.Size.X > 0f && box.Size.Y > 0f) now.Add(Whole(box)); }
    }
}
