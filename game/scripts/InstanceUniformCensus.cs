using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ms2Godot;

/// <summary>Diagnostic, off unless MS2_IUCENSUS is set: how many geometry instances hold a block of Godot's global shader-parameter
/// buffer. Godot gives every instance whose materials declare an <c>instance uniform</c> one block of 16 vec4s
/// (MAX_INSTANCE_UNIFORM_INDICES) of <c>rendering/limits/global_shader_variables/buffer_size</c> (65536 vec4s by default, about
/// 4096 instances); past that it prints "Too many instances using shader instance variables" and the instance's values are not
/// applied. Hidden instances hold theirs too. The census asks the server for each instance's parameter list (what the
/// allocation is decided on) and prints the count by shader (by its parameter names) and by creator (the nearest C# node above
/// it and the node name with digits folded), at frame 300 and every 1200 frames after.</summary>
public sealed partial class InstanceUniformCensus : Node
{
    public static bool Enabled => System.Environment.GetEnvironmentVariable("MS2_IUCENSUS") != null;
    int frames;

    public InstanceUniformCensus() { ProcessMode = ProcessModeEnum.Always; }

    public override void _Process(double delta)
    {
        if (++frames < 300 || (frames - 300) % 1200 != 0) return;
        Print("frame " + frames, GetTree().Root);
    }

    public static void Print(string label, Node root)
    {
        int geoms = 0, blocks = 0, hidden = 0;
        var byShader = new Dictionary<string, int>();
        var bySite = new Dictionary<string, int>();
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            for (int i = n.GetChildCount() - 1; i >= 0; i--) stack.Push(n.GetChild(i));
            if (n is not GeometryInstance3D g) continue;
            geoms++;
            var list = RenderingServer.InstanceGeometryGetShaderParameterList(g.GetInstance());
            if (list.Count == 0) continue;
            blocks++;
            if (!g.IsVisibleInTree()) hidden++;
            var names = list.Select(d => d["name"].AsString()).OrderBy(s => s, System.StringComparer.Ordinal).ToArray();   // perf-ok: env-gated diagnostic, one census per 1200 frames
            string shader = names.Contains("node_alpha") ? "character_lit" : names.Contains("ms2_light_off") ? "field_lit"
                : names.Length == 1 && names[0] == "seq_alpha" ? "field_glow" : string.Join("+", names);
            byShader.TryGetValue(shader, out var c); byShader[shader] = c + 1;
            string site = shader + " " + Site(g);
            bySite.TryGetValue(site, out c); bySite[site] = c + 1;
        }
        GD.Print($"iucensus {label}: geometry {geoms}, holding a block {blocks} ({hidden} hidden), buffer blocks "
            + $"{(int)ProjectSettings.GetSetting("rendering/limits/global_shader_variables/buffer_size") / 16}");
        foreach (var kv in byShader.OrderByDescending(k => k.Value)) GD.Print($"  iucensus shader {kv.Key} {kv.Value}");   // perf-ok: env-gated diagnostic
        foreach (var kv in bySite.OrderByDescending(k => k.Value).Take(40)) GD.Print($"  iucensus site {kv.Value} {kv.Key}");   // perf-ok: env-gated diagnostic
    }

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
