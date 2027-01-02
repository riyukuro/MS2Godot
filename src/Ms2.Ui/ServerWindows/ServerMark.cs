namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The client's own sign on everything a server drew: two stacked server boxes on a dark ground, at the same place beside the cross. Its words
/// say whose window it is. A press on it asks the server nothing. Windows, panels and movies of a server all take it from here.
/// </summary>
public static class ServerMark
{
    /// <summary>"MS2Godot never asks for your login password ..." and "This sign means: from the server."</summary>
    public const string NeverKey = "$s_ms2godot_server_window_never", MeansKey = "$s_ms2godot_server_window_sign";

    /// <summary>Its size in a window with a mouse, which is the cross's, and the room between the two.</summary>
    public const double Wide = 26, High = 27, Apart = 4;
    /// <summary>The side of the square its two boxes stand in, in a window with a mouse.</summary>
    public const double Side = 14;
    /// <summary>The colour of its edge and its boxes, and of all the client's own words about a server; and its ground.</summary>
    public const uint Color = 0x8fc8ff, Ground = 0x10151d;

    /// <summary>The boxes, as parts of the square: both as wide as it, each with a dot near its left end.</summary>
    public const double BoxHigh = 0.43, DotX = 0.24, DotRadius = 0.09;
    /// <summary>The top of a box, 0 the upper one.</summary>
    public static double BoxY(int box) => box * (1 - BoxHigh);

    /// <summary>How long the bubble that explains the sign stays, in seconds.</summary>
    public const double BubbleTime = 6;

    /// <summary>What the sign says when it is asked: whose window this is, and what the client never does.</summary>
    public static string Words(Func<string, string> words, string server) => ServerWindowView.FromLine(words, server) + "\n" + words(NeverKey);
}

/// <summary>The bubble at the sign of the first window a server opens. It is no part of the window: a press there is for what lies under it.</summary>
public sealed class ServerMarkBubble
{
    /// <summary>Whether the player has not seen the sign of this server explained yet.</summary>
    public Func<bool> IsNew = static () => false;
    /// <summary>It was there and is gone: not again for this server.</summary>
    public Action Seen = static () => { };

    /// <summary>A press so soon after it came was not by somebody who read it: the next window has it again.</summary>
    const double ReadTime = 1;

    bool asked;
    double came, ends = double.NaN, now;

    public bool Shows => !double.IsNaN(ends);

    /// <summary>Another window is there: it may be another server's.</summary>
    public void Another() => asked = false;

    /// <summary>A window without the sign took the place of the one it explained: it goes, and the next window of the server has it again. True when it was there.</summary>
    public bool Leave()
    {
        bool shown = Shows;
        ends = double.NaN;
        return shown;
    }

    /// <summary>A press anywhere ends it, after the press itself was taken.</summary>
    public void Press()
    {
        if (!Shows || ends < came) return;
        ends = double.NegativeInfinity;
        if (now - came >= ReadTime) Seen();
    }

    /// <summary>Each frame the window is in the picture; true when it came or went.</summary>
    public bool Tick(double at)
    {
        now = at;
        if (!asked)
        {
            asked = true;
            if (Shows || !IsNew()) return false;
            (came, ends) = (now, now + ServerMark.BubbleTime);
            return true;
        }
        if (!(now >= ends)) return false;
        bool read = ends >= came;
        ends = double.NaN;
        if (read) Seen();
        return true;
    }
}
