namespace Ms2.Ui.Hud;

/// <summary>A character in a window held by the mouse or a finger: the calls the avatar takes for it (<see cref="AvatarControl"/>).
/// The right button turns an unlocked character, the left one does nothing on it. The turning cursor shows for both, as in the movies.</summary>
public sealed class FigureGrip(Action<string, object[]> say)
{
    /// <summary>The button that turns the character; a finger is this one too.</summary>
    public const int Turning = 1;

    double fromX, fromY;

    /// <summary>The button that holds it; -1 for none.</summary>
    public int Button { get; private set; } = -1;
    public bool Held => Button >= 0;

    public void Take(int button, double x, double y)
    {
        Drop();
        (Button, fromX, fromY) = (button, x, y);
        say("OnAvatarMouseDown", [button]);
        CursorDelegate.Turns(true);
    }

    /// <summary>The way since the press, then the button; false when nothing holds the character.</summary>
    public bool Move(double x, double y)
    {
        if (!Held) return false;
        say("OnAvatarMouseMove", [x - fromX, y - fromY, Button]);
        return true;
    }

    public void Drop()
    {
        if (!Held) return;
        Button = -1;
        say("OnAvatarMouseUp", []);
        CursorDelegate.Turns(false);
    }

    /// <summary>A wheel turn over the character brings it nearer or takes it away.</summary>
    public void Wheel(int notches) => say("OnAvatarMouseWheel", [Math.Sign(notches)]);
}
