using System.Collections.Generic;

namespace Ms2.Formats.Model;

/// <summary>Where a sequence's keys are, for a reader that plays them from the file itself (the engine's): the file, and the
/// sequence of a kf by name or the transform controllers of a nif.</summary>
public sealed class KfSource
{
    public byte[] File;
    /// <summary>The sequence asked for (null: the first), as <see cref="KfAnimation.Load"/> picks it.</summary>
    public string Sequence;
    /// <summary>A nif's own controllers by the node each moves (<see cref="KfAnimation.FromControllers"/>); null for a kf.</summary>
    public Dictionary<string, KfController> Controllers;
}

/// <summary>
/// How a nif's transform controller runs in the clip of all of them: its interpolator's block, and the time its keys are read at,
/// <paramref name="Offset"/> + <paramref name="Scale"/> * t at second t of the clip (t held at <paramref name="Limit"/> when that is
/// above 0). <paramref name="Cycle"/> 0 loops that time between <paramref name="Begin"/> and <paramref name="End"/>, 1 runs it back
/// and forth, 2 holds it there, -1 leaves it as it is.
/// </summary>
public readonly record struct KfController(int Interpolator, double Offset, double Scale, double Begin, double End, double Limit, int Cycle);
