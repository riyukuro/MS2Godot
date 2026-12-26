using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/field_colliders.tscn) of what a field's static colliders cost and answer. Each field is built
/// as Field builds it (FieldBuilder.BuildSteps), put in the tree, measured and freed:
/// - the collider nodes under the field (CollisionObject3D and CollisionShape3D): at most MS2_COLLIDER_NODE_CAP (default 16);
///   the field's colliders are physics server bodies (FieldBodies), not a node per shape;
/// - the build ms and bytes, the tree entry ms, the ObjectCount and tracked wrapper growth, the physics frame ms;
/// - three ray sets over a grid on the field's entity bounds, as the game casts them: ground (straight down, groups 0x389,
///   RayQuery.Nearest as the player's ground ray), camera (CastRay 0x209 from a boom eye to the ground point, as the camera
///   occlusion) and pick (groups 0x201 down at a slant, as the click move); each hit's position, normal, entity group, shape tag
///   (ColliderTags) and body layer go into a hash, so two builds that answer alike print the same hash, with the cost per ray;
/// - after the field is freed: no field body left (FieldBodies.Live 0, every body RID freed with it), and the first field,
///   built and freed three times, leaves the same ObjectCount after the second and the third (and the same static memory,
///   headless). The first time does not count: it leaves what loads once and stays, some of it on threads that may still be at it;
/// - leaving the tree and the free together take at most MS2_COLLIDER_FREE_CAP_MS (default 40): the field's physics bodies are
///   freed then, and a body's shapes freed from the first one cost O(n squared) (PhysicsBodies.Free).
/// Fields: MS2_COLLIDER_FIELDS (comma separated xblocks or field ids) or Tria, Kerning City and the Temple of Immortals dungeon
/// room; the first is built three times. MS2_COLLIDER_DUMP: a directory for the per-ray answers. Needs MS2_DATA and MS2_NIFXML (or
/// local.cfg). Quits with 0 when every check holds, else 1.
/// </summary>
public partial class FieldCollidersCheck : Node3D
{
    static readonly string[] DefaultFields = { "02000001_tw_tria", "02000100_tw_kerningcity", "02000419_bf" };
    const int Grid = 64;
    const uint GroundGroups = 0x389, CameraGroups = 0x209, PickGroups = 0x201;
    const long MemoryTolerance = 256 * 1024;
    const double ObjectTolerance = 16;

    readonly List<string> fails = new();
    readonly RayQuery ground = RayQuery.CastRay(), camera = RayQuery.CastRay(CameraGroups), pick = RayQuery.CastRay();
    PackSet packs;
    ModelBuilder builder;
    List<string> fields;
    int index, wait, physicsFrames;
    double physicsSum;
    Node3D world;
    FieldMap map;
    string dump;
    double secondObjects = -1;
    ulong secondMemory;
    int nodeCap = 16;
    // the field's removal from the tree and its free, together (MS2_COLLIDER_FREE_CAP_MS): its physics bodies go with them
    double freeCapMs = 40;
    int groundShapes;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var env = System.Environment.GetEnvironmentVariable("MS2_COLLIDER_FIELDS");
        var list = string.IsNullOrEmpty(env) ? DefaultFields : env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        fields = new List<string>();
        foreach (var f in list)
            fields.Add(int.TryParse(f, out int id) ? FieldData.FindById(packs, id)?.XBlock ?? f : f);
        fields.InsertRange(1, new[] { fields[0], fields[0] });
        dump = System.Environment.GetEnvironmentVariable("MS2_COLLIDER_DUMP");
        if (int.TryParse(System.Environment.GetEnvironmentVariable("MS2_COLLIDER_NODE_CAP"), out int cap)) nodeCap = cap;
        if (double.TryParse(System.Environment.GetEnvironmentVariable("MS2_COLLIDER_FREE_CAP_MS"), System.Globalization.CultureInfo.InvariantCulture, out double freeCap)) freeCapMs = freeCap;
        var engine = Engine.GetSingleton("PhysicsServer3D")?.GetClass();
        GD.Print($"field colliders: physics engine setting '{ProjectSettings.GetSetting("physics/3d/physics_engine")}', server {engine}");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (world == null || wait <= 0) return;
        physicsSum += Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess);
        physicsFrames++;
    }

    public override void _Process(double delta)
    {
        string name = fields[Math.Min(index, fields.Count - 1)];
        try
        {
            if (world == null)
            {
                if (index == fields.Count) { Finish(); return; }
                Build(name);
                return;
            }
            if (--wait > 0) return;
            Measure(name);
        }
        catch (Exception e) { fails.Add($"{name}: {e.InnerException ?? e}"); }
        if (world != null) Unload(name);
        index++;
    }

    void Build(string name)
    {
        Settle();
        double objects0 = Performance.GetMonitor(Performance.Monitor.ObjectCount);
        int wrappers0 = Wrappers(out _);
        map = FieldMap.Load(packs, new FlatLibrary(packs), name);
        long bytes0 = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();
        var fb = new FieldBuilder(packs, AssetIndex.For(packs), builder);
        foreach (var _ in fb.BuildSteps(map)) { }
        double buildMs = sw.Elapsed.TotalMilliseconds;
        long buildBytes = GC.GetAllocatedBytesForCurrentThread() - bytes0;
        world = fb.World;
        groundShapes = fb.NpcGround?.Count ?? 0;
        sw.Restart();
        AddChild(world);
        double enterMs = sw.Elapsed.TotalMilliseconds;
        Settle();
        int wrappers = Wrappers(out var byType);
        int nodes = 0, colliderNodes = 0;
        Count(world, ref nodes, ref colliderNodes);
        double objects = Performance.GetMonitor(Performance.Monitor.ObjectCount);
        byType.TryGetValue(nameof(StaticBody3D), out int bodies);
        byType.TryGetValue(nameof(CollisionShape3D), out int shapes);
        byType.TryGetValue(nameof(FieldBody), out int fieldBodies);
        GD.Print($"field colliders {name}: build {buildMs:F0} ms {buildBytes / 1024} KB, enter tree {enterMs:F1} ms, nodes {nodes}, "
            + $"collider nodes {colliderNodes}, objects +{objects - objects0:F0} ({objects:F0}), wrappers +{wrappers - wrappers0} ({wrappers}: "
            + $"StaticBody3D {bodies}, CollisionShape3D {shapes}, FieldBody {fieldBodies}), field bodies {FieldBodies.Live}");
        if (colliderNodes > nodeCap) fails.Add($"{name}: {colliderNodes} collider nodes, cap {nodeCap}");
        physicsSum = 0; physicsFrames = 0;
        wait = 30;   // the bodies are in the space from the next physics frame on; the physics ms is read over these frames
    }

    void Measure(string name)
    {
        var space = GetWorld3D().DirectSpaceState;
        Vector3 lo = new(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
        foreach (var e in map.Entities)
        {
            var p = FieldBuilder.ToGodotPoint(e.Position);
            lo = lo.Min(p); hi = hi.Max(p);
        }
        float top = hi.Y + 2000, bottom = lo.Y - 4000;
        var sb = new StringBuilder();
        var times = new double[3];
        var bytes = new long[3];
        var hits = new int[3];
        var sw = new Stopwatch();
        for (int i = 0; i < Grid; i++)
            for (int j = 0; j < Grid; j++)
            {
                float x = Mathf.Lerp(lo.X, hi.X, (i + 0.5f) / Grid), z = Mathf.Lerp(lo.Z, hi.Z, (j + 0.5f) / Grid);
                var from = new Vector3(x, top, z);
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                sw.Restart();
                var g = ground.Nearest(space, from, new Vector3(x, bottom, z), default, GroundGroups);
                times[0] += sw.Elapsed.TotalMilliseconds; bytes[0] += GC.GetAllocatedBytesForCurrentThread() - b0;
                Note(sb, 'g', g, ref hits[0]);
                var at = g?.Position ?? new Vector3(x, (lo.Y + hi.Y) / 2, z);
                var eye = at + new Vector3(600, 700, 600);
                b0 = GC.GetAllocatedBytesForCurrentThread();
                sw.Restart();
                using (var hit = space.IntersectRay(camera.Set(eye, at + Vector3.Up * 100, default)))
                {
                    times[1] += sw.Elapsed.TotalMilliseconds; bytes[1] += GC.GetAllocatedBytesForCurrentThread() - b0;
                    RayQuery.Hit? c = hit.Count == 0 ? null
                        : new RayQuery.Hit((Vector3)hit[PhysicsKeys.Position], (Vector3)hit[PhysicsKeys.Normal], (ulong)hit[PhysicsKeys.ColliderId], (int)hit[PhysicsKeys.Shape]);
                    Note(sb, 'c', c, ref hits[1]);
                }
                var pfrom = new Vector3(x - 1500, top, z - 1500);
                b0 = GC.GetAllocatedBytesForCurrentThread();
                sw.Restart();
                var p = pick.Nearest(space, pfrom, pfrom + (new Vector3(x, bottom, z) - pfrom) * 1.2f, default, PickGroups);
                times[2] += sw.Elapsed.TotalMilliseconds; bytes[2] += GC.GetAllocatedBytesForCurrentThread() - b0;
                Note(sb, 'p', p, ref hits[2]);
            }
        string text = sb.ToString();
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
        int n = Grid * Grid;
        GD.Print($"field colliders {name}: rays {n} x3, hits ground {hits[0]} camera {hits[1]} pick {hits[2]}, hash {hash}, "
            + $"us/ray ground {times[0] * 1000 / n:F1} camera {times[1] * 1000 / n:F1} pick {times[2] * 1000 / n:F1}, "
            + $"B/ray ground {bytes[0] / n} camera {bytes[1] / n} pick {bytes[2] / n}, physics {(physicsFrames == 0 ? 0 : physicsSum / physicsFrames * 1000):F3} ms/frame");
        if (!string.IsNullOrEmpty(dump))
            System.IO.File.WriteAllText(System.IO.Path.Combine(dump, $"{name}.{index}.txt"), text);
    }

    /// <summary>One hit as a line: the point and normal, the entity group, the shape's tag and its body's layer.</summary>
    static void Note(StringBuilder sb, char kind, RayQuery.Hit? h, ref int hits)
    {
        if (h is not { } hit) { sb.Append(kind).Append(" -\n"); return; }
        hits++;
        var col = GodotObject.InstanceFromId(hit.ColliderId);
        var tag = ColliderTags.Of(col, hit.Shape);
        uint layer = col is FieldBody fb ? fb.CollisionLayer : col is CollisionObject3D co ? co.CollisionLayer : 0;
        bool owned = ColliderTags.Owner(col, hit.Shape, out _, out _);
        var p = hit.Position; var nn = hit.Normal;
        sb.Append(kind).Append(' ')
          .Append(p.X.ToString("F2")).Append(' ').Append(p.Y.ToString("F2")).Append(' ').Append(p.Z.ToString("F2")).Append(' ')
          .Append(nn.X.ToString("F3")).Append(' ').Append(nn.Y.ToString("F3")).Append(' ').Append(nn.Z.ToString("F3"))
          .Append(" g").Append(ColliderTags.EntityGroup(col, tag)).Append(" s").Append(hit.Shape).Append(" l").Append(layer)
          .Append(" o").Append(owned ? 1 : 0)
          .Append(" m").Append(tag.Ground ?? "~").Append(" k").Append(tag.Kind == ShapeTag.NoKind ? "~" : tag.Kind.ToString())
          .Append(" f").Append(tag.FallReturn).Append(" b").Append(tag.Breakable ?? "~").Append('\n');
    }

    void Unload(string name)
    {
        var sw = Stopwatch.StartNew();
        RemoveChild(world);
        double exitMs = sw.Elapsed.TotalMilliseconds;
        world.Free();
        double freeMs = sw.Elapsed.TotalMilliseconds - exitMs;
        world = null;
        // the field leaves the tree as HudScene.SwapField takes it out: its ground and overlap spaces free their bodies then
        // (PhysicsBodies.Free), its FieldBodies with the free
        GD.Print($"field colliders {name}: leave tree {exitMs:F1} ms, free {freeMs:F1} ms, npc ground shapes {groundShapes}");
        if (exitMs + freeMs > freeCapMs) fails.Add($"{name}: leaving the tree and the free took {exitMs + freeMs:F1} ms, cap {freeCapMs} ms");
        ColliderGroups.Clear();
        Settle();
        double objects = Performance.GetMonitor(Performance.Monitor.ObjectCount);
        ulong memory = OS.GetStaticMemoryUsage();
        int wrappers = Wrappers(out _);
        GD.Print($"field colliders {name}: freed, objects {objects:F0}, wrappers {wrappers}, static memory {memory / 1024} KB, field bodies {FieldBodies.Live}");
        if (FieldBodies.Live != 0) fails.Add($"{name}: {FieldBodies.Live} field bodies left after the field was freed");
        if (index == 1) { secondObjects = objects; secondMemory = memory; }
        else if (index == 2)
        {
            if (objects > secondObjects + ObjectTolerance) fails.Add($"{name}: objects {objects:F0} after the third free, {secondObjects:F0} after the second");
            // with a display the renderer fills its own caches on later draws (about 1.2 MB more on the second free of Tria),
            // so static memory is compared only on the headless display server
            if (DisplayServer.GetName() == "headless" && (long)memory > (long)secondMemory + MemoryTolerance) fails.Add($"{name}: static memory {memory / 1024} KB after the third free, {secondMemory / 1024} KB after the second");
        }
    }

    static void Count(Node n, ref int nodes, ref int colliders)
    {
        nodes++;
        if (n is CollisionObject3D or CollisionShape3D) colliders++;
        for (int i = 0, c = n.GetChildCount(); i < c; i++) Count(n.GetChild(i), ref nodes, ref colliders);
    }

    static void Settle()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    /// <summary>The live wrappers GodotSharp's DisposablesTracker holds, with the Godot object ones by type (FrameProbe.Census's read).</summary>
    static int Wrappers(out Dictionary<string, int> byType)
    {
        byType = new Dictionary<string, int>();
        var tracker = typeof(GodotObject).Assembly.GetType("Godot.DisposablesTracker");
        if (tracker == null) return -1;
        const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        int live = 0;
        var args = new object[1];
        foreach (var prop in new[] { "GodotObjectInstances", "OtherInstances" })
        {
            if (tracker.GetProperty(prop, F)?.GetValue(null) is not System.Collections.IDictionary dict) continue;
            foreach (System.Collections.DictionaryEntry e in dict)
            {
                var m = e.Key.GetType().GetMethod("TryGetTarget");
                args[0] = null;
                if (m == null || !(bool)m.Invoke(e.Key, args) || args[0] == null) continue;
                live++;
                var n = args[0].GetType().Name;
                byType.TryGetValue(n, out int c); byType[n] = c + 1;
            }
        }
        return live;
    }

    void Finish()
    {
        SetProcess(false);
        GD.Print($"field colliders: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
