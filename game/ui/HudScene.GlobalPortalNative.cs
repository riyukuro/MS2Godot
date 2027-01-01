using System;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The entrance of a mass event drawn by the engine in place of its movie, and when the movie is shown instead: with the option
/// "Original windows", or when the player's UI packs lack a part. On a phone it is a card at the upper edge, clear of all the player
/// holds.</summary>
public partial class HudScene
{
    MailPictures globalPortalArt;
    MailPictures GlobalPortalArt => globalPortalArt ??= new(Native.GlobalPortalCanvas.Movie, Native.GlobalPortalCanvas.Ask, notice: true);

    MovieDialog NewGlobalPortal()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        var art = GlobalPortalArt.Finish(assets);
        var dialog = new MovieDialog(assets, globalPortal, hudModel, window, native: art == null ? null : NativeGlobalPortal.NewHost(globalPortal));
        if (art == null || globalPortal.Native is not { } part) return dialog;
        dialog.PlacedByOwner = true;
        dialog.View.AddNative(part.Root, () => new Native.GlobalPortalCanvas(part, assets, art, dialog.View.ResolveImage, what =>
        {
            GlobalPortalArt.Refuse(what);
            if (IsInsideTree()) ShowGlobalPortal();
        }));
        return dialog;
    }

    /// <summary>The option was switched, or the pictures are missing: a notice that shows is given to the other form.</summary>
    void ShowGlobalPortal()
    {
        if (globalPortalMovie is not { } m || !IsInstanceValid(m) || globalPortal.IsClosed) return;
        if (GlobalPortalArt.Finish(assets) != null == (globalPortal.PartHost != null)) return;
        globalPortal.KeepNotice();
        globalPortalMovie = m.ReplacedBy(NewGlobalPortal);
        portalSeen = 0;
        FoldTouchMovies();
        MeasureTouchPlacesAgain();
    }

    /// <summary>What the card takes of a phone's screen, empty while there is none.</summary>
    RectD portalBox;
    readonly System.Collections.Generic.List<FitBox> portalTaken = [];
    long portalSeen;

    /// <summary>The notice's motion, and on a phone its size and its place.</summary>
    void TickNativeGlobalPortal()
    {
        if (globalPortal?.Native is not { } part || globalPortalMovie is not { Released: false, View: not null } m)
        {
            LeavePhonePortal();
            return;
        }
        part.Step();
        if (!PhoneHelps)
        {
            LeavePhonePortal();
            if (!part.Phone) return;
            part.Phone = false;
            m.FitTo(null);
            MeasureTouchPlacesAgain();
            return;
        }
        if (!part.Phone)
        {
            part.Phone = true;
            portalSeen = 0;
            HomeTouchMovie(m);      // it was among the parts until now
            MeasureTouchPlacesAgain();
        }
        TakePhoneHelpRoom();
        if (m.Host?.Entity is not AsDisplayObject at) return;
        var box = part.PhoneBox;
        long now = (uint)HashCode.Combine(helpRooms, box, at.x, at.y, PhoneUi.ScreenOf(GetWindow()).Layout) | 1L << 40;
        if (now == portalSeen) return;
        portalSeen = now;
        var metrics = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth);
        float gap = metrics.Gap, scale = metrics.Tap / (float)NativeGlobalPortal.EntryH;
        var area = new FitBox(metrics.SafeLeft + gap, metrics.SafeTop + gap, metrics.SafeRight - metrics.SafeLeft - 2 * gap, metrics.SafeBottom - metrics.SafeTop - 2 * gap);
        portalTaken.Clear();
        foreach (var taken in helpTaken) if (taken != PortalTaken) portalTaken.Add(taken);
        var own = new FitBox(0, 0, (float)box.W, (float)box.H);
        var to = WindowFit.Upper(own, area, portalTaken, gap, scale, scale) ?? WindowFit.Clear(own, area, portalTaken, gap, scale) ?? WindowFit.One(own, own, area, scale);
        portalBox = new RectD(to.X, to.Y, box.W * to.Scale, box.H * to.Scale);
        m.FitTo(new FitPlace(to.Scale, to.X - (float)at.x * to.Scale, to.Y - (float)at.y * to.Scale));
    }

    FitBox PortalTaken => new((float)portalBox.X, (float)portalBox.Y, (float)portalBox.W, (float)portalBox.H);

    void LeavePhonePortal() => (portalBox, portalSeen) = (default, 0);

    /// <summary>What the notice takes, for what stands beside it: the card of a phone, or its place among the parts for fingers.</summary>
    RectD EntranceBeside(Func<TouchHudPart, RectD> beside) => portalBox.W > 0 ? portalBox : beside(TouchHudPart.EventEntrance);
}
