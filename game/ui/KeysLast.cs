using System;
using Godot;
using Ms2.Formats.World;
using Ms2.Ui;

namespace Ms2Godot.Ui;

/// <summary>Whether a text may name the keys of a keyboard: one is joined and was used last, not a pad or a finger. A mouse changes nothing:
/// it lies beside the keyboard.</summary>
static class KeysLast
{
    static bool keys = true;      // a PC starts with its keyboard

    public static bool Named => keys && !TouchWords.On && (!TouchDisplay.Device || SystemKeyboard.HardwareKeyboard);

    /// <summary>Each input the HUD gets. A pad the player has switched off counts for nothing.</summary>
    public static void Read(InputEvent e, bool padActive)
    {
        if (padActive) { if (Movement.PadPoll.Enabled) keys = false; }
        else if (e is InputEventScreenTouch { Pressed: true }) keys = false;
        else if (!keys && e is InputEventKey { Pressed: true, Echo: false } k && OfKeyboard(k)) keys = true;
    }

    /// <summary>A key of a real keyboard: the phone's own keys and the keyboard on its screen, which types into a field, are none.</summary>
    public static bool OfKeyboard(InputEventKey k) => k.Device != InputEvent.DeviceIdEmulation
        && k.Keycode is not (Key.None or Key.Back or Key.Volumedown or Key.Volumeup or Key.Volumemute)
        && !InputBlock.TextFieldFocused() && As3View.FocusedInputField(out _) == null;
}
