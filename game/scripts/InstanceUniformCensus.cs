using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ms2Godot;

/// <summary>Diagnostic, off unless MS2_IUCENSUS is set: how many geometry instances hold a block of the renderer's table of
/// instance values. Every instance whose materials declare an <c>instance uniform</c> has one, a hidden instance too, as long as
/// the values the materials declare; it goes back when the instance is freed or its materials declare none any more, and a value
/// set for a name no material declares takes none. With our engine the table starts at 64 KB and doubles when it is full (engine
/// patch 0101, tests/instance_block.tscn).
/// An engine without that patch (4.8 as released) has a table of a fixed size, <c>rendering/limits/global_shader_variables/buffer_size</c>
/// (project.godot: 262144 vec4s), takes 16 of them for every instance (MAX_INSTANCE_UNIFORM_INDICES), keeps them until the
/// instance is freed, and past the end (BufferBlocks instances) prints "Too many instances using shader instance variables" and
/// applies none of the instance's values. The compatibility renderer's table stays fixed with both, in a uniform block capped by
/// the driver's GL_MAX_UNIFORM_BLOCK_SIZE (64 KB on most) whatever the setting.
/// The census asks the server for each instance's parameter list (what the
/// allocation is decided on) and prints the count by shader (by its parameter names) and by creator (the nearest C# node above
/// it and the node name with digits folded), at frame 300 and every 1200 frames after.</summary>
public sealed partial class InstanceUniformCensus : Node
{
    public static bool Enabled => TestHooks.Env(Hook.IUCENSUS) != null;
    int frames;

    public InstanceUniformCensus() { ProcessMode = ProcessModeEnum.Always; }

    // MS2_IUCENSUS=<n> with n > 1: every n frames from the field's first instead (a field's entry, its npcs' spawn and regen)
    static readonly int every = int.TryParse(TestHooks.Env(Hook.IUCENSUS), out var n) && n > 1 ? n : 0;

    public override void _Process(double delta)
    {
        ++frames;
        if (every > 0 ? frames % every != 0 : frames < 300 || (frames - 300) % 1200 != 0) return;
        Print("frame " + frames, GetTree().Root);
    }

    /// <summary>The instances a table of fixed size has room for (an engine without patch 0101): buffer_size / 16.</summary>
    public static int BufferBlocks => (int)ProjectSettings.GetSetting("rendering/limits/global_shader_variables/buffer_size") / 16;

    /// <summary>One census: the geometry instances under a root, the ones holding a block (and of those the hidden ones and the
    /// shadow-only ones), by shader and part, and by creator.</summary>
    public sealed class Tally
    {
        public int Geometry, Blocks, Hidden, ShadowOnly;
        public readonly Dictionary<string, int> ByShader = new(), BySite = new();
    }

    /// <summary>Counts the geometry instances under <paramref name="root"/> whose parameter list on the server is not empty
    /// (what InstanceUniforms::materials_finish allocates a block on).</summary>
    public static Tally Count(Node root)
    {
        var t = new Tally();
        var probed = new Dictionary<Rid, Godot.Collections.Array<Godot.Collections.Dictionary>>();
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            for (int i = n.GetChildCount() - 1; i >= 0; i--) stack.Push(n.GetChild(i));
            if (n is not GeometryInstance3D g) continue;
            t.Geometry++;
            var list = ParameterList(g, probed);
            if (list.Count == 0) continue;
            t.Blocks++;
            if (!g.IsVisibleInTree()) t.Hidden++;
            if (g.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly) t.ShadowOnly++;
            var names = list.Select(d => d["name"].AsString()).OrderBy(s => s, System.StringComparer.Ordinal).ToArray();   // perf-ok: env-gated diagnostic and scene check, one census per call
            string shader = Shader(names) + " " + Part(g.Name);
            t.ByShader.TryGetValue(shader, out var c); t.ByShader[shader] = c + 1;
            string site = shader + " " + Site(g);
            t.BySite.TryGetValue(site, out c); t.BySite[site] = c + 1;
        }
        return t;
    }

    /// <summary>The instance's parameter list on the server. The dummy renderer (headless) keeps no mesh for a multimesh, so there a
    /// multimesh's list leaves out its mesh's surface materials; on that renderer each surface material is asked through a probe
    /// instance that draws it as its override (one probe per material, kept in <paramref name="probed"/>). An instance with an
    /// override is listed right on both renderers: the override stands in for every surface material.</summary>
    static Godot.Collections.Array<Godot.Collections.Dictionary> ParameterList(GeometryInstance3D g, Dictionary<Rid, Godot.Collections.Array<Godot.Collections.Dictionary>> probed)
    {
        var list = RenderingServer.InstanceGeometryGetShaderParameterList(g.GetInstance());
        if (list.Count > 0 || g.MaterialOverride != null || g is not MultiMeshInstance3D { Multimesh.Mesh: { } mesh } || DisplayServer.GetName() != "headless") return list;
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            if (mesh.SurfaceGetMaterial(i) is not { } m) continue;
            var rid = m.GetRid();
            if (!probed.TryGetValue(rid, out var l))
            {
                probeMesh ??= new QuadMesh();
                var probe = RenderingServer.InstanceCreate();
                RenderingServer.InstanceSetBase(probe, probeMesh.GetRid());
                RenderingServer.InstanceGeometrySetMaterialOverride(probe, rid);
                probed[rid] = l = RenderingServer.InstanceGeometryGetShaderParameterList(probe);
                RenderingServer.FreeRid(probe);
            }
            if (l.Count > 0) return l;
        }
        return list;
    }
    static QuadMesh probeMesh;

    public static Tally Print(string label, Node root)
    {
        var t = Count(root);
        GD.Print($"iucensus {label}: geometry {t.Geometry}, holding a block {t.Blocks} ({t.Hidden} hidden), buffer blocks {BufferBlocks}, orphan nodes {Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount)}");
        foreach (var kv in t.ByShader.OrderByDescending(k => k.Value)) GD.Print($"  iucensus shader {kv.Key} {kv.Value}");   // perf-ok: env-gated diagnostic
        foreach (var kv in t.BySite.OrderByDescending(k => k.Value).Take(40)) GD.Print($"  iucensus site {kv.Value} {kv.Key}");   // perf-ok: env-gated diagnostic
        return t;
    }

    /// <summary>The shader by its instance parameter names; a mesh of a body the engine poses (AnimBake.Apply: bake_a, from
    /// ms2_bake_skin.gdshaderinc) is marked "baked".</summary>
    static string Shader(string[] names)
    {
        bool baked = names.Contains("bake_a");
        var rest = names.Where(n => n != "bake_a").ToArray();   // perf-ok: env-gated diagnostic
        string shader = rest.Contains("node_alpha") ? "character_lit" : rest.Contains("ms2_light_off") ? "field_lit"
            : rest.Length > 0 && System.Array.TrueForAll(rest, static n => n is "seq_alpha" or "seq_flip_base" or "seq_flip_glow") ? "field_glow" : rest.Length == 0 ? "bake_only" : string.Join("+", rest);   // perf-ok: env-gated diagnostic
        return baked ? "baked " + shader : shader;
    }

    /// <summary>Which mesh of a model: the shadow-caster twin (ModelBuilder.Attached, "_shadow"), the glow twin ("_glow") or the mesh
    /// itself.</summary>
    static string Part(string name) => name.EndsWith("_shadow", System.StringComparison.Ordinal) ? "shadow-twin"
        : name.Contains("_glow", System.StringComparison.Ordinal) ? "glow-twin" : "mesh";

    /// <summary>The creator: the nearest ancestor whose C# type is one of ours and its folded name, the parent's folded name, the
    /// node's type and a short last _part of its name.</summary>
    static string Site(Node n)
    {
        string name = n.Name, tail = name.LastIndexOf('_') is var u and >= 0 && name.Length - u <= 9 ? Fold(name[u..]) : "";
        string own = $"{Fold(n.GetParent() is { } par ? par.Name : "")} > {n.GetType().Name}{tail}";
        for (var p = n.GetParent(); p != null; p = p.GetParent())
        {
            var t = p.GetType();
            if (t.Namespace != null && t.Namespace.StartsWith("Ms2", System.StringComparison.Ordinal)) return $"{t.Name}/{Fold(p.Name)} .. {own}";
        }
        return own;
    }

    static string Fold(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char ch in s) if (char.IsDigit(ch)) { if (sb.Length == 0 || sb[^1] != '#') sb.Append('#'); } else sb.Append(ch);
        return sb.Length > 40 ? sb.ToString(0, 40) : sb.ToString();
    }
}
