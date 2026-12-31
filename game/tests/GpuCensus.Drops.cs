using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>The census of many dropped items (MS2_CENSUS_DROPS) and of the render passes (MS2_CENSUS_PASS_TIMES).</summary>
public sealed partial class GpuCensus
{
    DropLayer drops;
    World.RegionSkills dropEffects;
    string[] hidden = Array.Empty<string>();

    void SpawnDrops(ModelBuilder builder, Vector3 at, Vector3 fwd, Vector3 right)
    {
        var ask = Env("MS2_CENSUS_DROPS").Split(':');
        int count = int.Parse(ask[0]), grade = ask.Length > 1 ? int.Parse(ask[1]) : 0, item = ask.Length > 2 ? int.Parse(ask[2]) : 20000001;
        hidden = Env("MS2_CENSUS_DROPS_HIDE").Split(',', StringSplitOptions.RemoveEmptyEntries);
        dropEffects = Under<World.RegionSkills>(field).FirstOrDefault();
        if (dropEffects == null) field.AddChild(dropEffects = new World.RegionSkills(field.Packs, builder));
        var icons = field.Packs.List("Resource/Image").Where(static n => n.StartsWith("item/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).Order().Take(8).ToArray();
        var fx = Array.IndexOf(hidden, "effect") >= 0 ? null : dropEffects;
        drops = new DropLayer(field, builder, 1, static _ => true, static _ => false, d => icons[d.ObjectId % icons.Length]) { Effects = () => fx, EffectPerItem = Env("MS2_CENSUS_DROPS_OWN") != "" };
        DropLayer.MeshByMesh = Env("MS2_CENSUS_DROPS_MESHES") != "";
        drops.ReadyEffects();
        // the places the drop command of a server gives: thrown from one point; or from the points of a grid, as killed monsters leave them
        int spots = Math.Max(1, EnvI("MS2_CENSUS_DROPS_SPOTS", 1)), cols = (int)Math.Ceiling(Math.Sqrt(spots));
        float step = EnvI("MS2_CENSUS_STEP", 220);
        for (int i = 0; i < count; i++)
        {
            int spot = i * spots / count;
            var from = at + right * ((spot % cols - (cols - 1) * 0.5f) * step) + fwd * (spot / cols * step);
            drops.Add(new FieldAddItem
            {
                ObjectId = 5000 + i, ItemId = item, Amount = 1, Rarity = (short)(grade > 0 ? grade : 1 + i % 6), OwnerType = 2,
                Position = new System.Numerics.Vector3(from.X, -from.Z, from.Y + 20),
            });
        }
        GD.Print($"census {name}: {drops.Count} drops ({drops.Skipped} skipped, {drops.NoModel} without a model) from {spots} points at {at}");
    }

    void ReadyDropEffects() => drops.ReadyEffects();

    int hiddenNodes = -1;

    void HideDrops()
    {
        if (drops == null || hiddenNodes >= 0) return;
        hiddenNodes = 0;
        var kinds = new SortedDictionary<string, int>();
        void Walk(Node n, string where)
        {
            if (n is GeometryInstance3D g)
            {
                string node = g.Name.ToString();
                string kind = where == "effect" ? "effect" : g is MultiMeshInstance3D && n.GetParent() == drops ? "shadow" : node.StartsWith("Item_Icon", StringComparison.OrdinalIgnoreCase) ? "icon"
                    : node.EndsWith("_shadow", StringComparison.Ordinal) || (g.Layers & 1) == 0 ? "twin" : "mesh";
                string key = $"{kind} {g.GetClass()} {(g is MeshInstance3D mi ? mi.Mesh?.GetFaces().Length / 3 : 0)} tris layers {g.Layers:x} cast {g.CastShadow} {(g.IsVisibleInTree() ? "" : "hidden ")}{node}";
                kinds[key] = kinds.GetValueOrDefault(key) + 1;
                if (Array.IndexOf(hidden, kind) >= 0 || Array.Exists(hidden, h => node.StartsWith(h, StringComparison.Ordinal))) { g.Visible = false; hiddenNodes++; }
            }
            for (int i = 0; i < n.GetChildCount(); i++) Walk(n.GetChild(i), where);
        }
        Walk(drops, "");
        Walk(dropEffects, "effect");
        foreach (var (k, c) in kinds) GD.Print($"census-drops {name} {c} x {k}");
    }

    readonly Dictionary<string, (double Gpu, double Cpu)> passes = new();
    readonly List<string> passOrder = new();
    int passFrames;

    // the passes of the last finished frame, on the render thread; named one by one only with the engine's --gpu-profile
    void ReadPasses()
    {
        var rd = RenderingServer.GetRenderingDevice();
        uint count = rd.GetCapturedTimestampsCount();
        for (uint i = 0; i + 1 < count; i++)
        {
            string pass = rd.GetCapturedTimestampName(i);
            double gpu = (rd.GetCapturedTimestampGpuTime(i + 1) - (double)rd.GetCapturedTimestampGpuTime(i)) / 1e6;
            double cpu = ((double)rd.GetCapturedTimestampCpuTime(i + 1) - rd.GetCapturedTimestampCpuTime(i)) / 1e3;
            if (!passes.TryGetValue(pass, out var sum)) passOrder.Add(pass);
            passes[pass] = (sum.Gpu + gpu, sum.Cpu + cpu);
        }
        passFrames++;
    }

    /// <summary>MS2_CENSUS_PASS_TIMES: frames drawn one after another without a present, which on a test display costs more than
    /// the frame and lets the GPU's clock fall: their time, and every pass's on the GPU and on the render thread.</summary>
    void PassSummary()
    {
        int draws = EnvI("MS2_CENSUS_PASS_TIMES", 0);
        if (draws <= 0) return;
        for (int i = 0; i < draws / 2; i++) RenderingServer.ForceDraw(false, 0.004);
        long t = System.Diagnostics.Stopwatch.GetTimestamp();
        var read = Callable.From(ReadPasses);
        double gpu = 0, cpu = 0;
        var rid = GetViewport().GetViewportRid();
        for (int i = 0; i < draws; i++)
        {
            RenderingServer.ForceDraw(false, 0.004);
            if (i % 4 == 0) RenderingServer.CallOnRenderThread(read);
            gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
            cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid) + RenderingServer.GetFrameSetupTimeCpu();
        }
        RenderingServer.ForceSync();
        GD.Print($"census-draws {name} {draws} frames without a present {System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds / draws:F3} ms each, field gpu {gpu / draws:F3} render thread {cpu / draws:F3}");
        foreach (var pass in passOrder)
            if (passes[pass] is var (g, c) && (g / passFrames > 0.01 || c / passFrames > 0.01))
                GD.Print($"census-pass {name} gpu {g / passFrames:F3} cpu {c / passFrames:F3} {pass}");
    }
}
