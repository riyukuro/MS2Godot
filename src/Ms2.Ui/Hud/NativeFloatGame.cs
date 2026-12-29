using Ms2.Avm2.Flash;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The float game's window as the engine draws it: the water with the goal, the float and the key's name. What happens in it is
/// <see cref="FloatGame"/>'s; the pictures and their places are the movie's own.</summary>
public sealed class NativeFloatGame : NativeShownPart
{
    /// <summary>What the window covers around the middle of the stage, without the light around it.</summary>
    public static readonly RectD Room = new(-90, 0, 132, 196);
    /// <summary>On a phone the water is this part of the screen's height, beside the thumb that lifts the float.</summary>
    const double PhoneHigh = .45;

    public readonly FloatGame Game;
    public readonly string Key;

    public NativeFloatGame(UiHost host, object clip, int sizeClass, int rank, string key) : base(host, clip) =>
        (Game, Key) = (new FloatGame(sizeClass, rank), key ?? "");

    /// <summary>The name of the key is written beside the water; fingers have none.</summary>
    public bool ShowsKey { get; private set; } = true;

    public void ShowKey(bool on)
    {
        if (on == ShowsKey) return;
        ShowsKey = on;
        Mark();
    }

    public static NativePartHost NewHost(UiController c) => HostOf(c, Room);

    /// <summary>Where a phone draws the stage: larger than a PC, about the same point of the screen's middle.</summary>
    public static FitPlace OnPhone(float width, float height, float pcScale, double x, double y)
    {
        float s = Math.Max(pcScale, (float)(height * PhoneHigh / Room.H));
        return new FitPlace(s, MathF.Round(width / 2 - (float)x * s), MathF.Round((height - (float)Room.H * s) / 2 - (float)y * s));
    }
}
