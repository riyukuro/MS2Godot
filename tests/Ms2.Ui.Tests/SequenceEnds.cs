using System;
using System.Runtime.CompilerServices;
using Ms2.Net.Replay;
using Ms2.Tests;

namespace Ms2.Ui.Tests;

/// <summary>A body for <see cref="OwnStateExit"/>'s plays: it runs what the state plays (<see cref="OwnStateExit.Played"/>,
/// again at every <see cref="OwnStateExit.Plays"/>) and gives each frame whether the "end" key was passed in its step.</summary>
static class SequenceEnds
{
    sealed class Body
    {
        public Func<string, (double Length, bool Loops)?> Kf;
        public SequenceEndClock End;
        public double Now;
        public int Plays;
    }

    static readonly ConditionalWeakTable<OwnStateExit, Body> bodies = new();

    /// <summary>The body's sequences by name, "end" at the length; null for one it lacks (it plays nothing and never ends).</summary>
    public static OwnStateExit On(this OwnStateExit exit, Func<string, (double Length, bool Loops)?> kf)
    {
        bodies.GetOrCreateValue(exit).Kf = kf;
        return exit;
    }

    /// <summary>A frame: the body's step, then the state's.</summary>
    public static bool Frame(this OwnStateExit exit, double dt, int current, bool stunned = false)
    {
        var b = bodies.GetOrCreateValue(exit);
        if (exit.Played == null) b.End = SequenceEndClock.None;
        else if (exit.Plays != b.Plays)
            b.End = b.Kf?.Invoke(exit.Played) is { } kf ? SequenceEndClock.Start(b.Now, kf.Length, kf.Length, kf.Loops) : SequenceEndClock.None;
        b.Plays = exit.Plays;
        double from = b.Now;
        b.Now += dt;
        return exit.Advance(dt, current, stunned, b.End.Thrown(from, b.Now));
    }
}
