namespace Ms2.Ui;

/// <summary>
/// The turn of the preview character on the lobby maps (character select and character creation) by a right-button drag,
/// as UICameraEditDialog does it (uicameraeditdialog.cpp:334-356 vfunc_38 @0x1418ddcd0, :420-429 vfunc_36 @0x1418de110,
/// :400-410 vfunc_35 @0x1418de060): the right press keeps the pointer and the target's rotation z; every move sets the
/// rotation z to that rotation plus (x - pressed x) / 256 * 180 degrees, wrapped once into [0, 360]; the release only ends
/// the drag (the angle stays, no snap back). The left button, the wheel and a vertical drag do nothing. The rotation z of a
/// client entity is Godot's yaw about the up axis in the same direction (the model faces +Z at yaw 0), so a drag to the right
/// turns the face toward the drag. A new preview starts at the spawn facing again (<see cref="Reset"/>).
/// The press is gated by the scene (LobbyFieldScene.TurnPressBlocked, FUN_1418de260 @0x1418de260: the UI movie's cursor-over-UI
/// sample or a shown message box) and a double-click press starts no drag; this type only holds the angle.
/// STILL-OPEN: the client's m_bEnable is not modelled (the preview turns whenever it shows), nor the early return of a release
/// over the UI (vfunc_35 keeps the drag then), nor a left press over the UI ending a held drag (vfunc_33).
/// </summary>
public sealed class PreviewTurn
{
    /// <summary>Degrees of yaw per pixel dragged sideways: (dx / 256) * 180 (uicameraeditdialog.cpp:346).</summary>
    public const float DegreesPerPixel = 180f / 256f;

    /// <summary>Godot's MouseButton.Right.</summary>
    public const int RightButton = 2;

    float pressX, pressYaw;

    /// <summary>The right button is held since a press.</summary>
    public bool Dragging { get; private set; }

    /// <summary>The turn so far, degrees about the up axis from the spawn facing, in [0, 360] (a drag to the right adds).</summary>
    public float Yaw { get; private set; }

    /// <summary>The turn in radians, to set as the preview's yaw (Rotation.Y) in Godot.</summary>
    public float YawRadians => Yaw * (MathF.PI / 180f);

    /// <summary>A mouse button press or release at pointer x <paramref name="x"/>; only the right button starts and ends a drag.</summary>
    public void Button(int button, bool pressed, float x)
    {
        if (button != RightButton) return;
        Dragging = pressed;
        if (!pressed) return;
        pressX = x;
        pressYaw = Yaw;
    }

    /// <summary>A mouse move to pointer x <paramref name="x"/>: the new <see cref="Yaw"/>; unchanged outside a drag.</summary>
    public float Move(float x)
    {
        if (!Dragging) return Yaw;
        float z = pressYaw + (x - pressX) / 256f * 180f;
        if (z < 0f) z += 360f;
        if (360f < z) z -= 360f;
        Yaw = z;
        return z;
    }

    /// <summary>A new preview was built: facing as it spawns, no drag held.</summary>
    public void Reset()
    {
        Dragging = false;
        Yaw = 0f;
    }
}
