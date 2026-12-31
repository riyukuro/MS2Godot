namespace Ms2.Formats.Options;

/// <summary>
/// A key together with held Ctrl, Shift or Alt keys as one bindable key (our own addition: the client's key table knows single keys
/// only, and its few fixed combinations, such as left Ctrl+T, are read by hand in UISceneGame::vfunc_13). Only our own actions take
/// one (<see cref="IKeyTable.TakesCombo"/>), such as undo and redo while building. The id is the modifiers' bits over the key's
/// client id, 0x100 to 0x7ff: past the single keys (1..0xcf) and below the game pad's combine keys (0xf00000), so it never names a
/// key of the server's table and never goes to it.
/// </summary>
public static class KeyCombo
{
    const int CtrlBit = 0x100, ShiftBit = 0x200, AltBit = 0x400, KeyMask = 0xff, End = 0x800;
    /// <summary>KEY_TOTAL_COUNT (NiInputKeyboard.h:174): a combination is made with a keyboard key, no pad, wheel or mouse key.</summary>
    const int KeyboardEnd = 0x91;

    /// <summary>The id of a key pressed with these modifiers held; 0 without a modifier, for a modifier itself and for a key that is
    /// not on the keyboard.</summary>
    public static int Of(bool ctrl, bool shift, bool alt, int key)
    {
        int bits = (ctrl ? CtrlBit : 0) | (shift ? ShiftBit : 0) | (alt ? AltBit : 0);
        return bits == 0 || key <= 0 || key >= KeyboardEnd || WheelKeys.IsModifierKey(key) ? 0 : bits | key;
    }

    /// <summary>The id is a combination <see cref="Of"/> makes.</summary>
    public static bool IsCombo(int id) =>
        id > KeyMask && id < End && Of((id & CtrlBit) != 0, (id & ShiftBit) != 0, (id & AltBit) != 0, id & KeyMask) == id;

    /// <summary>The client id of the key that is pressed with the modifiers.</summary>
    public static int KeyOf(int id) => id & KeyMask;

    /// <summary>"Ctrl+Shift+Z": the modifiers in the order the wheel keys name them, then the letter the combination goes by, or the
    /// key's own name for any other key. The key names of some languages are those of their keyboard (the German ones call the key of
    /// Z "Y"), but a combination is where the player's keyboard has the letter, on every keyboard.</summary>
    public static string Name(int id, string keyName) =>
        ((id & CtrlBit) != 0 ? "Ctrl+" : "") + ((id & ShiftBit) != 0 ? "Shift+" : "") + ((id & AltBit) != 0 ? "Alt+" : "") + (LetterOf(KeyOf(id)) ?? keyName);

    /// <summary>The letter a client key id (its place on the keyboard) stands for, null for a key that is no letter.</summary>
    static string LetterOf(int key) => key switch
    {
        >= 0x10 and <= 0x19 => "QWERTYUIOP".Substring(key - 0x10, 1),
        >= 0x1e and <= 0x26 => "ASDFGHJKL".Substring(key - 0x1e, 1),
        >= 0x2c and <= 0x32 => "ZXCVBNM".Substring(key - 0x2c, 1),
        _ => null,
    };
}
