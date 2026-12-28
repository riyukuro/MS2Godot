namespace Ms2.Ui;

/// <summary>
/// The client's keyboard key ids. A key id below 0x91 is a Gamebryo NiInputKeyboard::KeyCode, not a DirectInput DIK_ code:
/// MS2InputService::IsKeyDown hands it to NiInputKeyboard::KeyIsDown unchanged (GetKeyboardCode, ms2inputservice.cpp:409, after
/// CKeyTable::IsKeyboardKey, keytable.cpp:2518: id &lt; 0x91 = KEY_TOTAL_COUNT), and every place that holds a key uses this one
/// space: the key table's ids (InitKeys makes keys 1..0xcf, keytable.cpp:622), the DefaultKey.xml keyCode attributes, the
/// KeyTable packet's key ids (SendKeysToServer, keytable.cpp:399), the quick slot keys and the client's own constants
/// (uicameraeditdialog.cpp:649-663 reads PgUp as 0x7a and PgDn as 0x7f). The enum is the DirectInput order with the gaps closed
/// (the DIK_ code of an extended key is 0x80 or more; NiInputDI8Keyboard.cpp:238-381 translates each), so it equals DIK_ only up
/// to the numpad (0x53): F11 is 0x55 (DIK 0x57), Right Ctrl 0x6b (DIK 0x9d), PgUp 0x7a (DIK 0xc9). Ids 0x91 and above are game pad
/// and mouse keys (IsGamepadKey, IsMouseButtonKey, keytable.cpp:2536,2527) and are not keyboard keys.
/// The table is NiInputKeyboard.h:25-175 in order; the second column is the physical key the id means, as the name of a Godot
/// Key member (the client side maps it to Key), null for a key Godot has no physical code for and for an id the key table gives no
/// key (string/kr/keyname.xml has no row for it: Num Lock, F13..F15, the media and browser keys).
/// </summary>
public static class KeyboardKeys
{
    /// <summary>KEY_TOTAL_COUNT (NiInputKeyboard.h:174): the keyboard ids are 0 (no key) up to this, exclusive.</summary>
    public const int Count = 0x91;

    static readonly (string Ni, string Physical)[] Keys =
    {
        /* 0x00 */ ("KEY_NOKEY", null),
        /* 0x01 */ ("KEY_ESCAPE", "Escape"),
        /* 0x02 */ ("KEY_1", "Key1"),
        /* 0x03 */ ("KEY_2", "Key2"),
        /* 0x04 */ ("KEY_3", "Key3"),
        /* 0x05 */ ("KEY_4", "Key4"),
        /* 0x06 */ ("KEY_5", "Key5"),
        /* 0x07 */ ("KEY_6", "Key6"),
        /* 0x08 */ ("KEY_7", "Key7"),
        /* 0x09 */ ("KEY_8", "Key8"),
        /* 0x0a */ ("KEY_9", "Key9"),
        /* 0x0b */ ("KEY_0", "Key0"),
        /* 0x0c */ ("KEY_MINUS", "Minus"),
        /* 0x0d */ ("KEY_EQUALS", "Equal"),
        /* 0x0e */ ("KEY_BACK", "Backspace"),
        /* 0x0f */ ("KEY_TAB", "Tab"),
        /* 0x10 */ ("KEY_Q", "Q"),
        /* 0x11 */ ("KEY_W", "W"),
        /* 0x12 */ ("KEY_E", "E"),
        /* 0x13 */ ("KEY_R", "R"),
        /* 0x14 */ ("KEY_T", "T"),
        /* 0x15 */ ("KEY_Y", "Y"),
        /* 0x16 */ ("KEY_U", "U"),
        /* 0x17 */ ("KEY_I", "I"),
        /* 0x18 */ ("KEY_O", "O"),
        /* 0x19 */ ("KEY_P", "P"),
        /* 0x1a */ ("KEY_LBRACKET", "Bracketleft"),
        /* 0x1b */ ("KEY_RBRACKET", "Bracketright"),
        /* 0x1c */ ("KEY_RETURN", "Enter"),
        /* 0x1d */ ("KEY_LCONTROL", "Ctrl"),
        /* 0x1e */ ("KEY_A", "A"),
        /* 0x1f */ ("KEY_S", "S"),
        /* 0x20 */ ("KEY_D", "D"),
        /* 0x21 */ ("KEY_F", "F"),
        /* 0x22 */ ("KEY_G", "G"),
        /* 0x23 */ ("KEY_H", "H"),
        /* 0x24 */ ("KEY_J", "J"),
        /* 0x25 */ ("KEY_K", "K"),
        /* 0x26 */ ("KEY_L", "L"),
        /* 0x27 */ ("KEY_SEMICOLON", "Semicolon"),
        /* 0x28 */ ("KEY_APOSTROPHE", "Apostrophe"),
        /* 0x29 */ ("KEY_GRAVE", "Quoteleft"),
        /* 0x2a */ ("KEY_LSHIFT", "Shift"),
        /* 0x2b */ ("KEY_BACKSLASH", "Backslash"),
        /* 0x2c */ ("KEY_Z", "Z"),
        /* 0x2d */ ("KEY_X", "X"),
        /* 0x2e */ ("KEY_C", "C"),
        /* 0x2f */ ("KEY_V", "V"),
        /* 0x30 */ ("KEY_B", "B"),
        /* 0x31 */ ("KEY_N", "N"),
        /* 0x32 */ ("KEY_M", "M"),
        /* 0x33 */ ("KEY_COMMA", "Comma"),
        /* 0x34 */ ("KEY_PERIOD", "Period"),
        /* 0x35 */ ("KEY_SLASH", "Slash"),
        /* 0x36 */ ("KEY_RSHIFT", "Shift"),
        /* 0x37 */ ("KEY_MULTIPLY", "KpMultiply"),
        /* 0x38 */ ("KEY_LMENU", "Alt"),
        /* 0x39 */ ("KEY_SPACE", "Space"),
        /* 0x3a */ ("KEY_CAPITAL", "Capslock"),
        /* 0x3b */ ("KEY_F1", "F1"),
        /* 0x3c */ ("KEY_F2", "F2"),
        /* 0x3d */ ("KEY_F3", "F3"),
        /* 0x3e */ ("KEY_F4", "F4"),
        /* 0x3f */ ("KEY_F5", "F5"),
        /* 0x40 */ ("KEY_F6", "F6"),
        /* 0x41 */ ("KEY_F7", "F7"),
        /* 0x42 */ ("KEY_F8", "F8"),
        /* 0x43 */ ("KEY_F9", "F9"),
        /* 0x44 */ ("KEY_F10", "F10"),
        /* 0x45 */ ("KEY_NUMLOCK", null),
        /* 0x46 */ ("KEY_SCROLL", "Scrolllock"),
        /* 0x47 */ ("KEY_NUMPAD7", "Kp7"),
        /* 0x48 */ ("KEY_NUMPAD8", "Kp8"),
        /* 0x49 */ ("KEY_NUMPAD9", "Kp9"),
        /* 0x4a */ ("KEY_SUBTRACT", "KpSubtract"),
        /* 0x4b */ ("KEY_NUMPAD4", "Kp4"),
        /* 0x4c */ ("KEY_NUMPAD5", "Kp5"),
        /* 0x4d */ ("KEY_NUMPAD6", "Kp6"),
        /* 0x4e */ ("KEY_ADD", "KpAdd"),
        /* 0x4f */ ("KEY_NUMPAD1", "Kp1"),
        /* 0x50 */ ("KEY_NUMPAD2", "Kp2"),
        /* 0x51 */ ("KEY_NUMPAD3", "Kp3"),
        /* 0x52 */ ("KEY_NUMPAD0", "Kp0"),
        /* 0x53 */ ("KEY_DECIMAL", "KpPeriod"),
        /* 0x54 */ ("KEY_OEM_102", null),
        /* 0x55 */ ("KEY_F11", "F11"),
        /* 0x56 */ ("KEY_F12", "F12"),
        /* 0x57 */ ("KEY_F13", null),
        /* 0x58 */ ("KEY_F14", null),
        /* 0x59 */ ("KEY_F15", null),
        /* 0x5a */ ("KEY_KANA", null),
        /* 0x5b */ ("KEY_ABNT_C1", null),
        /* 0x5c */ ("KEY_CONVERT", null),
        /* 0x5d */ ("KEY_NOCONVERT", null),
        /* 0x5e */ ("KEY_YEN", null),
        /* 0x5f */ ("KEY_ABNT_C2", null),
        /* 0x60 */ ("KEY_NUMPADEQUALS", null),
        /* 0x61 */ ("KEY_PREVTRACK", null),
        /* 0x62 */ ("KEY_AT", null),
        /* 0x63 */ ("KEY_COLON", null),
        /* 0x64 */ ("KEY_UNDERLINE", null),
        /* 0x65 */ ("KEY_KANJI", null),
        /* 0x66 */ ("KEY_STOP", null),
        /* 0x67 */ ("KEY_AX", null),
        /* 0x68 */ ("KEY_UNLABELED", null),
        /* 0x69 */ ("KEY_NEXTTRACK", null),
        /* 0x6a */ ("KEY_NUMPADENTER", "KpEnter"),
        /* 0x6b */ ("KEY_RCONTROL", "Ctrl"),
        /* 0x6c */ ("KEY_MUTE", null),
        /* 0x6d */ ("KEY_CALCULATOR", null),
        /* 0x6e */ ("KEY_PLAYPAUSE", null),
        /* 0x6f */ ("KEY_MEDIASTOP", null),
        /* 0x70 */ ("KEY_VOLUMEDOWN", null),
        /* 0x71 */ ("KEY_VOLUMEUP", null),
        /* 0x72 */ ("KEY_WEBHOME", null),
        /* 0x73 */ ("KEY_NUMPADCOMMA", null),
        /* 0x74 */ ("KEY_DIVIDE", "KpDivide"),
        /* 0x75 */ ("KEY_SYSRQ", "Print"),
        /* 0x76 */ ("KEY_RMENU", "Alt"),
        /* 0x77 */ ("KEY_PAUSE", "Pause"),
        /* 0x78 */ ("KEY_HOME", "Home"),
        /* 0x79 */ ("KEY_UP", "Up"),
        /* 0x7a */ ("KEY_PRIOR", "Pageup"),
        /* 0x7b */ ("KEY_LEFT", "Left"),
        /* 0x7c */ ("KEY_RIGHT", "Right"),
        /* 0x7d */ ("KEY_END", "End"),
        /* 0x7e */ ("KEY_DOWN", "Down"),
        /* 0x7f */ ("KEY_NEXT", "Pagedown"),
        /* 0x80 */ ("KEY_INSERT", "Insert"),
        /* 0x81 */ ("KEY_DELETE", "Delete"),
        /* 0x82 */ ("KEY_LWIN", "Meta"),
        /* 0x83 */ ("KEY_RWIN", "Meta"),
        /* 0x84 */ ("KEY_APPS", null),
        /* 0x85 */ ("KEY_POWER", null),
        /* 0x86 */ ("KEY_SLEEP", null),
        /* 0x87 */ ("KEY_WAKE", null),
        /* 0x88 */ ("KEY_WEBSEARCH", null),
        /* 0x89 */ ("KEY_WEBFAVORITES", null),
        /* 0x8a */ ("KEY_WEBREFRESH", null),
        /* 0x8b */ ("KEY_WEBSTOP", null),
        /* 0x8c */ ("KEY_WEBFORWARD", null),
        /* 0x8d */ ("KEY_WEBBACK", null),
        /* 0x8e */ ("KEY_MYCOMPUTER", null),
        /* 0x8f */ ("KEY_MAIL", null),
        /* 0x90 */ ("KEY_MEDIASELECT", null),
    };

    /// <summary>The NiInputKeyboard::KeyCode name of a keyboard key id (KEY_ESCAPE, ...), null outside 0..<see cref="Count"/>.</summary>
    public static string NiName(int id) => (uint)id < (uint)Keys.Length ? Keys[id].Ni : null;

    /// <summary>The Godot Key member name of the physical key a keyboard key id means (Left and Right Ctrl, Shift, Alt and Win share
    /// Godot's one code); null for no key, for a mouse or game pad id and for a key Godot has no code for.</summary>
    public static string PhysicalKeyName(int id) => (uint)id < (uint)Keys.Length ? Keys[id].Physical : null;

    /// <summary>The PC keyboard's scan code of a key id, with 0xe000 for an extended key: what the DIK_ code says (0x80 or more for an
    /// extended key), with the gaps this table closes. 0 for a key without a physical key here and for Pause, which has a code of its own kind.</summary>
    public static int ScanCode(int id) => PhysicalKeyName(id) == null ? 0 : id switch
    {
        <= 0x53 => id,
        0x55 or 0x56 => id + 2,                 // F11, F12
        0x6a or 0x6b => id - 0x4e + 0xe000,     // Num Enter, Right Ctrl
        0x74 => 0xe035,
        0x75 => 0xe037,
        0x76 => 0xe038,
        >= 0x78 and <= 0x7a => id - 0x31 + 0xe000,      // Home, Up, Page Up
        0x7b => 0xe04b,
        0x7c => 0xe04d,
        >= 0x7d and <= 0x81 => id - 0x2e + 0xe000,      // End, Down, Page Down, Insert, Delete
        0x82 or 0x83 => id - 0x27 + 0xe000,     // the Windows keys
        _ => 0,
    };

    /// <summary>Windows' virtual key of a numpad digit or point while Num Lock is on (VK_NUMPAD0..9, VK_DECIMAL), 0 for any other id: its
    /// scan code alone means the arrow or the page key.</summary>
    public static int WindowsNumpadKey(int id) => PhysicalKeyName(id) is not { } name ? 0
        : name == "KpPeriod" ? 0x6e : name.Length == 3 && name.StartsWith("Kp") ? 0x60 + (name[2] - '0') : 0;

    /// <summary>The other side's id of a key with a left and a right id (KEY_LCONTROL 0x1d and KEY_RCONTROL 0x6b, KEY_LSHIFT 0x2a and
    /// KEY_RSHIFT 0x36, KEY_LMENU 0x38 and KEY_RMENU 0x76, KEY_LWIN 0x82 and KEY_RWIN 0x83: the ids that share one physical key),
    /// 0 for any other id.</summary>
    public static int OtherSideOf(int id) => (uint)id < (uint)OtherSide.Length ? OtherSide[id] : 0;

    static readonly int[] OtherSide = PairSides();

    static int[] PairSides()
    {
        var other = new int[Keys.Length];
        for (int a = 1; a < Keys.Length; a++)
            for (int b = 1; b < Keys.Length; b++)
                if (a != b && Keys[a].Physical != null && Keys[a].Physical == Keys[b].Physical) other[a] = b;
        return other;
    }
}
