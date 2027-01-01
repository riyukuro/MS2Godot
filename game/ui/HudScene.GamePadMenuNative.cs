using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The pad's menu bar drawn by the engine in place of its movie, and when the movie is shown instead: with the option "Original
/// windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    MailPictures gamePadMenuArt;
    MailPictures GamePadMenuArt => gamePadMenuArt ??= new(Native.GamePadMenuCanvas.Movie, Native.GamePadMenuCanvas.Ask, notice: true);

    MovieDialog NewGamePadMenu()
    {
        var art = GamePadMenuArt.Finish(assets);
        var dialog = new MovieDialog(assets, gamePadMenu, hudModel, ScreenMode.PixelSize(GetWindow()), native: art == null ? null : NativeGamePadMenu.NewHost(gamePadMenu));
        if (art == null || gamePadMenu.Native is not { } part) return dialog;
        dialog.PlacedByOwner = true;
        dialog.View.AddNative(part.Root, () => new Native.GamePadMenuCanvas(part, assets, art, dialog.View.ResolveImage, what =>
        {
            GamePadMenuArt.Refuse(what);
            if (IsInsideTree()) ShowGamePadMenu();
        }));
        FitGamePadMenu();
        return dialog;
    }

    /// <summary>The option was switched, or the pictures are missing: a bar that shows is given to the other form.</summary>
    void ShowGamePadMenu()
    {
        if (gamePadMenuMovie is not { } m || !IsInstanceValid(m) || gamePadMenu.IsClosed) return;
        if (GamePadMenuArt.Finish(assets) != null == (gamePadMenu.PartHost != null)) return;
        gamePadMenuMovie = m.ReplacedBy(NewGamePadMenu);
    }

    /// <summary>On a phone an entry has the height of a finger, as far as the bar stays on the screen.</summary>
    void FitGamePadMenu()
    {
        if (gamePadMenu?.Native is not { } part) return;
        part.Fingers = PhoneHelps;
        if (!PhoneHelps) { (part.Unit, part.Side) = (1, 0); return; }
        var metrics = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth);
        // the finger and the safe edges are in pixels of the window
        double pixels = metrics.Screen.Width / part.Stage.W;
        part.Side = metrics.SafeLeft / pixels;
        double least = metrics.Tap / pixels / NativeGamePadMenu.RowHigh, most = (part.Stage.W - 2 * part.Side) / (NativeGamePadMenu.Apart * Math.Max(1, part.Count));
        part.Unit = Math.Min(least, most);
    }
}
