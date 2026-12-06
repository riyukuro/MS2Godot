using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIGamePadMenuDialog (0x4f63, movie uigamepadmenudialog): the pad's menu bar over the "gamePad" set of the game menu table. The key
/// row 800004 toggles it; it takes the pad's d-pad (vfunc_13 @0x140c1b230: 0x92-0x95 step the row and the page) and its action key
/// (0x493e2 clicks the current drop-down), and its 50 ms tick (vfunc_72 @0x140c1b400) hands the menus to the movie one by one.
/// </summary>
public partial class HudScene
{
    MovieDialog gamePadMenuMovie;
    GamePadMenuController gamePadMenu;

    bool GamePadMenuOpen => gamePadMenu != null && !gamePadMenu.IsClosed;

    /// <summary>CUIService::ToggleDialog(0x4f63): closes the open bar, else opens it.</summary>
    void ToggleGamePadMenu()
    {
        if (GamePadMenuOpen) gamePadMenu.Close();
        else OpenGamePadMenu();
    }

    void OpenGamePadMenu()
    {
        if (gameMenuTable == null) gameMenuTable = GameMenuTable.Load(assets.Packs, hudModel.IsFeatureEnabled);
        if (gamePadMenuMovie != null) { gamePadMenuMovie.Host.Unload(); gamePadMenuMovie.QueueFree(); gamePadMenuMovie = null; }
        if (gamePadMenu == null)
        {
            gamePadMenu = new GamePadMenuController { Table = gameMenuTable, Clock = () => (long)Time.GetTicksMsec() };
            gamePadMenu.EnabledBy = GameMenuEnabledBy;
            gamePadMenu.FilterPasses = GameMenuFilterPasses;
            gamePadMenu.MenuAction += GameMenuAction;
            gamePadMenu.ToggleDialog += GameMenuToggle;
            gamePadMenu.Unloaded += () =>
            {
                gamePadMenuMovie?.Host.Unload();
                gamePadMenuMovie?.QueueFree();
                gamePadMenuMovie = null;
            };
        }
        gamePadMenuMovie = new MovieDialog(assets, gamePadMenu, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(gamePadMenuMovie);
    }

    void TickGamePadMenu()
    {
        if (GamePadMenuOpen) gamePadMenu.Tick((long)Time.GetTicksMsec());
    }

    /// <summary>The pad's d-pad and action key while the bar is open (vfunc_13): up and down 0x92 / 0x93, left and right 0x94 / 0x95,
    /// the south button 0x493e2. STILL-OPEN: the key table's pad rows are not read, the Godot pad buttons stand in for them.</summary>
    bool GamePadMenuInput(InputEvent e)
    {
        if (!GamePadMenuOpen || e is not InputEventJoypadButton { Pressed: true } b) return false;
        return b.ButtonIndex switch
        {
            JoyButton.DpadUp => gamePadMenu.Key(0x92),
            JoyButton.DpadDown => gamePadMenu.Key(0x93),
            JoyButton.DpadLeft => gamePadMenu.Key(0x94),
            JoyButton.DpadRight => gamePadMenu.Key(0x95),
            JoyButton.A => gamePadMenu.Confirm(),
            _ => false,
        };
    }
}
