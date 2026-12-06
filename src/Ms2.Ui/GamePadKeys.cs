namespace Ms2.Ui;

/// <summary>
/// The key table ids of the game pad's buttons. MS2InputService::GetGamePadButtonIndex (@0x140d8b300, ms2inputservice.cpp:427-435)
/// reads key 0x92..0xa1 as NiInputGamePad::Button (key - 0x92), in the enum's order (NiInputGamePad.h: NIGP_LUP 0, LDOWN, LLEFT,
/// LRIGHT, L1, L2, R1, R2, RUP, RDOWN, RLEFT, RRIGHT, A (left stick press), B (right stick press), START, SELECT 15); the left
/// cluster is the d-pad and the right cluster the face buttons. Godot reports a pad's buttons in SDL's positional layout, so
/// each button maps to the slot at the same place: the south face button is RDOWN (0x9b), the north RUP (0x9a).
/// RemapPadButtonForDualShock (@0x140d8c150) swaps six slots for pad kind 2, where DirectInput reports a DualShock's raw
/// button order; SDL already reports that pad in the positional layout, so the swap has no counterpart here.
/// L2 and R2 (0x97, 0x99) are axes in Godot (JoyAxis.TriggerLeft/Right), not buttons, and have no key here.
/// </summary>
public static class GamePadKeys
{
    public const int DpadUp = 0x92, DpadDown = 0x93, DpadLeft = 0x94, DpadRight = 0x95;
    public const int L1 = 0x96, L2 = 0x97, R1 = 0x98, R2 = 0x99;
    public const int North = 0x9a, South = 0x9b, West = 0x9c, East = 0x9d;
    public const int LeftStick = 0x9e, RightStick = 0x9f, Start = 0xa0, Select = 0xa1;

    /// <summary>The key id of Godot's JoyButton <paramref name="button"/> (SDL order: A 0, B 1, X 2, Y 3, Back 4, Guide 5, Start 6,
    /// LeftStick 7, RightStick 8, LeftShoulder 9, RightShoulder 10, DpadUp 11 .. DpadRight 14); 0 for a button the client has
    /// no slot for (Guide, Misc1, the paddles, the touchpad).</summary>
    public static int KeyOfButton(int button) => button switch
    {
        0 => South,
        1 => East,
        2 => West,
        3 => North,
        4 => Select,
        6 => Start,
        7 => LeftStick,
        8 => RightStick,
        9 => L1,
        10 => R1,
        11 => DpadUp,
        12 => DpadDown,
        13 => DpadLeft,
        14 => DpadRight,
        _ => 0,
    };
}
