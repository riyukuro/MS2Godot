using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

public partial class SpawnShadersCheck
{
    static readonly int[] Boss = { 23000101, 23000400 };
    const int BossFrames = 240, WaitFrames = 1200;

    async Task Bosses(bool ok)
    {
        var withCanvas = Compilations.Prepend(RenderingServer.RenderingInfo.PipelineCompilationsCanvas).ToArray();
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var field = new FieldStub(packs);
            AddChild(field);
            field.AddChild(new World.RegionSkills(packs, builder) { Name = "RegionSkills" });
            var layer = new RemoteLayer(field, builder, 1);
            // as in a live session: a worker reads and readies the body, which waits for it
            var npcs = (NpcLayer)typeof(RemoteLayer).GetField("npcs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(layer);
            npcs.BodiesOnWorkers = static () => true;
            var table = new NpcTable(packs);
            for (int i = 0; i < First; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            foreach (int id in Boss)
            {
                if (table.Find(id) == null) continue;
                NewForms(GetTree().Root);
                var was = withCanvas.Select(RenderingServer.GetRenderingInfo).ToArray();
                var n = new FieldAddNpc { ObjectId = id, NpcId = id, Position = default };
                // the forms of its later life are compiled beside play, by stand-ins that the same counters count: not while the boss's
                // own draws are counted
                ModelBuilder.LaterHeld = true;
                n.Stats[0] = (1000, 0); n.Stats[1] = (1000, 0); n.Stats[2] = (1000, 0);
                layer.Tracker.Events.Enqueue(new NpcAddedEvent(0, n));
                int at = -1;
                double longest = 0;
                for (int f = 0; f < WaitFrames && (at < 0 || f < at + BossFrames); f++)
                {
                    long t = System.Diagnostics.Stopwatch.GetTimestamp();
                    double jit = System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds;
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                    longest = Math.Max(longest, ms);
                    if (at < 0 && layer.NodeOf(id) != null) at = f;
                    var now = withCanvas.Select(RenderingServer.GetRenderingInfo).ToArray();
                    var made = now.Zip(was, static (a, b) => a - b).ToArray();
                    was = now;
                    if (ms > 25) GD.Print($"spawn shaders:   boss {id} frame {f} (body {at}): {ms:0.0} ms, of it the runtime's own compiler {System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds - jit:0.0} ms");
                    if (made.All(static m => m == 0)) continue;
                    bool held = made[2] + made[3] > 0;   // the others are made beside the drawing, or with a new kind of label
                    if (held) ok = false;
                    GD.Print($"spawn shaders: {(held ? "BAD" : "ok ")} boss {id} frame {f} (body {at}): canvas {made[0]}, mesh {made[1]}, surface {made[2]}, draw {made[3]}, special {made[4]}, {ms:0.0} ms");
                    if (held || made[0] > 0) GD.Print("spawn shaders:   new in the tree: " + string.Join("; ", NewForms(GetTree().Root)));
                }
                if (at < 0) { ok = false; GD.PrintErr($"spawn shaders: boss {id} has no body"); }
                GD.Print($"spawn shaders: boss {id}, longest frame {longest:0.0} ms");
                ModelBuilder.LaterHeld = false;
                // now they are made, before the next boss's are counted
                for (int still = 0, had = -1; still < First; still++)
                {
                    if (had != ShaderStore.DrawCount) (had, still) = (ShaderStore.DrawCount, 0);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                layer.Tracker.Events.Enqueue(new NpcRemovedEvent(0, id, false));
            }
        }
        catch (Exception e) { ok = false; GD.PrintErr(e.ToString()); }
        finally { ModelBuilder.LaterHeld = false; }
        GD.Print($"spawn shaders: {(ok ? "OK" : "FAIL")}");
        GetTree().Quit(ok ? 0 : 1);
    }

    readonly System.Collections.Generic.HashSet<string> forms = new();

    static bool Pair(Shader s, string format) => s != null && ulong.TryParse(format.Split(' ')[^1], System.Globalization.NumberStyles.HexNumber, null, out ulong f)
        && ShaderStore.Drawable(s, f & 0x7fffffff | (ulong)RenderingServer.ArrayFormat.FlagFormatCurrentVersion);

    /// <summary>The shaders with their vertex formats and node names that were not in the tree at the last call.</summary>
    System.Collections.Generic.List<string> NewForms(Node root)
    {
        var found = new System.Collections.Generic.List<string>();
        void Of(Node n, Material m, string format)
        {
            for (; m != null; m = m.NextPass)
            {
                var shader = (m as ShaderMaterial)?.Shader;
                string code = shader?.Code ?? m.GetType().Name;
                string text = $"{code.GetHashCode():x8} {format}";
                if (forms.Add(text)) found.Add($"{n.GetPath()} {format} shader ready {ShaderStore.IsReady(shader)} pair ready {Pair(shader, format)} {string.Join(' ', code.Split('\n').Where(static l => l.StartsWith("render_mode") || l.StartsWith("#define")).Take(12))} {shader?.ResourceName} {shader?.ResourcePath}");
            }
        }
        void Walk(Node n)
        {
            if (n is GeometryInstance3D g)
            {
                var mesh = n is MeshInstance3D mi ? mi.Mesh : n is MultiMeshInstance3D mm ? mm.Multimesh?.Mesh : null;
                string kind = n is MultiMeshInstance3D ? "multi " : "";
                Of(n, g.MaterialOverride, kind); Of(n, g.MaterialOverlay, kind);
                for (int i = 0; mesh != null && i < mesh.GetSurfaceCount(); i++)
                {
                    string f = kind + (mesh is ArrayMesh a ? ((ulong)a.SurfaceGetFormat(i)).ToString("x") : mesh.GetType().Name);
                    Of(n, g.MaterialOverride ?? (n as MeshInstance3D)?.GetSurfaceOverrideMaterial(i) ?? mesh.SurfaceGetMaterial(i), f);
                }
            }
            else if (n is CanvasItem c)
            {
                if (c.Material != null) Of(n, c.Material, "canvas");
                else if (c.IsVisibleInTree() && forms.Add(n.GetPath())) found.Add($"{n.GetPath()} {n.GetType().Name} plain canvas in {n.GetViewport().GetPath()}");
            }
            foreach (var c2 in n.GetChildren(true)) Walk(c2);
        }
        Walk(root);
        return found;
    }
}
