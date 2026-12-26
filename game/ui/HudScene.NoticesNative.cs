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
}
