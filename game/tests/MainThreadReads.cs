using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>What the thread that made it reads from the packages until it is disposed, each entry with the callers of the read: for the
/// checks that an arrival, a cast or an effect reads no file in its frame.</summary>
sealed class MainThreadReads : PackSet.IReadWatch, IDisposable
{
    readonly int main = Environment.CurrentManagedThreadId;
    int depth;
    public readonly List<(string Entry, string Way)> All = new();

    public MainThreadReads() => PackSet.Watch = this;
    public void Dispose() { if (PackSet.Watch == this) PackSet.Watch = null; }

    public void Begin(string archive, string entry)
    {
        if (Environment.CurrentManagedThreadId != main || depth++ > 0) return;
        var way = string.Join(" < ", new StackTrace(2, false).GetFrames().Select(static f => f.GetMethod()).Where(static m => m?.DeclaringType != null)
            .Select(static m => $"{m.DeclaringType.Name}.{m.Name}").Where(static n => !n.StartsWith("PackSet.", StringComparison.Ordinal)).Distinct().Take(10));
        All.Add((archive + "/" + entry, way));
    }

    public void End() { if (Environment.CurrentManagedThreadId == main) depth--; }

    /// <summary>The reads whose entry none of <paramref name="allowed"/> is part of.</summary>
    public List<string> Except(params string[] allowed) =>
        All.Where(r => !allowed.Any(a => r.Entry.Contains(a, StringComparison.OrdinalIgnoreCase))).Select(static r => $"{r.Entry} ({r.Way})").ToList();
}
