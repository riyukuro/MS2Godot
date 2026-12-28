namespace Ms2.Ui.Hud;

/// <summary>What a button with a "release" state shows. In the movies its "down" runs on into "release", and a press plays both to
/// their end whatever the mouse does meanwhile; only then the button takes the look that is due: none for a mouse that has gone, the
/// light from its start for one that has gone and come back. One that never left keeps the end of "release". A new press starts anew.</summary>
public sealed class PressPlay
{
    string due;
    bool pressed, strayed;

    /// <summary>The state to begin now for the one the button is asked to have, null = it stays with what it shows.
    /// <paramref name="plays"/>: its press is still being played.</summary>
    public string Ask(string state, bool plays)
    {
        bool anew = state == "down" && due != "down";
        due = state;
        if (anew) (pressed, strayed) = (true, false);
        else if (state == "up") strayed = true;
        if (state == "disabled") pressed = false;
        return anew || !pressed ? state : plays ? null : Ended();
    }

    /// <summary>The state to begin when a play has come to its end, null = it rests there.</summary>
    public string Ended()
    {
        if (!pressed || due == "down" || due == "over" && !strayed) return null;
        pressed = false;
        return due;
    }
}
