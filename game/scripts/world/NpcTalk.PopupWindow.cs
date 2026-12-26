using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.World;

// The small talk window of a field quest the player chose: the native one (PopupTalkWindow, drawn by PopupTalkCanvas) or the
// original's movie. On a phone HudScene.PhoneTalk.cs gives the native one its place and its form.
public sealed partial class NpcTalk
{
    // kept over the fields' talks, with the assets they were made from
    static UiAssets popupArtAssets;
    static NativeWindowArt popupArt;
    static System.Threading.Tasks.Task<NativeWindowArt> popupArtStarted;
    static bool popupArtBroken;       // the player's UI packs lack a part of the native window

    /// <summary>As <see cref="PrepareArt"/>, for the small talk window.</summary>
    public static void PreparePopupArt(UiAssets assets)
    {
        if (Settings.OriginalInventory || assets == null) return;
        if (!ReferenceEquals(popupArtAssets, assets)) (popupArtAssets, popupArt, popupArtStarted, popupArtBroken) = (assets, null, null, false);
        if (popupArt == null && popupArtStarted == null && !popupArtBroken) popupArtStarted = NativeWindowArt.Start(assets, PopupTalkCanvas.Movie, PopupTalkCanvas.Ask);
    }

    /// <summary>The window's art; null when the movie's window is to open (<see cref="TalkArt"/> has the same reasons).</summary>
    NativeWindowArt PopupArt()
    {
        if (Settings.OriginalInventory || Settings.ScreenReader) return null;
        if (popupArtAssets == null || popupArtAssets.Packs != packs) PreparePopupArt(ui);
        if (popupArtBroken) return null;
        try { popupArt ??= NativeWindowArt.Finish(popupArtStarted, popupArtAssets, PopupTalkCanvas.Movie, PopupTalkCanvas.Ask); }
        catch (Exception e) { RefusePopupArt(e.Message); }
        popupArtStarted = null;
        if (popupArt?.Pictures.Broken is { } what) RefusePopupArt(what);
        return popupArt;
    }

    static void RefusePopupArt(string what)
    {
        GD.PushWarning($"small npc talk: the original window opens, the UI packs lack a part of the new one ({what})");
        popupArt?.EndReads();
        popupArt = null;
        popupArtBroken = true;
    }

    MovieDialog NewPopupDialog()
    {
        var size = ScreenMode.PixelSize(GetWindow());
        if (PopupArt() is not { } art) return new MovieDialog(ui, popup, PopupModel(), size);
        var host = new PopupTalkHost(popup);
        var m = new MovieDialog(popupArtAssets, popup, PopupModel(), size, native: host);
        m.View?.ShowNative(new PopupTalkCanvas(host, popupArtAssets, art, m.View.ResolveImage, what => { RefusePopupArt(what); ShowPopupAnew(); }));
        return m;
    }

    /// <summary>Gives an open small talk to the native window or back to the movie, by the option; it goes on at its line.</summary>
    public void ShowPopupAnew()
    {
        if (popupMovie == null || !IsInstanceValid(popupMovie) || !IsInsideTree() || popup is not { IsClosed: false, CloseRuns: false }) return;
        if (PopupArt() != null == (popup.Native != null)) return;
        popupMovie = popupMovie.ReplacedBy(NewPopupDialog);
    }
}
