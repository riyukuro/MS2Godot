#if MS2_TESTHOOKS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ms2Godot;

/// <summary>
/// MS2_SORT_COMPARE=1: every 30th drawn frame (MS2_SORT_EVERY) the key the game makes for each blended draw (AlphaSort, CharacterAlphaSort,
/// EffectInstance.AlphaKeys) is compared with the engine's own (<see cref="NativeSort"/>) of the same frame: the difference per
/// kind of draw, and the pairs of draws the two keys put in another order.
/// </summary>
static class SortCompare
{
    readonly record struct Draw(GeometryInstance3D Node, ulong Id, float Key, string Kind, Camera3D Camera, Vector3 Eye, Vector3 Forward, int Frame);
    sealed class Sum { public long Draws, None, Off; public float Worst; public string Where; }

    static readonly List<Draw> draws = new();
    static readonly Dictionary<string, Sum> sums = new();
    static long frames, pairs, turned;
    static float worstTurn;
    static string worstPair;
    static bool hooked;
    static readonly int Every = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_SORT_EVERY"), out int n) && n > 0 ? n : 30;
    /// <summary>Two keys this near are the same number after float rounding (game units; a block is 150).</summary>
    const float Same = 0.05f;

    /// <summary>The frame about to be drawn is compared.</summary>
    public static bool Due => NativeSort.Comparing && NativeSort.On && Engine.GetFramesDrawn() % Every == 0;

    /// <summary>A draw's key as the game makes it, less what its SortingOffset puts on top.</summary>
    public static void Take(GeometryInstance3D node, float key, string kind, Camera3D camera)
    {
        if (!hooked)
        {
            // Not FramePostDraw: with a render thread that comes to the main thread late, when the next frame's steps have moved things.
            hooked = true;
            var tree = (SceneTree)Engine.GetMainLoop();
            tree.PhysicsFrame += Compare;
            tree.ProcessFrame += Compare;
        }
        var x = camera.GlobalTransform;
        draws.Add(new Draw(node, node.GetInstance().Id, key, kind, camera, x.Origin, -x.Basis.Z.Normalized(), Engine.GetFramesDrawn()));
    }

    /// <summary>MS2_SORT_LOG=1: a line for every draw whose keys differ.</summary>
    static readonly bool Log = System.Environment.GetEnvironmentVariable("MS2_SORT_LOG") == "1";

    static void Compare()
    {
        if (draws.Count == 0) return;
        // a check that asks for the keys itself (EffectInstance.AlphaKeys) has a draw in here more than once: the last is this frame's
        // (and the keys it asked for with no frame drawn since are of nothing drawn)
        int now = Engine.GetFramesDrawn();
        draws.RemoveAll(d => d.Frame == now);
        if (draws.Count == 0) return;
        var last = draws.GroupBy(d => d.Id).Select(g => g.Last()).ToArray();
        draws.Clear(); draws.AddRange(last);
        var given = new NativeSort.Given[draws.Count];
        NativeSort.Read(draws.Select(d => d.Id).ToArray(), given);
        var keys = new float[draws.Count];
        for (int i = 0; i < keys.Length; i++)
        {
            var d = draws[i];
            if (!sums.TryGetValue(d.Kind, out var s)) sums[d.Kind] = s = new Sum();
            s.Draws++;
            if (given[i].Has == 0f && Log) GD.Print($"sort differ: frame {Engine.GetFramesDrawn()} {d.Kind} {Name(d)} no bound");
            if (given[i].Has == 0f) { s.None++; keys[i] = float.NaN; s.Where ??= "no bound: " + Name(d); continue; }
            keys[i] = given[i].Key(d.Eye, d.Forward);
            float off = Math.Abs(keys[i] - d.Key);
            if (!(off <= Same + Math.Abs(d.Key) * 2e-6f))
            {
                s.Off++;
                if (Log) GD.Print($"sort differ: frame {Engine.GetFramesDrawn()} {d.Kind} {Name(d)} game {d.Key:0.###} engine {keys[i]:0.###} centre {given[i].Center} radius {given[i].Radius:0.###}");
            }
            if (!(off <= s.Worst)) { s.Worst = off; s.Where = $"{Name(d)} game {d.Key:0.###} engine {keys[i]:0.###} radius {given[i].Radius:0.###}"; }
        }
        foreach (var g in Enumerable.Range(0, keys.Length).Where(i => !float.IsNaN(keys[i])).GroupBy(i => draws[i].Camera))
        {
            var at = g.OrderBy(i => draws[i].Key).ToArray();
            for (int a = 0; a < at.Length; a++)
                for (int b = a + 1; b < at.Length; b++)
                {
                    pairs++;
                    float by = Math.Min(draws[at[b]].Key - draws[at[a]].Key, keys[at[a]] - keys[at[b]]);
                    if (by <= Same) continue;
                    turned++;
                    if (by > worstTurn) { worstTurn = by; worstPair = $"{Name(draws[at[a]])} / {Name(draws[at[b]])}"; }
                }
        }
        draws.Clear();
        if (++frames % 10 == 0 || frames < 3) Print();
    }

    static string Name(in Draw d) => GodotObject.IsInstanceValid(d.Node) && d.Node.IsInsideTree() ? d.Node.GetPath().ToString()[^Math.Min(90, d.Node.GetPath().ToString().Length)..] : "gone";

    public static void Print()
    {
        GD.Print($"sort compare: {frames} frames, {pairs} pairs, {turned} in another order (worst by {worstTurn:0.###}: {worstPair})");
        foreach (var (k, s) in sums) GD.Print($"sort compare:   {k}: {s.Draws} draws, {s.None} without a bound, {s.Off} differ, worst {s.Worst:0.####} ({s.Where})");
    }
}
#endif
