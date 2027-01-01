using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The windows of the weddings as the engine draws them: a window for the mouse, a page for fingers.</summary>
public partial class HudScene
{
    ProgressLook weddingLook;
    ProgressLook WeddingLook() => weddingLook ??= new(WeddingCanvas.Movie, WeddingCanvas.Ask)
    {
        Shown = () => WeddingOpen ? weddingMovie : null, IsNative = () => weddingSide?.Native != null,
        Again = () => { weddingSide.Keep(); weddingMovie = OtherForm(weddingMovie, NewWeddingView); },
    };

    MovieDialog NewWeddingView()
    {
        var c = weddingSide;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(WeddingLook(), c, PhoneWeddingWindow.LayoutWidth,
            () => { var h = new WeddingWindowHost(c); return (h, (art, image, missing) => new WeddingCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneWeddingWindow(kit); return (new PhoneWeddingHost(c, page), page); });
    }

    ProgressLook weddingHistoryLook;
    ProgressLook WeddingHistoryLook() => weddingHistoryLook ??= new(WeddingHistoryCanvas.Movie, WeddingHistoryCanvas.Ask)
    {
        Shown = () => weddingAffinitySide is { IsClosed: false } ? weddingAffinityMovie : null, IsNative = () => weddingAffinitySide?.Native != null,
        Again = () => { weddingAffinitySide.Keep(); weddingAffinityMovie = OtherForm(weddingAffinityMovie, NewWeddingHistoryView); },
    };

    MovieDialog NewWeddingHistoryView()
    {
        var c = weddingAffinitySide;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(WeddingHistoryLook(), c, PhoneWeddingHistoryWindow.LayoutWidth,
            () => { var h = new WeddingHistoryWindowHost(c); return (h, (art, image, missing) => new WeddingHistoryCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneWeddingHistoryWindow(kit); return (new PhoneWeddingHistoryHost(c, page), page); });
    }

    ProgressLook weddingHallListLook;
    ProgressLook WeddingHallListLook() => weddingHallListLook ??= new(WeddingHallListCanvas.Movie, WeddingHallListCanvas.Ask)
    {
        Shown = () => WeddingHallListOpen ? weddingHallListMovie : null, IsNative = () => weddingHallList?.Native != null,
        Again = () => { weddingHallList.Keep(); weddingHallListMovie = OtherForm(weddingHallListMovie, NewWeddingHallListView); },
    };
    MovieDialog NewWeddingHallListView()
    {
        var c = weddingHallList; c.Native = null; _ = ProgressLooks;
        return NewProgressView(WeddingHallListLook(), c, PhoneWeddingHallListWindow.LayoutWidth,
            () => { var h = new WeddingHallListWindowHost(c); return (h, (art, image, missing) => new WeddingHallListCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneWeddingHallListWindow(kit); return (new PhoneWeddingHallListHost(c, page), page); });
    }

    /// <summary>A window an npc's talk opens, which the talk makes room for where there is none beside it.</summary>
    static void BesideTalk(WindowView view) => view.CoversTalk = over => World.NpcTalk.Current?.StandOver(view, over);

    ProgressLook weddingGuestLook;
    ProgressLook WeddingGuestLook() => weddingGuestLook ??= new(WeddingGuestCanvas.Movie, WeddingGuestCanvas.Ask)
    {
        Shown = () => WeddingGuestOpen ? weddingGuestMovie : null, IsNative = () => weddingGuest?.Native != null,
        Again = () => { weddingGuest.Keep(); weddingGuestMovie = OtherForm(weddingGuestMovie, NewWeddingGuestView); },
    };
    MovieDialog NewWeddingGuestView()
    {
        var c = weddingGuest; c.Native = null; _ = ProgressLooks;
        return NewProgressView(WeddingGuestLook(), c, PhoneWeddingGuestWindow.LayoutWidth,
            () => { var h = new WeddingGuestWindowHost(c); BesideTalk(h.Window.View); return (h, (art, image, missing) => new WeddingGuestCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneWeddingGuestWindow(kit); return (new PhoneWeddingGuestHost(c, page), page); });
    }

    ProgressLook weddingInvitationLook;
    ProgressLook WeddingInvitationLook() => weddingInvitationLook ??= new(WeddingInvitationCanvas.Movie, WeddingInvitationCanvas.Ask)
    {
        Shown = () => WeddingInvitationOpen ? weddingInvitationMovie : null, IsNative = () => weddingInvitation?.Native != null,
        Again = () => { weddingInvitation.Keep(); weddingInvitationMovie = OtherForm(weddingInvitationMovie, NewWeddingInvitationView); },
    };
    MovieDialog NewWeddingInvitationView()
    {
        var c = weddingInvitation; c.Native = null; _ = ProgressLooks;
        return NewProgressView(WeddingInvitationLook(), c, PhoneWeddingInvitationWindow.LayoutWidth,
            () => { var h = new WeddingInvitationWindowHost(c); BesideTalk(h.Window.View); return (h, (art, image, missing) => new WeddingInvitationCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneWeddingInvitationWindow(kit); return (new PhoneWeddingInvitationHost(c, page), page); });
    }

    ProgressLook weddingBookingLook;
    ProgressLook WeddingBookingLook() => weddingBookingLook ??= new(WeddingBookingCanvas.Movie, WeddingBookingCanvas.Ask)
    {
        Shown = () => WeddingResvOpen ? weddingResvMovie : null, IsNative = () => weddingResv?.Native != null,
        Again = () => { weddingResv.Keep(); weddingResvMovie = OtherForm(weddingResvMovie, NewWeddingBookingView); },
    };
    MovieDialog NewWeddingBookingView()
    {
        var c = weddingResv; c.Native = null; _ = ProgressLooks;
        var view = NewProgressView(WeddingBookingLook(), c, PhoneWeddingBookingWindow.LayoutWidth,
            () => { var h = new WeddingBookingWindowHost(c); BesideTalk(h.Window.View); return (h, (art, image, missing) => new WeddingBookingCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneWeddingBookingWindow(kit); return (new PhoneWeddingBookingHost(c, page), page); });
        if (c.Native == null) view.AddChild(MovieVideo.ForOwnVideo(view, assets.Packs));     // the hall page's movie (weddingpackage.xml videoPath)
        return view;
    }
}
