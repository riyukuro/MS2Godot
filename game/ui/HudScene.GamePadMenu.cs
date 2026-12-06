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

    /// <summary>
    /// One pressed key for the bar and the pad's field shortcuts, as key table ids. A pad button is its slot's id
    /// (<see cref="Ms2.Ui.GamePadKeys"/>), read only while the pad option is on (SetGamePadEnabled turns the pad's polling on and
    /// off, ms2inputservice.cpp:601); a keyboard key is its key id. While the bar is open its vfunc_13 (@0x140c1b230) sees the
    /// key first, also with a text field focused (m_5c): the d-pad keys step the cursor, a key bound to 0x493e2 clicks
    /// (<see cref="GamePadMenuController.KeyPressed"/>). A pad key it leaves goes to the field's action key rows by its binding
    /// (ExecuteActionKey, the same gates as the keyboard's: no text focus, the action keys on, a field scene), where Start's
    /// default row 800004 toggles the bar. Keyboard keys the bar leaves go on to the normal chain.
    /// </summary>
    bool GamePadMenuInput(InputEvent e)
    {
        if (e is InputEventJoypadButton { Pressed: true } b)
        {
            if (!GameOptions.GamePad.Use) return false;
            return PadKeyPressed(Ms2.Ui.GamePadKeys.KeyOfButton((int)b.ButtonIndex));
        }
        if (e is InputEventJoypadMotion jm)
        {
            if (!GameOptions.GamePad.Use) { padTriggers.Reset(); return false; }
            return PadKeyPressed(padTriggers.Motion((int)jm.Axis, jm.AxisValue));
        }
        if (GamePadMenuOpen && e is InputEventKey { Pressed: true, Echo: false } k) return gamePadMenu.KeyPressed(IdOfKey(k));
        return false;
    }

    /// <summary>The triggers' down state (L2/R2 press when a trigger reaches the client's analog threshold).</summary>
    readonly Ms2.Ui.GamePadKeys.Triggers padTriggers = new();

    /// <summary>A pad key id to the bar first, then the field's action key rows; 0 is no key.</summary>
    bool PadKeyPressed(int id)
    {
        if (id == 0) return false;
        if (GamePadMenuOpen && gamePadMenu.KeyPressed(id)) return true;
        return !UiFocus.IsTyping && Ms2.Ui.InputBlock.ActionKeys && MovieLayerHost.Layers.InFieldScene && FieldShortcutKeyId(id);
    }
}
