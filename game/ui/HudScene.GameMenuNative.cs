using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The game menu (UIGameMenuDialog) drawn natively. The "original windows" option gives it back to the movie, as do a screen
/// reader, which reads the movie's texts, and UI packs without one of its pictures.</summary>
public partial class HudScene
{
    NativeWindowArt gameMenuArt;
    Task<NativeWindowArt> gameMenuArtStarted;
    bool gameMenuArtBroken;

    static bool GameMenuFromMovie => Settings.OriginalInventory || Settings.ScreenReader;

    /// <summary>The menu's art, made by a worker while the field loads.</summary>
    void PrepareGameMenuArt()
    {
        if (GameMenuFromMovie || gameMenuArtBroken || gameMenuArt != null || assets == null) return;
        gameMenuArtStarted ??= NativeWindowArt.StartPart(assets, GameMenuCanvas.Movie, GameMenuCanvas.Ask);
    }

    /// <summary>Whether the menu is drawn natively now; makes sure of its art first.</summary>
    bool GameMenuArtReady()
    {
        if (GameMenuFromMovie || gameMenuArtBroken) return false;
        try { gameMenuArt ??= NativeWindowArt.Finish(gameMenuArtStarted, assets, GameMenuCanvas.Movie, GameMenuCanvas.Ask); }
        catch (Exception e) { RefuseGameMenuArt(e.Message); }
        gameMenuArtStarted = null;
        if (gameMenuArt?.Pictures.Broken is { } what) RefuseGameMenuArt(what);
        return !gameMenuArtBroken;
    }

    void RefuseGameMenuArt(string what)
    {
        GD.PushWarning($"game menu: drawn by the movie, {what}");
        gameMenuArt?.EndReads();
        gameMenuArt = null;
        gameMenuArtBroken = true;
    }

    void GameMenuPartMissing(string what)
    {
        RefuseGameMenuArt(what);
        if (IsInsideTree()) ShowGameMenu();
    }

    MovieDialog NewGameMenuView(GameMenuController c)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (!GameMenuArtReady())
        {
            c.Native = null;
            var movie = new MovieDialog(assets, c, hudModel, window);
            string face = "img://" + movie.Host.Id + ":faceView/";
            if (movie.View is { } v) v.ImageLookup = url => url.StartsWith(face, StringComparison.OrdinalIgnoreCase) ? portrait?.Image : null;
            return movie;
        }
        // the global version's movie has no red ring for its entries
        var native = new GameMenuHost(c, gameMenuArt.Pictures.Has(GameMenuCanvas.Ring));
        var m = new MovieDialog(assets, c, hudModel, window, native: native);
        m.View.ShowNative(new GameMenuCanvas(native, assets, gameMenuArt, m.View.ResolveImage, () => portrait?.Image, GameMenuPartMissing));
        return m;
    }

    /// <summary>Each frame: an open list lies over what it reaches. On a low stage (a large interface) that is the map, which stands in the
    /// dialogs' layer, above the menu's own; a list of finger-size rows reaches the bars at the top too.</summary>
    void RaiseMenuList()
    {
        if (gameMenuMovie is not { Released: false } m) return;
        bool open = gameMenu?.Native is GameMenuHost { Menu.Open: not null };
        m.Raise(open ? Ms2.Ui.CommonDepth.Dialog : -1);
    }

    /// <summary>Gives the menu to the canvas or back to the movie, by the options.</summary>
    void ShowGameMenu()
    {
        if (gameMenu == null || !IsInstanceValid(gameMenuMovie) || GameMenuArtReady() == (gameMenu.Native != null)) return;
        gameMenuMovie = gameMenuMovie.ReplacedBy(() => NewGameMenuView(gameMenu));
    }
}
