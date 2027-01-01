using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The npc talk at the screen's side drawn by the engine in place of its movie, and when the movie is shown instead: with the
/// option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    Native.NativeWindowArt sidePopupArt;
    Task<Native.NativeWindowArt> sidePopupArtStarted;
    bool sidePopupArtBroken;

    void PrepareSidePopupArt()
    {
        if (!Settings.OriginalInventory && sidePopupArt == null && sidePopupArtStarted == null && !sidePopupArtBroken)
            sidePopupArtStarted = Native.NativeWindowArt.StartNotice(assets, Native.SidePopupCanvas.Movie, Native.SidePopupCanvas.Ask);
    }

    Native.NativeWindowArt SidePopupArt()
    {
        PrepareSidePopupArt();      // a talk in the first frames of a field
        return PartArt(ref sidePopupArt, ref sidePopupArtStarted, ref sidePopupArtBroken, Native.SidePopupCanvas.Movie, Native.SidePopupCanvas.Ask, "side talk");
    }

    /// <summary>The dialog of the side talk: without a movie, or the movie with its video.</summary>
    MovieDialog NewSidePopup()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        sidePopupVideo = null;
        if (SidePopupArt() == null)
        {
            var movie = new MovieDialog(assets, sidePopup, hudModel, window);
            movie.AddChild(sidePopupVideo = MovieVideo.ForSidePopup(movie, assets.Packs));
            return movie;
        }
        var dialog = new MovieDialog(assets, sidePopup, hudModel, window, native: NativeSidePopup.NewHost(sidePopup));
        if (sidePopup.Native is not { } part) return dialog;
        AddNotice(dialog, part, () => part.Any, () => new Native.SidePopupCanvas(part, assets, sidePopupArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref sidePopupArt, ref sidePopupArtBroken, "side talk", what);
            if (IsInsideTree()) ShowSidePopup();
        }));
        return dialog;
    }

    /// <summary>The option was switched, or the pictures are missing: the popups that show or wait come again in the other form.</summary>
    void ShowSidePopup()
    {
        if (sidePopupMovie == null || !IsInstanceValid(sidePopupMovie)) return;
        if (SidePopupArt() != null == (sidePopup.PartHost != null)) return;
        sidePopup.KeepPopups();
        sidePopupMovie = sidePopupMovie.ReplacedBy(NewSidePopup);
        FoldTouchMovies();
        MeasureTouchPlacesAgain();
    }

    void TickNativeSidePopup() => sidePopup?.Native?.Step();
}
