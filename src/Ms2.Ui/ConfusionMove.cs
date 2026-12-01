using System.Numerics;

namespace Ms2.Ui;

/// <summary>
/// The confusion of the own player's move: AdditionalCliList::FUN_140970a40 (@0x140970a40, additionalcli_2.cpp:569), the
/// list's m_motion.m_nConfusionMove (<see cref="Skills.AdditionalBuffList.ConfusionMove"/>). Unk_PCMove asks it of its owner,
/// or of the rider when the owner is a ridee (unit_141682f80.cpp:342-349), so a mount moves by its rider's confusion. Only the
/// own player's move reads it: another player moves by its sync records and an npc by the server, so neither is turned.
/// <list type="bullet">
/// <item>GetMoveDirection (@0x141683290, :350, :380-381) turns the final direction, after the keys, the click move and the pad;</item>
/// <item>GetPressedMoveDirection (@0x1416836d0, :417-418) turns the axes pressed this frame;</item>
/// <item>UpdateMoveDirection (@0x141683a90, :486-488) turns the held diagonal m_dir;</item>
/// <item>CMouseController::FUN_140ad3040 (@0x140ad3040, mousecontroller.cpp:734) measures the click move's give-up distance to the
/// click point mirrored through the player (m_vDir, SetClickPoint @0x140ad4000) instead of the click point (m_vDown).</item>
/// </list>
/// Not like the client: UpdateMoveDirection runs once a frame and turns m_dir on every call, so while confused a held diagonal
/// flips back and forth each frame of its 50 ms hold. Here the held diagonal is the turned one for the whole hold (it is taken
/// from the turned input), so the player does not step back and forth for those frames.
/// </summary>
public static class ConfusionMove
{
    /// <summary>The own player's list's FUN_140970a40; false without a list. The game sets it.</summary>
    public static Func<bool> Own = () => false;

    /// <summary>The move input (x right, y forward, camera relative) as Unk_PCMove gives it: turned around while confused.</summary>
    public static Vector2 Apply(Vector2 input, bool confused) => confused ? -input : input;

    /// <summary>Unk_PCMove::FUN_141683900 (unit_141682f80.cpp:426-436), the input a cast aims by: the keys (GetMoveDirection,
    /// turned while confused, :380-381), else the held diagonal <paramref name="heldDiagonal"/> while
    /// <paramref name="diagonalHeld"/> (m_dir, turned once by UpdateMoveDirection, :486-488: here it is taken from the turned
    /// input, so it is not turned again), else the click move (GetMoveDirection again, turned).</summary>
    public static Vector2 AimInput(Vector2 keys, bool diagonalHeld, Vector2 heldDiagonal, Vector2 click, bool confused)
    {
        if (keys != Vector2.Zero) return Apply(keys, confused);
        if (diagonalHeld && heldDiagonal != Vector2.Zero) return heldDiagonal;
        return Apply(click, confused);
    }

    /// <summary>CMouseController::SetClickPoint (@0x140ad4000, mousecontroller.cpp:985-991): m_vDir, the player's position plus
    /// the ground offset from the click point to the player (the click point mirrored through the player, on the ground
    /// plane). Plane coordinates: (x, y) of the client, (x, z) of Godot.</summary>
    public static Vector2 MirroredClickPoint(Vector2 player, Vector2 clickPoint) => player + (player - clickPoint);

    /// <summary>FUN_140ad3040 (mousecontroller.cpp:734): the point the give-up distance is measured to: the mirrored point
    /// while confused, else the click point.</summary>
    public static Vector2 GiveUpTarget(Vector2 clickPoint, Vector2 mirrored, bool confused) => confused ? mirrored : clickPoint;
}
