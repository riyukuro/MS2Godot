using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Formats.Model;

namespace Ms2Godot.Net;

/// <summary>
/// A leader: an effect that runs once and is drawn at many places (<see cref="SharedEffects"/>). The client runs one effect an
/// item (CNifEffect @0x14154acf0, nifeffectparam.cpp:865-885: every controller starts at the insert). It steps its keys,
/// uv, alpha and particles as any effect does and draws nothing itself; each of its draws (<see cref="SharedDraw"/>) is a mesh or
/// a particle buffer with its material, which a place draws with an instance of its own, so every place keeps its own draws and
/// sort keys. What moves inside the effect is in the material: a keyed mesh's pose, a skin's bones and the turn of a billboard
/// to the camera (the FX_COPY forms), so a place writes nothing while the effect runs.
/// </summary>
public sealed partial class EffectInstance
{
    /// <summary>One draw of a leader: what an instance at a place needs of it.</summary>
    internal sealed class SharedDraw
    {
        public Rid Base, Material; public uint Layers;
        /// <summary>The form it draws in and the vertex format.</summary>
        public Shader Shader; public ulong Format;
        /// <summary>From the draw's space to the effect's (z's).</summary>
        public Transform3D At = Transform3D.Identity;
        public bool On;
        /// <summary>The bound the client sorts it by, in the draw's space, when it is in the alpha list.</summary>
        public bool Keyed; public Vector3 C; public float R;
        /// <summary>It turns to the camera about its up axis at each place, and its bound with it.</summary>
        public bool Turns;
        /// <summary>Everything it reaches over the loop, in the draw's space; none for one the engine knows the box of.</summary>
        public Aabb? Box;
    }

    /// <summary>How a mesh gets its place inside the effect.</summary>
    enum CopyForm { Still, Pose, Skin }

    const int CopyBones = 16;
    bool leads;
    SharedDraw[] sharedDraws;
    (MeshState Mesh, PSys Quads)[] sharedOf;   // what each of them draws

    /// <summary>The draws of a leader, set anew by each step.</summary>
    internal ReadOnlySpan<SharedDraw> SharedDraws => sharedDraws;

    static readonly ConditionalWeakTable<EffectScene, object> shareable = new();

    /// <summary>Whether a leader can draw the effect: standard quads and meshes under still or keyed nodes, a billboard that turns
    /// about its up axis under still nodes, and a uniform, unmirrored placement. No lit surface, haze, morph, _HO technique,
    /// level of detail, line or mesh particle.</summary>
    internal static bool Shareable(EffectScene scene) => (bool)shareable.GetValue(scene, static s => CanShare(s));

    static bool CanShare(EffectScene s)
    {
        if (s.Lines.Count > 0 || s.AnyLod || s.Meshes.Count == 0) return false;
        foreach (var n in s.Nodes)
            if (n.Billboard && (n.BillboardMode != BillboardFace.RotateAboutUp || n.Anim != null || Keyed(s, n.Parent) || Board(s, n.Parent) >= 0)) return false;
        foreach (var em in s.Meshes)
        {
            var m = em.Mesh;
            if (em.Master || em.Surface || em.Ho != null || em.Morph != null || m.Shimmer || m.Bound == null) return false;
            if (em.SkinNodes == null) continue;
            if (em.SkinNodes.Length > CopyBones || em.BoundNodes == null || Board(s, em.Node) >= 0) return false;
            foreach (int k in em.SkinNodes) if (Board(s, k) >= 0) return false;
        }
        foreach (var d in s.Systems)
            if (d.MeshParticles || d.Material.Ho != null || d.Material.Mesh.Shimmer || Board(s, d.Node) >= 0) return false;
        return true;
    }

    static bool Keyed(EffectScene s, int i)
    {
        for (; i >= 0; i = s.Nodes[i].Parent) if (s.Nodes[i].Anim != null) return true;
        return false;
    }

    /// <summary>The billboard at or above node <paramref name="i"/>, -1 for none.</summary>
    static int Board(EffectScene s, int i)
    {
        for (; i >= 0; i = s.Nodes[i].Parent) if (s.Nodes[i].Billboard) return i;
        return -1;
    }

    static CopyForm CopyFormOf(EffectScene s, EffectMesh em) =>
        em.SkinNodes != null && (em.SkinPosed || Keyed(s, em.SkinRoot) || em.SkinNodes.Any(n => Keyed(s, n))) ? CopyForm.Skin
        : Keyed(s, em.Node) || Board(s, em.Node) >= 0 ? CopyForm.Pose : CopyForm.Still;

    /// <summary>A leader of <paramref name="scene"/> (<see cref="Shareable"/>) that runs until it is freed.</summary>
    internal static EffectInstance Leader(EffectScene scene, ModelBuilder mb, int seed, bool useLighting) =>
        new(scene, mb, 1e7f, seed, useLighting, leads: true);

    /// <summary>A placement in file space (Z up) as this node's child z has it.</summary>
    internal static Transform3D ZUp(in Transform3D fileSpace) => ZUpT * fileSpace;
    internal void SetZ(in Transform3D placed) { z.Transform = zLocal = placed; rootAt = placed.Origin; }

    // the vertex part of the FX_COPY forms: the pose (or the skin's bones) in the space of the draw, then the turn about the
    // up axis to the camera (BillboardFace RotateAboutUp), before the fog and the lights read the vertex
    const string CopyDecl = "uniform vec4 copy_rows[COPYROWS];\nuniform bool copy_face = false;\nMORPHDECL";
    const string CopyPose = "vec4 cr0 = copy_rows[0], cr1 = copy_rows[1], cr2 = copy_rows[2];";
    const string CopySkin = @"vec4 cr0 = vec4(0.0), cr1 = vec4(0.0), cr2 = vec4(0.0);
    for (int i = 0; i < 4; i++) {
        int b = int(BONE_INDICES[i]) * 3;
        cr0 += copy_rows[b] * BONE_WEIGHTS[i]; cr1 += copy_rows[b + 1] * BONE_WEIGHTS[i]; cr2 += copy_rows[b + 2] * BONE_WEIGHTS[i];
    }";
    const string CopyVert = @"
    { vec4 cv = vec4(VERTEX, 1.0); VERTEX = vec3(dot(cr0, cv), dot(cr1, cv), dot(cr2, cv)); NORMAL = vec3(dot(cr0.xyz, NORMAL), dot(cr1.xyz, NORMAL), dot(cr2.xyz, NORMAL)); }
    if (copy_face) {
        vec3 to = (INV_VIEW_MATRIX[3].xyz - MODEL_MATRIX[3].xyz) * mat3(MODEL_MATRIX);
        float len = length(to.xz);
        if (len > 1e-12) {
            to /= len;
            mat3 face = mat3(vec3(to.z, 0.0, -to.x), vec3(0.0, 1.0, 0.0), vec3(to.x, 0.0, to.z));
            VERTEX = face * VERTEX; NORMAL = face * NORMAL;
        }
    }";

    static string WithCopy(string code, bool skin) => code
        .Replace("MORPHDECL", CopyDecl.Replace("COPYROWS", (skin ? CopyBones * 3 : 3).ToString(System.Globalization.CultureInfo.InvariantCulture)))
        .Replace("MORPHVERT", (skin ? CopySkin : CopyPose) + CopyVert + "\n    MORPHVERT");

    static readonly ShaderStore copyShaders = new();

    static Shader CopyShader(ModelMesh m, bool skin)
    {
        bool add = Adds(m), one = Unweighted(m.AlphaFlags);
        string state = RenderModes(m), key = state + (one ? " one" : add ? " add" : " mix") + (skin ? " skin" : " pose");
        return copyShaders.Of(key, (state, add, one, skin), static f => new Shader { Code = CopyFormCode(f.state, f.add, f.one, f.skin) });
    }

    static Shader CopyMaskShader(ModelMesh m, bool skin)
    {
        bool blend = BlendOn(m.AlphaFlags);
        string state = RenderModes(m), key = state + (blend ? " mask mix" : " mask opaque") + (skin ? " skin" : " pose");
        return copyShaders.Of(key, (state, blend, skin), static f => ShaderStore.OnLayer(new Shader { Code = CopyMaskFormCode(f.state, f.blend, f.skin) }, GlowPass.Bit));
    }

    static string CopyFormCode(string state, bool add, bool one, bool skin) => MeshFormCode(WithCopy(MeshCode, skin), state, add, one, 0, SurfaceForm.None);
    static string CopyMaskFormCode(string state, bool blend, bool skin) => MaskFormCode(WithCopy(MaskCode, skin), state, blend, 0);

    /// <summary>The codes of the leader forms, for the check that builds every form (<see cref="ShaderForms"/>).</summary>
    static IEnumerable<(string Name, string Code)> CopyShaderForms()
    {
        foreach (var st in RenderModeStates())
            foreach (bool skin in new[] { false, true })
            {
                string kind = skin ? "skin" : "pose";
                foreach (var (bn, add, one) in Blends) yield return ($"shared effect mesh {kind} [{st}] {bn}", CopyFormCode(st, add, one, skin));
                yield return ($"shared effect mask {kind} [{st}] opaque", CopyMaskFormCode(st, false, skin));
                yield return ($"shared effect mask {kind} [{st}] mix", CopyMaskFormCode(st, true, skin));
            }
    }

    static readonly ShaderStore fixedShaders = new();
    static readonly System.Collections.Concurrent.ConcurrentDictionary<Shader, (Shader From, string Set)> fixedFrom = new();
    static readonly System.Text.RegularExpressions.Regex Switches = new(@"^uniform (bool|int) (\w+)(?:\s*:[^=;]*)? = (\w+);", System.Text.RegularExpressions.RegexOptions.Multiline);

    // a form's switches with their defaults. Kept: a drop's glow makes a leader for every moment its items come to rest at, and
    // reading the text back from the engine and searching it was 4 of the 5 ms of each
    readonly record struct Switch(StringName Param, string Name, bool Bool, string Default);
    static readonly System.Collections.Concurrent.ConcurrentDictionary<Shader, Switch[]> switchesOf = new();
    static Switch[] SwitchesIn(string code) => Switches.Matches(code)
        .Select(static m => new Switch(m.Groups[2].Value, m.Groups[2].Value, m.Groups[1].Value == "bool", m.Groups[3].Value)).ToArray();

    /// <summary>
    /// The form of a leader's draw with its material's switches (which maps it has, their uv sets, clamps and filters, the vertex
    /// colour terms, the light form) as constants: a leader never changes one, and a pixel of a pillar that lies under twenty
    /// others need not ask forty of them again. The text is a function of the form it comes from and the switches that are not
    /// at their defaults (<see cref="FixedCode"/>), so the list of all forms can hold it by name (<see cref="FixedName"/>).
    /// </summary>
    static void FixSwitches(ShaderMaterial mat)
    {
        var from = mat.Shader;
        var set = new List<string>();
        foreach (var w in switchesOf.TryGetValue(from, out var kept) ? kept : switchesOf[from] = SwitchesIn(from.Code))
        {
            using var v = mat.GetShaderParameter(w.Param);
            if (v.VariantType == Variant.Type.Nil) continue;
            string now = w.Bool ? v.AsBool() ? "true" : "false" : v.AsInt32().ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (now != w.Default) set.Add(w.Name + "=" + now);
        }
        string sets = string.Join(',', set);
        var made = fixedShaders.Of(from.GetInstanceId() + " " + sets, (from, sets), static f =>
        {
            var s = new Shader { Code = FixedCode(f.from.Code, f.sets) };
            fixedFrom[s] = (f.from, f.sets);
            return ShaderStore.LayerOf(f.from) is not 0 and var layer ? ShaderStore.OnLayer(s, layer) : s;
        });
        mat.Shader = made;
    }

#if MS2_TESTHOOKS
    /// <summary>The leader's draws whose form does not have its material's switches as constants, read afresh out of the form's text (checks).</summary>
    internal IEnumerable<string> WrongSwitches()
    {
        foreach (var mat in meshes.SelectMany(static ms => new[] { ms.Mat, ms.Glow }).Concat(systems.Select(static ps => ps.Mat)))
        {
            if (mat == null) continue;
            if (!fixedFrom.TryGetValue(mat.Shader, out var f)) { yield return "a draw without a form of its own switches"; continue; }
            string text = mat.Shader.Code;
            foreach (var w in SwitchesIn(f.From.Code))
            {
                using var v = mat.GetShaderParameter(w.Param);
                string now = v.VariantType == Variant.Type.Nil ? w.Default : w.Bool ? v.AsBool() ? "true" : "false" : v.AsInt32().ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!text.Contains($"const {(w.Bool ? "bool" : "int")} {w.Name} = {now};", StringComparison.Ordinal)) yield return $"{w.Name} is not {now}";
            }
        }
    }
#endif

    internal static string FixedCode(string code, string sets)
    {
        var set = sets.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(static x => x.Split('=')).ToDictionary(static x => x[0], static x => x[1]);
        return Switches.Replace(code, m => $"const {m.Groups[1].Value} {m.Groups[2].Value} = {set.GetValueOrDefault(m.Groups[2].Value, m.Groups[3].Value)};");
    }

    /// <summary>The text between a form's name and its switches in the name of a fixed one.</summary>
    internal const string FixedMark = " set ";

    /// <summary>The name of a fixed form, null for another; <paramref name="name"/> gives the name of the form it comes from.</summary>
    internal static string FixedName(Shader s, Func<string, string> name) =>
        fixedFrom.TryGetValue(s, out var f) && name(f.From.Code) is { } n ? n + FixedMark + f.Set : null;

    /// <summary>The leader's draws, once everything of it is built: its own nodes draw on no layer.</summary>
    void MakeSharedDraws()
    {
        foreach (var ms in meshes) { FixSwitches(ms.Mat); if (ms.Glow != null) FixSwitches(ms.Glow); }
        foreach (var ps in systems) FixSwitches(ps.Mat);
        var all = new List<SharedDraw>(); var of = new List<(MeshState, PSys)>();
        foreach (var ms in meshes)
        {
            var draw = new SharedDraw
            {
                Base = ms.Node.Mesh.GetRid(), Material = ms.Mat.GetRid(), Layers = ms.Node.Layers, Keyed = ms.Keyed,
                Shader = ms.Mat.Shader, Format = ModelBuilder.FormOf(ms.Def.Mesh, uv2: true, vertexColor: ms.Def.VertexColors.Any, bones: ms.Def.SkinNodes != null && ms.Copy == CopyForm.Skin),
                C = new Vector3(ms.Def.Mesh.Bound[0], ms.Def.Mesh.Bound[1], ms.Def.Mesh.Bound[2]), R = ms.Def.Mesh.Bound[3],
            };
            if (ms.Copy == CopyForm.Pose && ms.Board >= 0) { draw.At = World(ms.Board, 0, camLocalFx); draw.Turns = true; }
            all.Add(draw); of.Add((ms, null));
            ms.Node.Layers = 0;
            if (ms.Twin == null) continue;
            all.Add(new SharedDraw { Base = draw.Base, Material = ms.Glow.GetRid(), Layers = ms.Twin.Layers, At = draw.At, Shader = ms.Glow.Shader, Format = draw.Format }); of.Add((ms, null));
            ms.Twin.Layers = 0;
        }
        foreach (var ps in systems)
        {
            all.Add(new SharedDraw { Base = ps.MM.GetRid(), Material = ps.Mat.GetRid(), Layers = ps.Node.Layers, Keyed = ps.Keyed, Shader = ps.Mat.Shader, Format = QuadFormat }); of.Add((null, ps));
            ps.Node.Layers = 0;
        }
        sharedDraws = all.ToArray(); sharedOf = of.ToArray();
        // what each moving mesh reaches over the loop: its bound at steps of the keys, so that no pose is culled
        const int steps = 60;
        double period = Math.Max(scene.Duration, 1.0 / 30);
        for (int k = 0; k < steps; k++)
        {
            t = (float)(period * k / steps);
            foreach (int i in dynNodes) done[i] = false;
            for (int i = 0; i < sharedDraws.Length; i++)
            {
                var draw = sharedDraws[i];
                if (sharedOf[i].Mesh is not { } ms || ms.Copy == CopyForm.Still) continue;
                var (c, r) = CopyBound(ms, draw);
                if (!c.IsFinite() || !float.IsFinite(r)) continue;
                if (ms.Board >= 0) { r += new Vector2(c.X, c.Z).Length(); c.X = c.Z = 0; }   // it turns about the up axis
                var box = new Aabb(c - new Vector3(r, r, r), 2 * new Vector3(r, r, r));
                draw.Box = draw.Box is { } b ? b.Merge(box) : box;
            }
        }
        t = 0;
        foreach (int i in dynNodes) done[i] = false;
    }

    /// <summary>A moving mesh's bound now, in its draw's space.</summary>
    (Vector3 C, float R) CopyBound(MeshState ms, SharedDraw draw)
    {
        if (ms.Copy == CopyForm.Skin) return SkinBoundIn(ms, CopyFrame(ms));
        var b = ms.Def.Mesh.Bound;
        var w = CopyPlace(ms, World(ms.Def.Node, t, camLocalFx), draw.At);
        return (w * new Vector3(b[0], b[1], b[2]), w.Basis.Column0.Length() * b[3]);
    }

    (Vector3, float) SkinBoundIn(MeshState ms, in Transform3D frame)
    {
        var (c, r) = SkinBound(ms.Def);
        return (frame * c, MathF.Abs(r) * frame.Basis.Column0.Length());
    }

    Transform3D CopyFrame(MeshState ms) => World(ms.Def.Node, t, camLocalFx) * ms.SkinFrame * Invert(World(ms.Def.SkinRoot, t, camLocalFx));

    static Transform3D CopyPlace(MeshState ms, in Transform3D node, in Transform3D at)
    {
        var w = ms.HasSkinFrame ? node * ms.SkinFrame : node;
        return ms.Board >= 0 ? at.AffineInverse() * w : w;
    }

    /// <summary>Place for a leader's mesh: its pose or bones go into its material (and its glow mask's) when they changed.</summary>
    void PlaceCopy(MeshState ms, in Transform3D node, bool hide)
    {
        bool finite = true;
        if (ms.Copy == CopyForm.Skin)
        {
            if (hide) { Show(ms, false); return; }
            var frame = CopyFrame(ms);
            finite = frame.IsFinite();
            for (int k = 0; k < ms.Def.SkinNodes.Length && finite; k++)
            {
                var w = frame * World(ms.Def.SkinNodes[k], t, camLocalFx) * ms.CopyBinds[k];
                finite = w.IsFinite();
                if (finite) Rows(ms, k, w);
            }
        }
        else
        {
            var at = ms.Copy == CopyForm.Pose && ms.Board >= 0 ? World(ms.Board, t, camLocalFx) : Transform3D.Identity;
            var w = CopyPlace(ms, node, at);
            finite = w.IsFinite();
            if (ms.Copy == CopyForm.Still) ms.CopyAt = w;
            else if (finite) Rows(ms, 0, w);
        }
        if (finite && ms.CopyDirty)
        {
            ms.CopyDirty = false;
            using var v = Variant.CreateFrom(ms.CopyRows);
            ms.Mat.SetShaderParameter(FxParam.CopyRows, v);
            ms.Glow?.SetShaderParameter(FxParam.CopyRows, v);
        }
        ms.NotFinite = !finite;
        Show(ms, finite && !hide);
    }

    static void Rows(MeshState ms, int k, in Transform3D w)
    {
        var b = w.Basis; var o = w.Origin;
        Put(0, new(b.X.X, b.Y.X, b.Z.X, o.X)); Put(1, new(b.X.Y, b.Y.Y, b.Z.Y, o.Y)); Put(2, new(b.X.Z, b.Y.Z, b.Z.Z, o.Z));
        void Put(int row, Vector4 v)
        {
            ref var old = ref ms.CopyRows[k * 3 + row];
            if (old == v) return;
            old = v; ms.CopyDirty = true;
        }
    }

    /// <summary>After a step: which draws show, where, and the bounds they sort by.</summary>
    void StepSharedDraws()
    {
        for (int i = 0; i < sharedDraws.Length; i++)
        {
            var d = sharedDraws[i];
            if (sharedOf[i].Quads is { } ps)
            {
                d.On = ps.Shown && ps.Count > 0;
                d.At = ps.Node.Transform;
                if (ps.HasKey) { d.C = ps.KeyC; d.R = ps.KeyR; }
                continue;
            }
            var ms = sharedOf[i].Mesh;
            d.On = ms.Drawn;
            if (ms.Copy == CopyForm.Still) { d.At = ms.CopyAt; continue; }
            if (d.Keyed && d.On) (d.C, d.R) = CopyBound(ms, d);
        }
    }

    static void SetupCopy(EffectScene scene, MeshState ms)
    {
        var em = ms.Def;
        ms.Board = Board(scene, em.Node);
        if (ms.Copy == CopyForm.Still) return;
        ms.CopyRows = new Vector4[(ms.Copy == CopyForm.Skin ? CopyBones : 1) * 3];
        if (ms.Copy == CopyForm.Skin) ms.CopyBinds = em.SkinBinds.Select(b => ModelBuilder.ToGodot(b)).ToArray();
        if (ms.Board >= 0) ms.Mat.SetShaderParameter(FxParam.CopyFace, true);
    }
}
