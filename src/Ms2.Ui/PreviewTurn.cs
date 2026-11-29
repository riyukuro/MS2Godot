namespace Ms2.Ui;

/// <summary>
/// The turn of the preview character on the lobby maps (character select) by a right-button drag, as the original client
/// shows it: yaw only, the angle follows the drag and stays where the button is let go (no snap back), the left button, the
/// wheel and a vertical drag do nothing, and a press over the dialog's window still turns it. A new preview starts
/// at the spawn facing again (<see cref="Reset"/>). STILL-OPEN: the client code that does it is not in the decompiled
/// source; the rate is measured from the running client's shots (about 0.8 degrees a pixel), not read.
/// </summary>
public sealed class PreviewTurn
{
    /// <summary>Degrees of yaw per pixel dragged sideways (measured on the restored client).</summary>
    public const float DegreesPerPixel = 0.8f;

    /// <summary>Godot's MouseButton.Right.</summary>
    public const int RightButton = 2;

    /// <summary>The right button is held since a press.</summary>
    public bool Dragging { get; private set; }

    /// <summary>The turn so far, degrees clockwise seen from above (a drag to the right adds).</summary>
    public float Yaw { get; private set; }

    /// <summary>A mouse button press or release; only the right button starts and ends a drag.</summary>
    public void Button(int button, bool pressed)
    {
        if (button == RightButton) Dragging = pressed;
    }

    /// <summary>A mouse move of <paramref name="dx"/> pixels sideways: the degrees to turn by now (0 outside a drag).</summary>
    public float Move(float dx)
    {
        if (!Dragging || dx == 0f) return 0f;
        float d = dx * DegreesPerPixel;
        Yaw += d;
        return d;
    }

    /// <summary>A new preview was built: facing as it spawns, no drag held.</summary>
    public void Reset()
    {
        Dragging = false;
        Yaw = 0f;
    }
}
