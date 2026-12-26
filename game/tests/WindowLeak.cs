using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>Opens and closes a window many times and compares what is there after the first few times with what is there at the end.</summary>
static class WindowLeak
{
    /// <summary>The first times fill what the HUD keeps for good (its lines of text), which is no loss.</summary>
    const int First = 25, Times = 20;

    /// <param name="made">What one open made: the window, its view, its picture. None of it may stay.</param>
    public static async Task Run(Node tree, Func<double, Task> wait, Func<Task> open, Action close, Func<object[]> made, Action<bool, string> check)
    {
        var old = new List<WeakReference>();
        (long Nodes, long Resources, long Objects, long Textures) at = default;
        Dictionary<string, int> kinds = null;
        for (int i = 0; ; i++)
        {
            close();
            await wait(0.6);
            if (i == First) (at, kinds) = (Now(), Kinds(tree));
            if (i == First + Times) break;
            await open();
            await wait(0.2);
            if (i >= First) Note(old, made);
        }
        var end = Now();
        int left = old.Count(o => o.IsAlive);
        GD.Print($"   opened {Times} times more: nodes {at.Nodes} -> {end.Nodes}, resources {at.Resources} -> {end.Resources}, objects {at.Objects} -> {end.Objects}, "
            + $"textures {at.Textures / 1024} -> {end.Textures / 1024} KB, {left} of {old.Count} are still held");
        foreach (var (kind, count) in Kinds(tree))
            if (count - kinds.GetValueOrDefault(kind) is > 3 and var more) GD.Print($"   {more} more of {kind}, the last at {last[kind].GetPath()} {(last[kind] as Label)?.Text}");
        check(end.Nodes - at.Nodes < Times / 2, $"{end.Nodes - at.Nodes} nodes stayed");
        check(end.Resources - at.Resources < Times / 2, $"{end.Resources - at.Resources} resources stayed");
        check(left < Times / 2, $"{left} closed windows are still held: " + string.Join(", ", old.Where(o => o.IsAlive).Select(o => o.Target?.GetType().Name).Distinct()));
    }

    static readonly Dictionary<string, Node> last = new();

    /// <summary>How many nodes of a kind hang under a kind of parent.</summary>
    static Dictionary<string, int> Kinds(Node tree)
    {
        var kinds = new Dictionary<string, int>();
        last.Clear();
        void Walk(Node n, string above)
        {
            foreach (var c in n.GetChildren(true))
            {
                string kind = c.GetType().Name + (c.Name.ToString() is var name && name.StartsWith('@') ? "" : " " + name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'));
                string key = above + " / " + kind;
                kinds[key] = kinds.GetValueOrDefault(key) + 1;
                last[key] = c;
                Walk(c, kind);
            }
        }
        Walk(tree, "root");
        return kinds;
    }

    static void Note(List<WeakReference> old, Func<object[]> made) => old.AddRange(made().Where(o => o != null).Select(o => new WeakReference(o)));

    static (long Nodes, long Resources, long Objects, long Textures) Now()
    {
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        return ((long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount), (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount),
            (long)Performance.GetMonitor(Performance.Monitor.ObjectCount), (long)Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed));
    }
}
