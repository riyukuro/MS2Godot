using System.Runtime.InteropServices;
using Godot;
using Ms2.Ui;

namespace Ms2Godot;

/// <summary>
/// Lets go of the keys and mouse buttons the engine still holds after the player went to another program and came back, on Windows.
/// The engine releases its keys when the focus goes, but the key presses that arrived in the same frame are read after that
/// (process_events and _process_key_events, display_server_windows.cpp), so the Alt of a quick Alt+Tab, or of one in a slow frame,
/// stays down: its release went to the other program. The mouse buttons are not released at all. The game reads the held keys, so
/// the character would jump or turn until the key is pressed again. For a few frames after each change of the focus every key the
/// engine holds is compared with the keyboard, and one that is up gets its release event as if it had come from the system. When the
/// player is back within one long frame there is no message of the focus at all, so Alt and the Windows key, which lead away from
/// the game, are compared in every frame.
/// </summary>
public static class StuckKeys
{
    /// <summary>What the system says of a virtual key: down now. Null where the system is not asked (every system but Windows); a check puts its own here.</summary>
    internal static Func<int, bool> Down = OperatingSystem.IsWindows() ? key => (GetAsyncKeyState(key) & 0x8000) != 0 : null;

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint code, uint type);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

    const uint ScanCodeToKey = 3;       // MAPVK_VSC_TO_VK_EX: the left and the right key apart
    const int SmSwapButton = 23, Frames = 3;
    static int frames;

    static readonly (MouseButton Button, int Key)[] Buttons =
        { (MouseButton.Left, 1), (MouseButton.Right, 2), (MouseButton.Middle, 4), (MouseButton.Xbutton1, 5), (MouseButton.Xbutton2, 6) };

    static readonly (int Id, Key Key)[] Keys = Enumerable.Range(1, KeyboardKeys.Count - 1).Where(id => KeyboardKeys.ScanCode(id) != 0)
        .Select(id => (id, Enum.Parse<Key>(KeyboardKeys.PhysicalKeyName(id)))).ToArray();

    /// <summary>The focus came or went.</summary>
    public static void FocusChanged() { if (Down != null) frames = Frames; }

    /// <summary>Every frame, before anything reads a key.</summary>
    public static void Frame()
    {
        if (frames == 0 && !LeftBehind(Key.Alt, AltId) && !LeftBehind(Key.Meta, MetaId)) return;
        if (frames > 0) frames--;
        bool any = false;
        foreach (var (id, key) in Keys)
        {
            if (!Input.IsPhysicalKeyPressed(key)) continue;
            int other = KeyboardKeys.OtherSideOf(id);
            if (other != 0 && other < id || IsDown(id) || other != 0 && IsDown(other)) continue;       // a pair once, by its left key
            Release(key, other == 0 ? KeyLocation.Unspecified : KeyLocation.Left);
            if (other != 0) Release(key, KeyLocation.Right);
            any = true;
        }
        bool mouse = false;
        bool swapped = OperatingSystem.IsWindows() && GetSystemMetrics(SmSwapButton) != 0;      // the system is asked for the button of the hand, the engine has the button's meaning
        foreach (var (button, key) in Buttons)
        {
            if (!Input.IsMouseButtonPressed(button) || Down(swapped && key < 3 ? 3 - key : key)) continue;
            // outside the window, so it is no click on what lies under the pointer
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = false, Position = -Vector2.One, GlobalPosition = -Vector2.One });
            mouse = true;
        }
        if (mouse && HasKeyboard)
        {
            Vector2 at = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        }
        if (any || mouse) Input.FlushBufferedEvents();
    }

    const int AltId = 0x38, MetaId = 0x82;      // the left ones' ids

    static bool LeftBehind(Key key, int id) => Down != null && Input.IsPhysicalKeyPressed(key) && !IsDown(id) && !IsDown(KeyboardKeys.OtherSideOf(id));

    static bool HasKeyboard => DisplayServer.GetName() != "headless";

    static void Release(Key key, KeyLocation side) => Input.ParseInputEvent(new InputEventKey
    {
        PhysicalKeycode = key, Location = side, Pressed = false,
        Keycode = HasKeyboard ? DisplayServer.KeyboardGetKeycodeFromPhysical(key) : key, KeyLabel = HasKeyboard ? DisplayServer.KeyboardGetLabelFromPhysical(key) : key,
    });

    static bool IsDown(int id)
    {
        uint code = (uint)KeyboardKeys.ScanCode(id);
        int numpad = KeyboardKeys.WindowsNumpadKey(id);     // the same scan code is a digit or an arrow by Num Lock
        if (numpad != 0 && Down(numpad)) return true;
        int key = OperatingSystem.IsWindows() ? (int)MapVirtualKeyW(code, ScanCodeToKey) : (int)code;
        return key == 0 || Down(key);       // a key the layout does not know is left alone
    }
}
