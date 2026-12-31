using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/effect_leader_cost.tscn, headless) of what an item's rarity effect costs when a further leader of it
/// starts (SharedEffects), which happens in the frame an item comes to rest at another moment of the loop than the ones before.
/// The first leader is made behind the loading screen; one after it must draw through the same shaders and not read their texts
/// out of the engine again: that was 0.2 to 0.6 MB and 2 to 4 ms of the frame. Quits with 0 when all hold, else 1.
/// </summary>
public partial class EffectLeaderCostCheck : Node3D
{
    /// <summary>What a further leader may allocate. The leaders that read the texts again took 192,000 to 568,000, those that do not 8,000 to 44,000.</summary>
    const long Cap = 100_000;

    public override void _Ready()
    {
        var fails = new List<string>();
        var packs = PackSet.Shared(Settings.DataDir);
        var table = new Ms2.Formats.World.ItemDropTable(packs);
        var effects = Enumerable.Range(0, 12).Select(table.GradeEffect).Where(static e => !string.IsNullOrEmpty(e)).Distinct().ToArray();
        var body = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0, Position = new Vector3(0, -5, 0) };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(6000, 10, 6000) } });
        AddChild(body);
        var service = new RegionSkills(packs, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs)) { ProcessMode = ProcessModeEnum.Disabled };
        AddChild(service);
        var fx = service.Shared;
        int further = 0;
        var seen = new HashSet<EffectInstance>();
        foreach (var effect in effects)
        {
            _ = fx.Ready(new[] { effect });
            HashSet<Shader> first = null;
            for (int i = 0; i < SharedEffects.Most; i++)
            {
                int before = fx.LeaderCount;
                long bytes = GC.GetAllocatedBytesForCurrentThread(), t = System.Diagnostics.Stopwatch.GetTimestamp();
                int h = fx.Spawn(effect, new Xform(new Vec3(i * 40, 0, 0), new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, 1), false, 0);
                double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                if (h == 0) { fails.Add($"{effect}: not played"); break; }
                var made = fx.Running.Where(l => !seen.Contains(l)).LastOrDefault();
                if (made == null) continue;
                seen.Add(made);
                var shaders = SharedEffects.Forms(made).Select(static f => f.Shader).ToHashSet();
                if (first == null) first = shaders;
                else if (fx.LeaderCount > before)
                {
                    further++;
                    GD.Print($"effect leader cost: {effect} leader {i + 1}: {ms:0.00} ms, {bytes} bytes");
                    if (bytes > Cap) fails.Add($"{effect}: leader {i + 1} allocated {bytes} bytes, at most {Cap}");
                    if (!shaders.SetEquals(first)) fails.Add($"{effect}: leader {i + 1} draws through other shaders than the first");
                }
                for (int k = 0; k < 20; k++) fx._Process(1 / 60.0);
            }
        }
        if (further < effects.Length) fails.Add($"only {further} further leaders for {effects.Length} effects");
        foreach (var f in fails) GD.Print("FAIL " + f);
        GD.Print($"effect leader cost: {(fails.Count == 0 ? "ok" : "FAILED")}, {effects.Length} effects, {further} further leaders");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
