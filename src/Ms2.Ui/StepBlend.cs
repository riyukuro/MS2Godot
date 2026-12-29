using System.Numerics;

namespace Ms2.Ui;

/// <summary>
/// A body the physics moves in its own steps (60 a second), drawn between its last two steps, so it moves in every picture at
/// a higher frame rate too. What is drawn lags by up to one step; where the body is, and where it comes to rest, stays the
/// physics' own. The original steps its physics with the frame, so it has no such steps to hide.
/// </summary>
public struct StepBlend
{
    Vector3 before, now;
    Quaternion turnBefore, turnNow;
    ulong step;

    /// <summary>A body made at <paramref name="at"/> while the physics had done <paramref name="steps"/> steps.</summary>
    public StepBlend(ulong steps, Vector3 at, Quaternion turn)
    {
        before = now = at;
        turnBefore = turnNow = turn;
        step = steps;
    }

    /// <summary>Whether the drawn pose still changes until the next step.</summary>
    public readonly bool Moving => before != now || turnBefore != turnNow;

    /// <summary>
    /// The body's pose as the physics has it, read once a frame; <paramref name="steps"/> is the physics' step count. Returns the
    /// steps since the last read. After more than one (a frame longer than a step) the pose one step ago is taken from the line
    /// between the two reads.
    /// </summary>
    public int Read(ulong steps, Vector3 at, Quaternion turn)
    {
        if (steps <= step) return 0;
        int n = (int)Math.Min(steps - step, 1000);
        step = steps;
        float back = 1f - 1f / n;
        before = n == 1 ? now : Vector3.Lerp(now, at, back);
        turnBefore = n == 1 ? turnNow : Quaternion.Slerp(turnNow, turn, back);
        now = at;
        turnNow = turn;
        return n;
    }

    /// <summary>The drawn position; <paramref name="part"/> is the part of a step gone since the last one (0 to 1).</summary>
    public readonly Vector3 Position(double part) => before == now ? now : Vector3.Lerp(before, now, (float)Math.Clamp(part, 0, 1));

    /// <summary>The drawn turn, as <see cref="Position"/>.</summary>
    public readonly Quaternion Turn(double part) =>
        turnBefore == turnNow ? turnNow : Quaternion.Slerp(turnBefore, turnNow, (float)Math.Clamp(part, 0, 1));
}
