using Godot;
using Ms2.Ui.Hud;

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
            topLayerArtStarted = Native.NativeWindowArt.Start(assets, Native.TopLayerNotifyCanvas.Movie, Native.TopLayerNotifyCanvas.Ask);
        if (communityPopupArt == null && communityPopupArtStarted == null && !communityPopupArtBroken)
            communityPopupArtStarted = Native.NativeWindowArt.Start(assets, Native.CommunityPopupCanvas.Movie, Native.CommunityPopupCanvas.Ask);
        if (whisperNotifyArt == null && whisperNotifyArtStarted == null && !whisperNotifyArtBroken)
            whisperNotifyArtStarted = Native.NativeWindowArt.Start(assets, Native.WhisperNotifyCanvas.Movie, Native.WhisperNotifyCanvas.Ask);
        if (rewardNotifyArt == null && rewardNotifyArtStarted == null && !rewardNotifyArtBroken)
            rewardNotifyArtStarted = Native.NativeWindowArt.Start(assets, Native.RewardNotifyCanvas.Movie, Native.RewardNotifyCanvas.Ask);
        PrepareSidePopupArt();
        PrepareChapterBookArt();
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
        if (WhisperNotifyArt() == null) return new MovieDialog(assets, whisperNotify, hudModel, window);
        var dialog = new MovieDialog(assets, whisperNotify, hudModel, window, native: NativeWhisperNotify.NewHost(whisperNotify)) { PlacedByOwner = true };
        if (whisperNotify.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.WhisperNotifyCanvas(part, assets, whisperNotifyArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref whisperNotifyArt, ref whisperNotifyArtBroken, "whisper notes", what);
            if (IsInsideTree()) ShowWhisperNotify();
        }));
        return dialog;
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

    Native.NativeWindowArt RewardNotifyArt() =>
        PartArt(ref rewardNotifyArt, ref rewardNotifyArtStarted, ref rewardNotifyArtBroken, Native.RewardNotifyCanvas.Movie, Native.RewardNotifyCanvas.Ask, "reward toasts");

    /// <summary>The dialog of the reward toasts: without a movie, or the movie.</summary>
    MovieDialog NewRewardNotify()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (RewardNotifyArt() == null) return new MovieDialog(assets, rewardNotify, hudModel, window);
        var dialog = new MovieDialog(assets, rewardNotify, hudModel, window, native: NativeRewardNotify.NewHost(rewardNotify)) { PlacedByOwner = true };
        if (rewardNotify.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.RewardNotifyCanvas(part, assets, rewardNotifyArt, dialog.View.ResolveImage, what =>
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
}
