using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The native drawing of the lines and notices over the field in place of their whole movies, and when the movies are shown
/// instead: with the option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    Native.NativeWindowArt systemTextArt;
    Task<Native.NativeWindowArt> systemTextArtStarted;
    bool systemTextArtBroken;

    /// <summary>The pictures are flattened on a worker while the rest of the display is made: the field's name comes up with it.</summary>
    void PrepareSystemTextArt()
    {
        if (Settings.OriginalInventory || assets == null || systemTextArtBroken || systemTextArt != null) return;
        systemTextArtStarted ??= Native.NativeWindowArt.StartPart(assets, Native.SystemTextCanvas.Movie, Native.SystemTextCanvas.Ask);
    }

    Native.NativeWindowArt SystemTextArt() =>
        PartArt(ref systemTextArt, ref systemTextArtStarted, ref systemTextArtBroken, Native.SystemTextCanvas.Movie, Native.SystemTextCanvas.Ask, "system lines");

    /// <summary>The dialog of the system lines: without a movie, or the movie.</summary>
    MovieDialog NewSystemText()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        var model = NewModel(hudModel);         // $MyPCName reads the local player
        if (SystemTextArt() == null)
        {
            var movie = new MovieDialog(assets, SystemText, model, window) { PlacedByOwner = true };
            movie.View.Ticked = TickPhoneNotices;
            return movie;
        }
        var dialog = new MovieDialog(assets, SystemText, model, window, native: NativeSystemText.NewHost(SystemText)) { PlacedByOwner = true };
        if (SystemText.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.SystemTextCanvas(part, assets, systemTextArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref systemTextArt, ref systemTextArtBroken, "system lines", what);
            if (IsInsideTree()) ShowSystemText();
        }));
        return dialog;
    }

    /// <summary>Gives the system lines to the canvas or back to the movie, by the option.</summary>
    void ShowSystemText()
    {
        if (systemText == null || !IsInstanceValid(systemText)) return;
        if (SystemTextArt() != null == (SystemText.PartHost != null)) return;
        SystemText.KeepLines();
        systemText = systemText.ReplacedBy(NewSystemText);
    }

    Native.NativeWindowArt topLayerArt;
    Task<Native.NativeWindowArt> topLayerArtStarted;
    bool topLayerArtBroken;

    /// <summary>The pictures of the notices that come with a message, once the field stands.</summary>
    void PrepareNoticeArts()
    {
        if (Settings.OriginalInventory || assets == null) return;
        if (topLayerArt == null && topLayerArtStarted == null && !topLayerArtBroken)
            topLayerArtStarted = Native.NativeWindowArt.StartNotice(assets, Native.TopLayerNotifyCanvas.Movie, Native.TopLayerNotifyCanvas.Ask);
        if (communityPopupArt == null && communityPopupArtStarted == null && !communityPopupArtBroken)
            communityPopupArtStarted = Native.NativeWindowArt.StartNotice(assets, Native.CommunityPopupCanvas.Movie, Native.CommunityPopupCanvas.Ask);
        if (whisperNotifyArt == null && whisperNotifyArtStarted == null && !whisperNotifyArtBroken)
            whisperNotifyArtStarted = Native.NativeWindowArt.StartKept(assets, Native.WhisperNotifyCanvas.Movie, Native.WhisperNotifyCanvas.Ask);
        PrepareRewardNotifyArt();
        PrepareSidePopupArt();
        GlobalPortalArt.Prepare(assets);
        FameNotifyArt.Prepare(assets);
        ChangeJobEffectArt.Prepare(assets);
        EventIntroduceArt.Prepare(assets);
        MassiveEventArt.Prepare(assets);
        PrepareChapterBookArt();
        PrepareCinematicArt();
        PrepareCutSceneFilmArt();
        if (smartPushArt == null && smartPushArtStarted == null && !smartPushArtBroken)
            smartPushArtStarted = Native.NativeWindowArt.StartNotice(assets, Native.SmartPushCanvas.Movie, Native.SmartPushCanvas.Ask);
    }

    Native.NativeWindowArt TopLayerArt() =>
        PartArt(ref topLayerArt, ref topLayerArtStarted, ref topLayerArtBroken, Native.TopLayerNotifyCanvas.Movie, Native.TopLayerNotifyCanvas.Ask, "announcement");

    /// <summary>The dialog of the announcement over all windows: without a movie, or the movie.</summary>
    MovieDialog NewTopLayer()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (TopLayerArt() == null) return new MovieDialog(assets, TopLayer, NewModel(), window);
        var dialog = new MovieDialog(assets, TopLayer, NewModel(), window, native: NativeTopLayerNotify.NewHost(TopLayer)) { PlacedByOwner = true };
        if (TopLayer.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.TopLayerNotifyCanvas(part, assets, topLayerArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref topLayerArt, ref topLayerArtBroken, "announcement", what);
            if (IsInsideTree()) ShowTopLayer();
        }));
        return dialog;
    }

    /// <summary>Gives an announcement that shows to the canvas or back to the movie, by the option.</summary>
    void ShowTopLayer()
    {
        if (topLayer == null || !IsInstanceValid(topLayer)) return;
        if (TopLayerArt() != null == (TopLayer.PartHost != null)) return;
        if (TopLayer.KeepMessage()) topLayer = topLayer.ReplacedBy(NewTopLayer);
        else TopLayer.Hide();
    }

    Native.NativeWindowArt communityPopupArt;
    Task<Native.NativeWindowArt> communityPopupArtStarted;
    bool communityPopupArtBroken;

    Native.NativeWindowArt CommunityPopupArt() =>
        PartArt(ref communityPopupArt, ref communityPopupArtStarted, ref communityPopupArtBroken, Native.CommunityPopupCanvas.Movie, Native.CommunityPopupCanvas.Ask, "ticker");

    /// <summary>The dialog of the one-line ticker: without a movie, or the movie.</summary>
    MovieDialog NewCommunityPopup()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (CommunityPopupArt() == null) return new MovieDialog(assets, CommunityPopup, NewModel(), window);
        var dialog = new MovieDialog(assets, CommunityPopup, NewModel(), window, native: NativeCommunityPopup.NewHost(CommunityPopup)) { PlacedByOwner = true };
        if (CommunityPopup.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.CommunityPopupCanvas(part, assets, communityPopupArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref communityPopupArt, ref communityPopupArtBroken, "ticker", what);
            if (IsInsideTree()) ShowCommunityPopup();
        }));
        return dialog;
    }

    /// <summary>Gives a line that scrolls to the canvas or back to the movie, by the option.</summary>
    void ShowCommunityPopup()
    {
        if (communityPopup == null || !IsInstanceValid(communityPopup)) return;
        if (CommunityPopupArt() != null == (CommunityPopup.PartHost != null)) return;
        CommunityPopup.KeepLine();
        communityPopup = communityPopup.ReplacedBy(NewCommunityPopup);
    }

    Native.NativeWindowArt whisperNotifyArt;
    System.Threading.Tasks.Task<Native.NativeWindowArt> whisperNotifyArtStarted;
    bool whisperNotifyArtBroken;

    Native.NativeWindowArt WhisperNotifyArt() =>
        PartArt(ref whisperNotifyArt, ref whisperNotifyArtStarted, ref whisperNotifyArtBroken, Native.WhisperNotifyCanvas.Movie, Native.WhisperNotifyCanvas.Ask, "whisper notes");

    /// <summary>The dialog of the whisper, gift and boss notes: without a movie, or the movie.</summary>
    MovieDialog NewWhisperNotify()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (Settings.OriginalInventory || whisperNotifyArtBroken) return new MovieDialog(assets, whisperNotify, hudModel, window);
        var dialog = new MovieDialog(assets, whisperNotify, hudModel, window, native: NativeWhisperNotify.NewHost(whisperNotify)) { PlacedByOwner = true };
        if (whisperNotify.Native is not { } part) return dialog;
        // the dialog is made with the HUD, its pictures come behind the first frame (PrepareNoticeArts)
        part.OnceShown(() => part.Rows.Count > 0, () =>
        {
            if (WhisperNotifyArt() == null) { Callable.From(Again).CallDeferred(); return; }
            dialog.View.AddNative(part.Root, () => new Native.WhisperNotifyCanvas(part, assets, whisperNotifyArt, dialog.View.ResolveImage, what =>
            {
                RefusePart(ref whisperNotifyArt, ref whisperNotifyArtBroken, "whisper notes", what);
                Again();
            }));
        });
        return dialog;
        void Again() { if (IsInsideTree()) ShowWhisperNotify(); }
    }

    /// <summary>The option was switched, or the pictures are missing: the notes that stand go on in the other form.</summary>
    void ShowWhisperNotify()
    {
        if (whisperNotifyMovie == null || !IsInstanceValid(whisperNotifyMovie)) return;
        if (WhisperNotifyArt() != null == (whisperNotify.PartHost != null)) return;
        whisperNotify.KeepNotes();
        whisperNotifyMovie = whisperNotifyMovie.ReplacedBy(NewWhisperNotify);
    }

    Native.NativeWindowArt rewardNotifyArt;
    Task<Native.NativeWindowArt> rewardNotifyArtStarted;
    bool rewardNotifyArtBroken;

    void PrepareRewardNotifyArt()
    {
        if (!Settings.OriginalInventory && rewardNotifyArt == null && rewardNotifyArtStarted == null && !rewardNotifyArtBroken)
            rewardNotifyArtStarted = Native.NativeWindowArt.StartNotice(assets, Native.RewardNotifyCanvas.Movie, Native.RewardNotifyCanvas.Ask);
    }

    Native.NativeWindowArt RewardNotifyArt()
    {
        PrepareRewardNotifyArt();       // a reward in the first frames of a field
        return PartArt(ref rewardNotifyArt, ref rewardNotifyArtStarted, ref rewardNotifyArtBroken, Native.RewardNotifyCanvas.Movie, Native.RewardNotifyCanvas.Ask, "reward toasts");
    }

    /// <summary>The dialog of the reward toasts: without a movie, or the movie.</summary>
    MovieDialog NewRewardNotify()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (RewardNotifyArt() == null) return new MovieDialog(assets, rewardNotify, hudModel, window);
        var dialog = new MovieDialog(assets, rewardNotify, hudModel, window, native: NativeRewardNotify.NewHost(rewardNotify)) { PlacedByOwner = true };
        if (rewardNotify.Native is not { } part) return dialog;
        AddNotice(dialog, part, () => part.Shown != null, () => new Native.RewardNotifyCanvas(part, assets, rewardNotifyArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref rewardNotifyArt, ref rewardNotifyArtBroken, "reward toasts", what);
            if (IsInsideTree()) ShowRewardNotify();
        }));
        return dialog;
    }

    /// <summary>Gives the reward toasts to the canvas or back to the movie, by the option.</summary>
    void ShowRewardNotify()
    {
        if (rewardNotifyMovie == null || !IsInstanceValid(rewardNotifyMovie)) return;
        if (RewardNotifyArt() != null == (rewardNotify.PartHost != null)) return;
        rewardNotify.KeepRewards();
        rewardNotifyMovie = rewardNotifyMovie.ReplacedBy(NewRewardNotify);
    }

    Native.NativeWindowArt noticeTabArt;
    Task<Native.NativeWindowArt> noticeTabArtStarted;
    bool noticeTabArtBroken;

    /// <summary>The tab's handle stands at the edge from the first frame of a field.</summary>
    void PrepareNoticeTabArt()
    {
        if (Settings.OriginalInventory || assets == null || noticeTabArtBroken || noticeTabArt != null) return;
        noticeTabArtStarted ??= Native.NativeWindowArt.StartPart(assets, Native.NoticeDialogCanvas.Movie, Native.NoticeDialogCanvas.Ask);
    }

    Native.NativeWindowArt NoticeTabArt() =>
        PartArt(ref noticeTabArt, ref noticeTabArtStarted, ref noticeTabArtBroken, Native.NoticeDialogCanvas.Movie, Native.NoticeDialogCanvas.Ask, "notice tab");

    /// <summary>The tab while it is drawn without its movie.</summary>
    NativeNoticeDialog NativeNotice => notice is { Released: false } m ? (m.Host.Controller as NoticeDialogController)?.Native : null;

    /// <summary>The dialog of the notice tab: without a movie, or the movie. Its page is asked for by the address of its own host.</summary>
    MovieDialog NewNotice(NoticeDialogController tab)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (NoticeTabArt() == null) return WithPage(new MovieDialog(assets, tab, hudModel, window));
        var dialog = WithPage(new MovieDialog(assets, tab, hudModel, window, native: NativeNoticeDialog.NewHost(tab)));
        if (tab.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.NoticeDialogCanvas(part, assets, noticeTabArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref noticeTabArt, ref noticeTabArtBroken, "notice tab", what);
            if (IsInsideTree()) ShowNotice();
        }));
        return dialog;

        static MovieDialog WithPage(MovieDialog dialog)
        {
            if (WebHost.Pages != null) WebHostNode.Attach(dialog, NoticeDialogController.BrowserId);
            return dialog;
        }
    }

    /// <summary>Gives the notice tab to the canvas or back to the movie, by the option; an open one stays open with its page.</summary>
    void ShowNotice()
    {
        if (notice == null || !IsInstanceValid(notice) || notice.Host.Controller is not NoticeDialogController tab) return;
        if (NoticeTabArt() != null == (tab.PartHost != null)) return;
        tab.KeepNotice();
        notice = notice.ReplacedBy(() => NewNotice(tab));
    }

    /// <summary>Without a page of its own the client leaves the notice to the system's browser.</summary>
    static readonly Func<string, bool> NoticeOutside = url =>
    {
        if (!WebBrowser.CanOpen(url)) return false;
        WebBrowser.NavigateOutside(url, WebReason.Press);   // the tab asks for it on a press alone
        return true;
    };

    /// <summary>A frame of the tab. On a phone its two buttons take a finger beside their edges too.</summary>
    void TickNativeNotice()
    {
        if (NativeNotice is not { } part || notice.Host.Controller is not NoticeDialogController tab)
        {
            NoticeCovers(false, 0f);
            return;
        }
        tab.OpenOutside = WebBrowser.Service.Pages == null ? NoticeOutside : null;
        part.Step();
        if (!touchPlaced) part.HandleDown = 0;
        bool phone = PhoneWindows.Form == WindowForm.Phone && notice.Host.Entity is AsDisplayObject;
        if (phone)
        {
            noticePlace = NoticeTabPlace.Of(PhoneUi.ScreenOf(GetWindow()), notice.PcPlace.Scale, touchPlaced ? touchLayout.HudSide : 0, bottomAlign.Height * notice.PcPlace.Scale);
            var at = (AsDisplayObject)notice.Host.Entity;
            notice.FitTo(new FitPlace(noticePlace.Scale, noticePlace.X - (float)at.x * noticePlace.Scale, noticePlace.Y - (float)at.y * noticePlace.Scale));
        }
        else
        {
            noticePlace = default;
            notice.FitTo(null);
        }
        (part.Room, part.Reach) = (noticePlace.Room, noticePlace.Reach);
        NoticeCovers(phone && touchPlaced && !part.Away,
            noticePlace.X + (part.X + (float)(NativeNoticeDialog.Handle.X + NativeNoticeDialog.Handle.W)) * noticePlace.Scale);
    }

    /// <summary>The panel is out over the left of a phone's screen, up to a point: the parts there wait, the buttons end beside it.</summary>
    void NoticeCovers(bool over, float right)
    {
        if (touchView != null) touchView.CoveredTo = over ? right : 0f;
        if (over == noticeOver) return;
        noticeOver = over;
        FoldTouchMovies();
    }

    /// <summary>Where the tab stands on a phone; the default on a PC.</summary>
    NoticeTabPlace noticePlace;
    /// <summary>The panel is out over a phone's screen: what stands at that edge waits.</summary>
    bool noticeOver;

    /// <summary>The open notice lies under a point of a phone's screen.</summary>
    bool PhoneNoticeAt(Vector2 at) => noticeOver && NativeNotice != null && IsInstanceValid(notice) && MovieDialog.IsViewShown(notice) && notice.View.HitsShapesAt(at);

    /// <summary>The touch controls' place for the closed tab's handle, in pixels: the panel itself keeps the middle of the screen.</summary>
    void PlaceNoticeHandle(NativeNoticeDialog part)
    {
        if (!part.Away) return;     // what it made room for is away as long as the panel is out
        int i = (int)TouchHudPart.Notice;
        part.HandleDown = touchPlaces.Moved(TouchHudPart.Notice) ? WholeShift(touchPlaces.Y(TouchHudPart.Notice) - touchHomes[i].Y) / touchUnits[i] : 0;
    }

    /// <summary>What a phone's Back asks before it goes on as the Escape key.</summary>
    internal static Func<bool> NoticeBack;

    /// <summary>A phone's Back, and the close of the menu the tab stands beside: an open notice slides away and its page ends.</summary>
    bool FoldNotice()
    {
        if (!touchPlaced || NativeNotice is not { Open: true } || !MovieDialog.IsViewShown(notice) || notice.Host.Controller is not NoticeDialogController tab) return false;
        tab.Hide();
        return true;
    }
}
