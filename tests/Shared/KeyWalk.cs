using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Ui.Skills;

namespace Ms2.Tests;

/// <summary>
/// The text keys a sequence's clock passes in one frame, as the engine's event tracks tell them: after <c>after</c> and up to
/// <c>upTo</c>, in the order of their times, keys of one time as the sequence lists them. The tests that drive a cast without the
/// engine feed its rules with these. The tracks themselves are tested in the engine (game/tests/native_events.tscn).
/// </summary>
internal static class KeyWalk
{
    /// <summary>A sequence that was just activated: a key at 0 is still to come.</summary>
    public const double FromStart = -1;

    public static bool Crossed(double after, double upTo, double time) => after < time && time <= upTo;

    public static IEnumerable<(double time, string text)> Between(IEnumerable<(double time, string text)> keys, double after, double upTo) =>
        keys.Where(k => Crossed(after, upTo, k.time)).OrderBy(k => k.time);

    /// <summary>The earliest of <paramref name="times"/> (below 0 = no such key) the frame passes, or -1.</summary>
    public static double Next(double after, double upTo, params double[] times)
    {
        double t = -1;
        foreach (double k in times)
            if (k >= 0 && Crossed(after, upTo, k) && (t < 0 || k < t)) t = k;
        return t;
    }
}

/// <summary>A sequence's combo keys, each frame's handed to <see cref="SkillFollow.ComboKeys.Take"/> in the order of their times.</summary>
internal sealed class ComboKeyWalk
{
    readonly List<(float time, SkillFollow.ComboKey kind)> keys = new();

    public int Count => keys.Count;

    public void Set(IReadOnlyList<(double time, string text)> textKeys, string selfInput)
    {
        keys.Clear();
        foreach (var (t, text) in textKeys)
            if (SkillFollow.ComboKeys.Classify(text, selfInput) is { } k) Add((float)t, k);
    }

    public void Add(float t, SkillFollow.ComboKey k)
    {
        int i = keys.Count;
        while (i > 0 && keys[i - 1].time > t) i--;
        keys.Insert(i, (t, k));
    }

    static bool Crossed(float t, double after, double upTo) => t > (float)after && t <= (float)upTo;   // in float, as the keys

    /// <summary>The time of the first key the frame passes, or -1.</summary>
    public double Next(double after, double upTo)
    {
        foreach (var (t, _) in keys)
            if (Crossed(t, after, upTo)) return t;
        return -1;
    }

    /// <summary>True when one of the frame's keys chains the queued skill; <paramref name="chainKey"/> is the last that did.</summary>
    public bool Advance(ref SkillFollow.Window w, double after, double upTo, bool canChainCombo, out SkillFollow.ComboKey chainKey)
    {
        bool chain = false;
        chainKey = SkillFollow.ComboKey.Combo;
        foreach (var (t, kind) in keys)
        {
            if (!Crossed(t, after, upTo) || !SkillFollow.ComboKeys.Take(ref w, kind, canChainCombo)) continue;
            chain = true;
            chainKey = kind;
        }
        return chain;
    }

    public bool Advance(ref SkillFollow.Window w, double after, double upTo, bool canChainCombo) =>
        Advance(ref w, after, upTo, canChainCombo, out _);
}
