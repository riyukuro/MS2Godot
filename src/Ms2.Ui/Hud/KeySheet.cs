using System;
using System.Collections.Generic;

namespace Ms2.Ui.Hud;

/// <summary>The colour of a key on the key sheet. <see cref="None"/> is the dark key without a letter.</summary>
public enum KeyGroup { None, Menu, Function, Slot, Action }

/// <summary>One key of the drawn keyboard: its code in the key table and the place of its cap on the sheet.</summary>
public readonly record struct KeyCap(int Key, double X, double Y, double W = KeySheet.CapSize)
{
    /// <summary>The second one of a pair (right Shift, Ctrl, Alt).</summary>
    public bool Right => Key is KeySheet.RightShift or 0x6b or 0x76;

    public bool Has(double x, double y) => x >= X && x < X + W && y >= Y && y < Y + KeySheet.CapSize;
}

/// <summary>
/// The four pictures the key guide shows and what stands where on them. The picture of a sheet holds the whole keyboard with the
/// keys of the game's own key file in their colours; only the letters and captions are texts. The places are measured on the pictures
/// (component_v1, the same in both versions of the game); they are in the units of the sheet.
/// </summary>
public static class KeySheet
{
    public const double Width = 1208, KeyHeight = 453, PadHeight = 663, CapSize = 44;

    /// <summary>Escape, which opens the menu whatever the key table says; the right Shift key; the keys of a pad.</summary>
    public const int Escape = 1, RightShift = 0x36, FirstPadKey = 146, LastPadKey = 170;

    /// <summary>The soft black edge around a coloured cap.</summary>
    public const double CapEdge = 2;

    public const string Keyboard = "export_keyboard_guide", Mouse = "export_mouse_guide", Xbox = "export_xbox_guide",
        DualShock = "export_dualshock_guide";

    public static readonly string[] All = [Keyboard, Mouse, Xbox, DualShock];

    /// <summary>Where the letter and the word stand on a cap.</summary>
    public const double LetterX = 3, LetterY = 2, WordX = -1, WordY = 12;

    /// <summary>The sheet for a device name of the option window.</summary>
    public static string Of(string device) => device switch
    {
        "mouse" => Mouse,
        "xbox" or "steam" => Xbox,
        "dualshock" => DualShock,
        _ => Keyboard,
    };

    /// <summary>The key file a sheet was drawn from.</summary>
    public static string FileOf(string sheet) => sheet switch
    {
        Mouse => KeyTable.DefaultMouseControlKeyPath,
        Xbox => KeyTable.DefaultXboxKeyPath,
        DualShock => KeyTable.DefaultPsKeyPath,
        _ => KeyTable.DefaultKeyPath,
    };

    public static bool IsPad(string sheet) => sheet is Xbox or DualShock;

    public static double HeightOf(string sheet) => IsPad(sheet) ? PadHeight : KeyHeight;

    const double Functions = 81, Digits = 162, Upper = 212, Home = 262, Lower = 312, Bottom = 362;

    /// <summary>Every key of the drawn keyboard that has a place in the key table.</summary>
    public static readonly KeyCap[] Caps =
    [
        new(1, 45, Functions), new(59, 125, Functions), new(60, 175, Functions), new(61, 225, Functions), new(62, 275, Functions),
        new(63, 356, Functions), new(64, 406, Functions), new(65, 456, Functions), new(66, 506, Functions), new(67, 586, Functions),
        new(68, 636, Functions), new(85, 686, Functions), new(86, 736, Functions), new(117, 821, Functions),

        new(41, 45, Digits), new(2, 95, Digits), new(3, 145, Digits), new(4, 195, Digits), new(5, 245, Digits), new(6, 295, Digits),
        new(7, 345, Digits), new(8, 395, Digits), new(9, 445, Digits), new(10, 495, Digits), new(11, 545, Digits), new(12, 595, Digits),
        new(13, 645, Digits), new(14, 695, Digits, 85), new(128, 821, Digits), new(120, 871, Digits), new(122, 921, Digits),

        new(15, 45, Upper, 69), new(16, 120, Upper), new(17, 170, Upper), new(18, 220, Upper), new(19, 270, Upper), new(20, 320, Upper),
        new(21, 370, Upper), new(22, 420, Upper), new(23, 471, Upper - 1), new(24, 520, Upper), new(25, 570, Upper - 1), new(26, 620, Upper),
        new(27, 670, Upper), new(43, 720, Upper, 60), new(129, 821, Upper), new(125, 871, Upper), new(127, 921, Upper),

        new(58, 45, Home, 92), new(30, 143, Home), new(31, 193, Home), new(32, 243, Home), new(33, 293, Home), new(34, 343, Home),
        new(35, 393, Home), new(36, 443, Home), new(37, 493, Home), new(38, 543, Home), new(39, 593, Home), new(40, 643, Home),
        new(28, 697, Home, 83),

        new(42, 45, Lower, 113), new(44, 164, Lower), new(45, 214, Lower), new(46, 264, Lower), new(47, 314, Lower), new(48, 364, Lower),
        new(49, 414, Lower), new(50, 464, Lower), new(51, 514, Lower), new(52, 564, Lower), new(53, 614, Lower), new(54, 664, Lower, 116),
        new(121, 871, Lower),

        new(29, 45, Bottom, 66), new(56, 174, Bottom, 66), new(57, 246, Bottom, 275), new(118, 526, Bottom, 51), new(107, 714, Bottom, 66),
        new(123, 821, Bottom), new(126, 871, Bottom), new(124, 921, Bottom),
    ];

    /// <summary>The cap a point of the sheet lies in, -1 beside the keys.</summary>
    public static int CapAt(double x, double y)
    {
        for (int i = 0; i < Caps.Length; i++)
            if (Caps[i].Has(x, y)) return i;
        return -1;
    }

    /// <summary>
    /// The keys a coloured cap can be cut from. A cap of a colour looks the same on every key; the dark one is the key above Tab.
    /// </summary>
    public static (double X, double Y) Donor(KeyGroup group, bool mouse) => group switch
    {
        KeyGroup.Menu => (45, Functions),
        KeyGroup.Function => (125, Functions),
        KeyGroup.Slot => (95, Digits),
        KeyGroup.Action => mouse ? (270, Upper) : (164, Lower),
        _ => (45, Digits),
    };

    /// <summary>The colour the sheet gives an action: quick slots yellow, the menus green, the emotes of the function keys white.</summary>
    public static KeyGroup GroupOf(int type, long code) => (type, code) switch
    {
        (_, 0) => KeyGroup.None,
        (1, _) or (_, >= 500001 and <= 500025) => KeyGroup.Slot,
        (_, 300015 or 300039 or >= 400000 and < 500000) => KeyGroup.Menu,
        (_, >= 90200000 and < 90300000) => KeyGroup.Function,
        _ => KeyGroup.Action,
    };

    static readonly Dictionary<long, string> Words = new()
    {
        [300003] = "z", [300033] = "ctrl", [300001] = "alt", [300002] = "space", [400001] = "i", [400005] = "k", [400007] = "l",
        [400006] = "m", [400002] = "p", [300039] = "tab", [300010] = "comma", [300005] = "period",
    };

    static readonly Dictionary<long, string> MouseWords = new()
    {
        [300003] = "r", [300033] = "ctrl", [300001] = "alt", [300002] = "f", [400001] = "i", [400005] = "k", [400007] = "l",
        [400006] = "m", [400002] = "p", [300039] = "tab", [300010] = "comma", [300005] = "period",
    };

    static readonly Dictionary<int, string> CapWords = new()
    {
        [44] = "z", [45] = "x", [46] = "c", [50] = "m", [23] = "i", [25] = "p", [37] = "k", [38] = "l", [28] = "enter", [15] = "tab",
        [29] = "ctrl", [56] = "alt", [57] = "space", [51] = "comma", [52] = "period",
    };

    static readonly Dictionary<int, string> MouseCapWords = new()
    {
        [19] = "r", [33] = "f", [50] = "m", [23] = "i", [25] = "p", [37] = "k", [38] = "l", [28] = "enter", [15] = "tab",
        [29] = "ctrl", [56] = "alt", [57] = "space", [51] = "comma", [52] = "period",
    };

    /// <summary>The word the sheet writes on a key as it was made, null for a key with its letter only.</summary>
    public static string CapWord(int key, bool mouse) => (mouse ? MouseCapWords : CapWords).TryGetValue(key, out string word)
        ? (mouse ? "$s_mouse_guide_" : "$s_keyboard_guide_") + word : null;

    /// <summary>The sheet's own word for an action, null when it has none and the key table's name is used.</summary>
    public static string WordOf(long code, bool mouse) => (mouse ? MouseWords : Words).TryGetValue(code, out string key)
        ? (mouse ? "$s_mouse_guide_" : "$s_keyboard_guide_") + key : null;

    static readonly Dictionary<string, int> PadKeys = new()
    {
        ["$s_xbox_guide_lb"] = 150, ["$s_xbox_guide_lt"] = 151, ["$s_xbox_guide_rb"] = 152, ["$s_xbox_guide_rt"] = 153,
        ["$s_xbox_guide_y"] = 154, ["$s_xbox_guide_a"] = 155, ["$s_xbox_guide_x"] = 156, ["$s_xbox_guide_b"] = 157,
        ["$s_xbox_guide_start"] = 160, ["$s_xbox_guide_back"] = 161, ["$s_xbox_guide_dup"] = 146, ["$s_xbox_guide_ddown"] = 147,
        ["$s_xbox_guide_dleft"] = 148, ["$s_xbox_guide_dright"] = 149, ["$s_xbox_guide_rup"] = 169, ["$s_xbox_guide_rdown"] = 170,
        ["$s_dualshock_guide_l1"] = 150, ["$s_dualshock_guide_l2"] = 151, ["$s_dualshock_guide_r1"] = 152,
        ["$s_dualshock_guide_r2"] = 153, ["$s_dualshock_guide_tri"] = 154, ["$s_dualshock_guide_quad"] = 155,
        ["$s_dualshock_guide_cir"] = 156, ["$s_dualshock_guide_x"] = 157, ["$s_dualshock_guide_option"] = 160,
        ["$s_dualshock_guide_share"] = 161, ["$s_dualshock_guide_dup"] = 146, ["$s_dualshock_guide_ddown"] = 147,
        ["$s_dualshock_guide_dleft"] = 148, ["$s_dualshock_guide_dright"] = 149, ["$s_dualshock_guide_rup"] = 169,
        ["$s_dualshock_guide_rdown"] = 170,
    };

    /// <summary>The pad key a caption of a pad sheet belongs to, 0 for a heading (a stick, the menu keys).</summary>
    public static int PadKeyOf(string caption) => PadKeys.GetValueOrDefault(caption ?? "");
}
