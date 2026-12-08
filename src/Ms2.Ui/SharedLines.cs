using System;
using System.Collections.Generic;

namespace Ms2.Ui;

/// <summary>
/// The laid out lines of short texts, shared between text fields: a list row recycled for another entry is given a text some row
/// showed before, and its field copies those lines instead of shaping the text again. Two generations of at most
/// <see cref="Capacity"/> texts each: a text found in the older one moves to the newer, and when the newer one is full the
/// older is dropped, so a text not shown for a while is shaped again. A taken or kept line is a copy: a field moves and
/// aligns its own lines.
/// </summary>
public sealed class SharedLines<TKey, TLine> where TKey : IEquatable<TKey>
{
    /// <summary>Texts longer than this (code points) are not shared: a long text is seldom shown again by another field.</summary>
    public const int MaxChars = 64;
    /// <summary>The texts per generation.</summary>
    public const int Capacity = 1024;

    readonly Func<TLine, TLine> copy;
    Dictionary<TKey, (TLine[] Lines, bool Hung)> young = new(), old = new();

    public SharedLines(Func<TLine, TLine> copy) => this.copy = copy;

    /// <summary>The texts kept now (both generations).</summary>
    public int Count => young.Count + old.Count;

    /// <summary>A copy of the lines kept for <paramref name="key"/> and whether a hanging space moved a break; null when none are.</summary>
    public (List<TLine> Lines, bool Hung)? Take(TKey key)
    {
        if (!young.TryGetValue(key, out var e))
        {
            if (!old.Remove(key, out e)) return null;
            Add(key, e);
        }
        var lines = new List<TLine>(e.Lines.Length);
        foreach (var l in e.Lines) lines.Add(copy(l));
        return (lines, e.Hung);
    }

    /// <summary>Keeps a copy of <paramref name="lines"/> for <paramref name="key"/>.</summary>
    public void Keep(TKey key, List<TLine> lines, bool hung)
    {
        var kept = new TLine[lines.Count];
        for (int i = 0; i < kept.Length; i++) kept[i] = copy(lines[i]);
        Add(key, (kept, hung));
    }

    void Add(TKey key, (TLine[] Lines, bool Hung) e)
    {
        if (young.Count >= Capacity && !young.ContainsKey(key))
        {
            (old, young) = (young, old);
            young.Clear();
        }
        young[key] = e;
    }

    /// <summary>Drops every kept text.</summary>
    public void Clear() { young.Clear(); old.Clear(); }
}
