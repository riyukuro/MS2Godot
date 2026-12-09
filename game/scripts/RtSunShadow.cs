using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Godot.Collections;
using Ms2.Formats.Model;

namespace Ms2Godot;

/// <summary>
/// The ray traced sun shadow (the "RT shadows" option, <see cref="Settings.RtShadows"/>, off by default). It replaces the
/// sun's shadow map: the field's casters (<see cref="RtCasterSet"/>, the copies FieldBuilder.AddShadowCells gives the map)
/// are bottom-level structures built once at load under one static top-level structure; characters and npcs that cast the
/// real shadow (<see cref="FieldShadows.ModelCasters"/>) are capsules in a second, small top-level structure rebuilt when
/// one moves. Each frame, after the depth prepass, <see cref="RtSunPass"/> traces one ray per pixel from the depth buffer
/// toward the sun and writes 0 (blocked) or 1 into a screen-sized visibility texture that field_lit's light() reads in
/// place of the shadow map's attenuation (global ms2_sun_vis, switched by ms2_sun_rt). With the option off, or on a
/// device without ray queries, none of this is made and the field draws as before.
/// Adapted in part from MapLoader (mettaursp): the static scene as one acceleration structure per mesh plus instances.
/// </summary>
public partial class RtSunShadow : Node
{
    /// <summary>The most moving casters (character capsules and animated prop meshes) the shadow holds at once (the
    /// nearest are not chosen: characters first, then props, in registration order).</summary>
    public const int BodySlots = 512;

    /// <summary>The field's shadow while one runs (main thread).</summary>
    public static RtSunShadow Current { get; private set; }

    static bool? rayQuery, enabled;

    /// <summary>The rendering device can trace rays from a compute shader (VK_KHR_ray_query). Read once.</summary>
    public static bool DeviceHasRayQuery() =>
        rayQuery ??= RenderingServer.GetRenderingDevice() is { } rd && rd.HasFeature(RenderingDevice.Features.RayQuery);

    static bool Enabled => enabled ??= Settings.RtShadows && DeviceHasRayQuery();

    // ---- the character capsules: a registry the character code fills, read by the running shadow -----------------------

    sealed class Body
    {
        public Node3D Model;
        public Vector3 Centre;
        public int Shape = -1;   // quantised (radius, half height) key, -1 = not fitted
        public ulong NextFit;    // ms of the next fit
    }

    static readonly List<Body> bodies = new();

    /// <summary>A character model that casts the sun's real shadow: it gets a capsule while it is in the field and shown.
    /// Nothing when the option is off.</summary>
    public static void AddCaster(Node3D model)
    {
        if (model == null || !Enabled) return;
        foreach (var b in bodies)
            if (b.Model == model) return;
        bodies.Add(new Body { Model = model, NextFit = 0 });
    }

    /// <summary>The model casts no shadow any more (<see cref="FieldShadows.CastersOff"/>).</summary>
    public static void RemoveCaster(Node3D model)
    {
        if (model == null || bodies.Count == 0) return;
        for (int i = bodies.Count - 1; i >= 0; i--)
            if (bodies[i].Model == model) bodies.RemoveAt(i);
    }

    // ---- the animated field props: their rigid meshes, traced as drawn and moved with their bones each frame ------------

    sealed class Prop
    {
        public MeshInstance3D Instance;
        public ModelMesh Mesh;
    }

    static readonly List<Prop> props = new();

    /// <summary>A mesh of an animated field prop or actor (FieldProps, FieldNpcs actors) that casts the sun's shadow: traced
    /// with its own triangles at the instance's placement while it is shown; a skinned mesh as bound (its rest shape, not the
    /// animated pose). Cutout, blended, billboard and morph meshes are left out. Nothing when the option is off.</summary>
    public static void AddProp(MeshInstance3D instance, ModelMesh mesh)
    {
        if (instance == null || mesh == null || !Enabled || !PropTakes(mesh)) return;
        props.Add(new Prop { Instance = instance, Mesh = mesh });
    }

    /// <summary><see cref="AddProp"/> for every casting mesh of a built model (<see cref="ModelBuilder.Build"/>, which marks
    /// each mesh node with its index in <paramref name="md"/>).</summary>
    public static void AddModel(Node model, ModelData md)
    {
        if (model == null || md == null || !Enabled) return;
        if (model is MeshInstance3D mi && mi.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off && mi.HasMeta(ModelBuilder.MeshIndexMeta)
            && mi.GetMeta(ModelBuilder.MeshIndexMeta).AsInt32() is int i && i >= 0 && i < md.Meshes.Count)
            AddProp(mi, md.Meshes[i]);
        int c = model.GetChildCount();
        for (int k = 0; k < c; k++) AddModel(model.GetChild(k), md);
    }

    static bool PropTakes(ModelMesh m) =>
        m.Positions != null && m.Positions.Length >= 9 && m.Indices != null && m.Indices.Length >= 3
        && !m.NoShadow && !m.AlphaBlendOn && !m.Shimmer && m.Billboard < 0 && m.Morph == null && !RtCasterSet.Cutout(m);

    /// <summary>A capsule shape key: radius and half height rounded up to 4 units (at most 63 steps each).</summary>
    public static int ShapeKey(float radius, float halfHeight) =>
        Math.Clamp((int)MathF.Ceiling(radius / 4f), 1, 63) | Math.Clamp((int)MathF.Ceiling(halfHeight / 4f), 1, 63) << 6;

    public static (float radius, float halfHeight) ShapeOf(int key) => ((key & 63) * 4f, (key >> 6 & 63) * 4f);

    // ---- the node ----------------------------------------------------------------------------------------------------

    public RtSunPass Pass { get; private set; }
    public Texture2Drd Visibility { get; } = new();
    readonly DirectionalLight3D sun;
    readonly List<Texture2D> held = new();   // the cutout base maps, kept alive while the pass samples them
    Rid shown;
    bool live;

    public RtSunShadow() { }

    /// <summary>The shadow of a built field: <paramref name="set"/> placed under <paramref name="world"/> (FieldBuilder.World),
    /// the sun's direction from <paramref name="sun"/>, the cutouts' base maps from <paramref name="baseTexture"/>.</summary>
    public RtSunShadow(RtCasterSet set, Node3D world, DirectionalLight3D sun, Func<ModelMesh, Texture2D> baseTexture)
    {
        Name = "RtSunShadow";
        this.sun = sun;
        var sw = Stopwatch.StartNew();
        var scene = RtScene.Build(set, world.GlobalTransform, m =>
        {
            var t = baseTexture(m);
            if (t == null) return default;
            held.Add(t);
            return RenderingServer.TextureGetRdTexture(t.GetRid());
        });
        scene.PrepMs = sw.Elapsed.TotalMilliseconds;
        var root = world.GetTree()?.Root;
        var size = root?.Size ?? new Vector2I(1920, 1080);
        float scale = Math.Max(root?.Scaling3DScale ?? 1f, 1f);
        var screen = DisplayServer.ScreenGetSize();
        var vis = new Vector2I(Math.Max((int)(size.X * scale), screen.X), Math.Max((int)(size.Y * scale), screen.Y));
        Pass = new RtSunPass();
        Pass.Start(scene, vis);
        Current = this;
    }

    public override void _Process(double delta)
    {
        if (Pass == null) return;
        var vis = Pass.Visibility;
        if (vis.IsValid && vis != shown)
        {
            var old = shown;
            Visibility.TextureRdRid = vis;   // replaced on the render thread
            shown = vis;
            if (old.IsValid) Pass.Retire(old);   // queued after the replace
            if (!live) RenderingServer.GlobalShaderParameterSet("ms2_sun_vis", Visibility);
        }
        if (!live && shown.IsValid && Pass.Frames > 0)
        {
            live = true;
            RenderingServer.GlobalShaderParameterSet("ms2_sun_rt", 1f);
        }
        PublishBodies();
    }

    ulong frameMs;

    /// <summary>The direction toward the sun (the light shines along its -Z).</summary>
    public Vector3 ToSun => sun != null && IsInstanceValid(sun) ? sun.GlobalBasis.Z.Normalized() : Vector3.Up;

    /// <summary>The capsules of the shown characters for this frame, and the direction toward the sun.</summary>
    void PublishBodies()
    {
        frameMs = Time.GetTicksMsec();
        var frame = Pass.Next();
        int n = 0;
        for (int i = bodies.Count - 1; i >= 0; i--)
        {
            var b = bodies[i];
            if (!IsInstanceValid(b.Model)) { bodies.RemoveAt(i); continue; }
            if (n >= BodySlots || !b.Model.IsVisibleInTree()) continue;
            if (frameMs >= b.NextFit) Fit(b, i);
            if (b.Shape < 0) continue;
            var xf = b.Model.GlobalTransform;
            frame.Shapes[n] = b.Shape;
            frame.Meshes[n] = null;
            frame.Transforms[n] = new Transform3D(xf.Basis.Orthonormalized(), xf * b.Centre);
            n++;
        }
        for (int i = props.Count - 1; i >= 0; i--)
        {
            var p = props[i];
            if (!IsInstanceValid(p.Instance)) { props.RemoveAt(i); continue; }
            if (n >= BodySlots || !p.Instance.IsVisibleInTree()) continue;
            frame.Shapes[n] = -1;
            frame.Meshes[n] = p.Mesh;
            frame.Transforms[n] = p.Instance.GlobalTransform;
            n++;
        }
        frame.Count = n;
        frame.ToSun = ToSun;
        Pass.Publish(frame);
    }

    /// <summary>The capsule from the union of the model's mesh boxes in its own space; again about once a second (the
    /// models change equips and mounts), spread over frames by the body's index.</summary>
    void Fit(Body b, int index)
    {
        b.NextFit = frameMs + 1000 + (ulong)(index % 16) * 16;
        if (!b.Model.IsInsideTree() || b.Model.GetViewport() != GetViewport()) { b.Shape = -1; return; }
        var inv = b.Model.GlobalTransform.AffineInverse();
        var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var hi = -lo;
        bool any = false;
        Union(b.Model, inv, ref lo, ref hi, ref any);
        if (!any) { b.Shape = -1; return; }
        var (cx, cy, cz, r, h) = RtCapsule.Fit(lo.X, lo.Y, lo.Z, hi.X, hi.Y, hi.Z);
        if (r < 1f || h < 1f || h > 2000f) { b.Shape = -1; return; }
        // scale: the box is in the model's space, the capsule is placed with the model's rotation only
        var s = b.Model.GlobalBasis.Scale;
        float sh = MathF.Abs(s.Y), sr = (MathF.Abs(s.X) + MathF.Abs(s.Z)) * 0.5f;
        b.Centre = new Vector3(cx, cy, cz);
        b.Shape = ShapeKey(r * sr, h * sh);
    }

    static void Union(Node n, Transform3D inv, ref Vector3 lo, ref Vector3 hi, ref bool any)
    {
        if (n is MeshInstance3D mi && mi.Visible && mi.Mesh != null)
        {
            var box = mi.GetAabb();
            var xf = inv * mi.GlobalTransform;
            for (int k = 0; k < 8; k++)
            {
                var p = xf * box.GetEndpoint(k);
                lo = lo.Min(p);   // perf-ok: Vector3.Min, not LINQ
                hi = hi.Max(p);   // perf-ok: Vector3.Max, not LINQ
            }
            any = true;
        }
        int c = n.GetChildCount();
        for (int i = 0; i < c; i++) Union(n.GetChild(i), inv, ref lo, ref hi, ref any);
    }

    /// <summary>Stops the shadow: field_lit reads the shadow map's term again and the pass frees its device objects.</summary>
    public void Release()
    {
        if (Current == this) Current = null;
        RenderingServer.GlobalShaderParameterSet("ms2_sun_rt", 0f);
        live = false;
        // the global keeps the texture resource: it holds a placeholder from here (queued on the render thread before the
        // free below), so no material is left bound to the freed image
        if (shown.IsValid) Visibility.TextureRdRid = default;
        shown = default;
        Pass?.Release();
        Pass = null;
    }

    public override void _ExitTree()
    {
        if (Current == this) Release();
    }
}

/// <summary>The static part of the ray traced scene, prepared on the main thread: one vertex buffer of every caster mesh
/// (float xyz), one index buffer (indices rebased to that buffer), each mesh's ranges, the instances in Godot world space,
/// and the cutouts' records (their uvs, mesh-local indices and base maps).</summary>
public sealed class RtScene
{
    public byte[] Vertices, Indices, Cuts, CutUvs, CutIndices;
    public int VertexCount;
    public int[] MeshIndexOffset, MeshIndexCount;
    public bool[] MeshCutout;
    public int[] InstanceMesh, InstanceCut;
    public Transform3D[] InstanceTransforms;
    public Rid[] CutTextures;
    public long Triangles;
    public double PrepMs;

    public const uint NoCut = 0xFFFFFF;

    public static RtScene Build(RtCasterSet set, Transform3D world, Func<ModelMesh, Rid> baseTexture)
    {
        var s = new RtScene();
        int meshes = set.Meshes.Count;
        long verts = 0, idx = 0;
        foreach (var m in set.Meshes) { verts += m.Positions.Length / 3; idx += m.Indices.Length - m.Indices.Length % 3; }
        s.VertexCount = (int)verts;
        s.Vertices = new byte[verts * 12];
        s.Indices = new byte[idx * 4];
        s.MeshIndexOffset = new int[meshes];
        s.MeshIndexCount = new int[meshes];
        s.MeshCutout = new bool[meshes];
        var meshCut = new int[meshes];
        var cuts = new List<uint>();
        var uvs = new List<float>();
        var cutIdx = new List<uint>();
        var textures = new List<Rid>();
        var texIndex = new System.Collections.Generic.Dictionary<Rid, int>();
        int vbase = 0, ibase = 0;
        for (int mi = 0; mi < meshes; mi++)
        {
            var m = set.Meshes[mi];
            int nv = m.Positions.Length / 3, ni = m.Indices.Length - m.Indices.Length % 3;
            Buffer.BlockCopy(m.Positions, 0, s.Vertices, vbase * 12, nv * 12);
            for (int i = 0; i < ni; i++)
            {
                int v = Math.Clamp(m.Indices[i], 0, nv - 1);
                BitConverter.TryWriteBytes(s.Indices.AsSpan((ibase + i) * 4), (uint)(v + vbase));
            }
            s.MeshIndexOffset[mi] = ibase;
            s.MeshIndexCount[mi] = ni;
            meshCut[mi] = (int)NoCut;
            if (RtCasterSet.Cutout(m) && m.Uvs.Length >= nv * 2 && baseTexture(m) is { IsValid: true } tex)
            {
                if (!texIndex.TryGetValue(tex, out int ti)) { ti = textures.Count; texIndex[tex] = ti; textures.Add(tex); }
                var (above, below, equal) = m.AlphaTestClip;
                uint clip = (above ? 1u : 0) | (below ? 2u : 0) | (equal ? 4u : 0);
                meshCut[mi] = cuts.Count / 8;
                cuts.Add((uint)(uvs.Count / 2)); cuts.Add((uint)cutIdx.Count); cuts.Add((uint)ti | clip << 24); cuts.Add(BitConverter.SingleToUInt32Bits(m.AlphaTestRef));
                cuts.Add(BitConverter.SingleToUInt32Bits(m.MaterialAlpha)); cuts.Add(0); cuts.Add(0); cuts.Add(0);
                for (int i = 0; i < nv * 2; i++) uvs.Add(m.Uvs[i]);
                for (int i = 0; i < ni; i++) cutIdx.Add((uint)Math.Clamp(m.Indices[i], 0, nv - 1));
                s.MeshCutout[mi] = true;
            }
            vbase += nv;
            ibase += ni;
        }
        int n = set.Instances.Count;
        s.InstanceMesh = new int[n];
        s.InstanceCut = new int[n];
        s.InstanceTransforms = new Transform3D[n];
        for (int i = 0; i < n; i++)
        {
            var inst = set.Instances[i];
            var a = inst.Transform;
            var local = new Transform3D(new Basis(new Vector3(a.Xx, a.Yx, a.Zx), new Vector3(a.Xy, a.Yy, a.Zy), new Vector3(a.Xz, a.Yz, a.Zz)), new Vector3(a.Xt, a.Yt, a.Zt));
            s.InstanceMesh[i] = inst.Mesh;
            s.InstanceCut[i] = meshCut[inst.Mesh];
            s.InstanceTransforms[i] = world * local;
        }
        s.Triangles = set.Triangles;
        if (cuts.Count == 0) { cuts.AddRange(new uint[8]); uvs.AddRange(new float[2]); cutIdx.AddRange(new uint[3]); }
        s.Cuts = new byte[cuts.Count * 4];
        Buffer.BlockCopy(cuts.ToArray(), 0, s.Cuts, 0, s.Cuts.Length);
        s.CutUvs = new byte[uvs.Count * 4];
        Buffer.BlockCopy(uvs.ToArray(), 0, s.CutUvs, 0, s.CutUvs.Length);
        s.CutIndices = new byte[cutIdx.Count * 4];
        Buffer.BlockCopy(cutIdx.ToArray(), 0, s.CutIndices, 0, s.CutIndices.Length);
        s.CutTextures = textures.ToArray();
        return s;
    }
}

/// <summary>
/// The ray traced sun visibility pass (a compositor effect on the field camera, after the depth prepass). Render thread,
/// except <see cref="Start"/>, <see cref="Next"/>, <see cref="Publish"/>, <see cref="Retire"/>, <see cref="Release"/> and
/// the checks' <see cref="Probe"/> / <see cref="Pick"/> / <see cref="ReadVisibility"/>, which queue their work there.
/// </summary>
public partial class RtSunPass : CompositorEffect
{
    const string Trace = @"
#extension GL_EXT_ray_query : require
#extension GL_EXT_nonuniform_qualifier : require
layout(set = 0, binding = 0) uniform accelerationStructureEXT fieldAs;
layout(set = 0, binding = 1) uniform accelerationStructureEXT bodyAs;
layout(set = 0, binding = 4, std140) uniform Frame { mat4 inv_proj; mat4 cam; vec4 to_sun; vec4 params; } f;
layout(set = 0, binding = 5, std430) restrict readonly buffer Cuts { uvec4 cut[]; };
layout(set = 0, binding = 6, std430) restrict readonly buffer Uvs { vec2 cut_uv[]; };
layout(set = 0, binding = 7, std430) restrict readonly buffer Idx { uint cut_idx[]; };
layout(set = 0, binding = 8) uniform sampler2D base_tex[TEXTURES];

// field_lit's alpha test on a cutout's base map: the hit counts unless the test discards the pixel there
bool kept(uint rec, uint prim, vec2 bc) {
	uvec4 a = cut[rec * 2u];
	uvec4 b = cut[rec * 2u + 1u];
	uint k = a.y + prim * 3u;
	vec2 uv = cut_uv[a.x + cut_idx[k]] * (1.0 - bc.x - bc.y) + cut_uv[a.x + cut_idx[k + 1u]] * bc.x + cut_uv[a.x + cut_idx[k + 2u]] * bc.y;
	float al = textureLod(base_tex[nonuniformEXT(a.z & 0xFFFFFFu)], uv, 0.0).a * uintBitsToFloat(b.x);
	uint clip = a.z >> 24;
	float r = uintBitsToFloat(a.w);
	return !((clip & 1u) != 0u && al > r || (clip & 2u) != 0u && al < r || (clip & 4u) != 0u && al == r);
}

bool blocked(vec3 o, vec3 dir, float reach) {
	rayQueryEXT q;
	rayQueryInitializeEXT(q, fieldAs, gl_RayFlagsTerminateOnFirstHitEXT, 0xFF, o, 0.0, dir, reach);
	while (rayQueryProceedEXT(q)) {
		if (rayQueryGetIntersectionTypeEXT(q, false) == gl_RayQueryCandidateIntersectionTriangleEXT
			&& kept(rayQueryGetIntersectionInstanceCustomIndexEXT(q, false), rayQueryGetIntersectionPrimitiveIndexEXT(q, false), rayQueryGetIntersectionBarycentricsEXT(q, false))) {
			rayQueryConfirmIntersectionEXT(q);
		}
	}
	if (rayQueryGetIntersectionTypeEXT(q, true) != gl_RayQueryCommittedIntersectionNoneEXT) return true;
	if (f.params.z < 0.5) return false;
	rayQueryEXT b;
	rayQueryInitializeEXT(b, bodyAs, gl_RayFlagsTerminateOnFirstHitEXT | gl_RayFlagsOpaqueEXT, 0xFF, o, 0.0, dir, reach);
	while (rayQueryProceedEXT(b)) { }
	return rayQueryGetIntersectionTypeEXT(b, true) != gl_RayQueryCommittedIntersectionNoneEXT;
}
";

    const string Screen = @"
layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;
layout(set = 0, binding = 2) uniform sampler2D depth_tex;
layout(set = 0, binding = 3, r8) uniform restrict writeonly image2D vis;

vec3 view_pos(ivec2 p) {
	float d = texelFetch(depth_tex, p, 0).r;
	vec2 ndc = (vec2(p) + 0.5) / f.params.xy * 2.0 - 1.0;
	vec4 v = f.inv_proj * vec4(ndc, d, 1.0);
	return v.xyz / v.w;
}

// the neighbour on the same surface: of the two sides, the one nearer in depth
vec3 side(ivec2 p, ivec2 step, vec3 c, ivec2 size) {
	vec3 a = view_pos(clamp(p + step, ivec2(0), size - 1)) - c;
	vec3 b = c - view_pos(clamp(p - step, ivec2(0), size - 1));
	return abs(a.z) < abs(b.z) ? a : b;
}

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = ivec2(f.params.xy);
	if (any(greaterThanEqual(p, size))) return;
	float d = texelFetch(depth_tex, p, 0).r;
	if (d <= 0.0) { imageStore(vis, p, vec4(1.0)); return; }   // the sky
	vec3 v = view_pos(p);
	vec3 n = cross(side(p, ivec2(1, 0), v, size), side(p, ivec2(0, 1), v, size));
	n = dot(n, n) > 0.0 ? normalize(n) : vec3(0.0, 0.0, 1.0);
	if (dot(n, v) > 0.0) n = -n;   // toward the camera
	vec3 wp = (f.cam * vec4(v, 1.0)).xyz;
	vec3 wn = normalize(mat3(f.cam) * n);
	vec3 o = wp + wn * max(2.0, 0.003 * length(v));
	imageStore(vis, p, vec4(blocked(o, f.to_sun.xyz, 1.0e5) ? 0.0 : 1.0));
}
";

    const string ProbeCode = @"
layout(local_size_x = 64, local_size_y = 1, local_size_z = 1) in;
// two records a ray: its origin, then its direction and reach (reach 0: toward the sun, unbounded)
layout(set = 0, binding = 9, std430) restrict readonly buffer Points { vec4 point[]; };
layout(set = 0, binding = 10, std430) restrict writeonly buffer Hits { uint hit[]; };

void main() {
	uint i = gl_GlobalInvocationID.x;
	if (i >= uint(f.params.w)) return;
	vec4 d = point[i * 2u + 1u];
	hit[i] = (d.w > 0.0 ? blocked(point[i * 2u].xyz, d.xyz, d.w) : blocked(point[i * 2u].xyz, f.to_sun.xyz, 1.0e5)) ? 1u : 0u;
}
";

    const string PickCode = @"
layout(local_size_x = 64, local_size_y = 1, local_size_z = 1) in;
layout(set = 0, binding = 2) uniform sampler2D depth_tex;
// a pixel a record (xy); out: the world position of the surface drawn there (w 1), or w 0 for the sky
layout(set = 0, binding = 9, std430) restrict readonly buffer Pixels { vec4 pixel[]; };
layout(set = 0, binding = 10, std430) restrict writeonly buffer Drawn { vec4 drawn[]; };

void main() {
	uint i = gl_GlobalInvocationID.x;
	if (i >= uint(f.params.w)) return;
	ivec2 p = ivec2(pixel[i].xy);
	float d = texelFetch(depth_tex, p, 0).r;
	vec2 ndc = (vec2(p) + 0.5) / f.params.xy * 2.0 - 1.0;
	vec4 v = f.inv_proj * vec4(ndc, d, 1.0);
	drawn[i] = d <= 0.0 ? vec4(0.0) : vec4((f.cam * vec4(v.xyz / v.w, 1.0)).xyz, 1.0);
}
";

    /// <summary>One frame of capsules from the main thread.</summary>
    public sealed class BodyFrame
    {
        public readonly int[] Shapes = new int[RtSunShadow.BodySlots];
        /// <summary>A prop mesh traced with its own triangles, or null for the capsule of <see cref="Shapes"/>.</summary>
        public readonly ModelMesh[] Meshes = new ModelMesh[RtSunShadow.BodySlots];
        public readonly Transform3D[] Transforms = new Transform3D[RtSunShadow.BodySlots];
        public int Count;
        public Vector3 ToSun = Vector3.Up;
    }

    readonly object gate = new();
    BodyFrame spare = new(), published, current = new();

    /// <summary>Main thread: a frame to fill (the one the render thread is not reading).</summary>
    public BodyFrame Next() { lock (gate) return spare ?? new BodyFrame(); }

    /// <summary>Main thread: the filled frame for the next render callback.</summary>
    public void Publish(BodyFrame f)
    {
        lock (gate)
        {
            spare = published;   // a frame the render thread never took goes back to the main thread
            published = f;
        }
    }

    RenderingDevice rd;
    RtScene scene;
    Vector2I visSize;
    volatile int setup;   // 0 waiting, 1 ready, -1 failed
    Rid shader, pipe, probeShader, probePipe, pickShader, pickPipe, fieldTlas, bodyTlas, vertexBuf, indexBuf, cutBuf, uvBuf, idxBuf, ubo, sampler, white, vis;
    Rid capVerts, capIndex;
    readonly List<Rid> blas = new();
    readonly System.Collections.Generic.Dictionary<int, Rid> capsuleBlas = new();
    readonly List<Rid> shapeBuffers = new();
    readonly System.Collections.Generic.Dictionary<ModelMesh, Rid> propBlas = new();
    Array<RDAccelerationStructureInstance> bodyInstances;
    readonly int[] lastShapes = new int[RtSunShadow.BodySlots];
    readonly ModelMesh[] lastMeshes = new ModelMesh[RtSunShadow.BodySlots];
    readonly Transform3D[] lastTransforms = new Transform3D[RtSunShadow.BodySlots];
    int lastCount = -1, bodyLive;
    Vector3 toSun = Vector3.Up;
    Rid set, setDepth, setVis;
    int textureSlots;
    readonly byte[] uboBytes = new byte[160];
    readonly float[] uboFloats = new float[40];

    // volatile: written on the render thread, read on the main thread
    volatile int frames;
    Rid visOut;
    public int Frames => frames;
    /// <summary>The visibility texture the pass writes (main thread reads it to bind ms2_sun_vis).</summary>
    public Rid Visibility { get { lock (gate) return visOut; } }

    /// <summary>Load figures, set on the render thread once the structures are built.</summary>
    public double BuildGpuMs, PrepMs, VramMb;
    public int BlasCount, InstanceCount;
    public long TriangleCount;
    /// <summary>Per-frame GPU time sums (ms) and frame counts for the body structure build and the visibility pass.</summary>
    public double TlasGpuMs, PassGpuMs;
    public int TlasFrames, PassFrames;
    ulong lastMemory;
    // the GPU times are taken over the first frames alone: the device reports a frame's timestamps a few frames later
    const int TimedFrames = 240, ReadLag = 8;
    int readsLeft = TimedFrames + ReadLag;
    ulong readFrame = ulong.MaxValue;

    public RtSunPass()
    {
        EffectCallbackType = EffectCallbackTypeEnum.PreOpaque;
        AccessResolvedDepth = true;   // with multisampling the pass reads the resolved depth
    }

    /// <summary>Main thread: the structures are built on the render thread in the pass's first callback (inside a frame,
    /// so the device times the build like the per-frame work).</summary>
    public void Start(RtScene s, Vector2I size)
    {
        scene = s;
        visSize = size;
        PrepMs = s.PrepMs;
    }

    const RenderingDevice.BufferCreationBits AsInput = RenderingDevice.BufferCreationBits.DeviceAddressBit | RenderingDevice.BufferCreationBits.AccelerationStructureBuildInputReadOnlyBit;

    void Init()
    {
        if (setup != 0 || scene == null) return;
        rd = RenderingServer.GetRenderingDevice();
        if (rd == null || !rd.HasFeature(RenderingDevice.Features.RayQuery)) { Fail("no ray query"); return; }
        var sw = Stopwatch.StartNew();
        ulong before = rd.GetMemoryUsage(RenderingDevice.MemoryType.Total);
        textureSlots = 1;
        while (textureSlots < Math.Max(scene.CutTextures.Length, 1)) textureSlots <<= 1;
        if (textureSlots > 1024) { Fail($"{scene.CutTextures.Length} cutout textures"); return; }
        if (!Compile(Screen, out shader, out pipe)) { Fail("shader"); return; }
        rd.CaptureTimestamp("rt shadow build start");
        if (scene.VertexCount > 0)
        {
            vertexBuf = rd.VertexBufferCreate((uint)scene.Vertices.Length, scene.Vertices, AsInput);
            indexBuf = rd.IndexBufferCreate((uint)(scene.Indices.Length / 4), RenderingDevice.IndexBufferFormat.Uint32, scene.Indices, false, AsInput);
        }
        var instances = new Array<RDAccelerationStructureInstance>();   // perf-ok: once per field load
        for (int mi = 0; mi < scene.MeshIndexCount.Length; mi++)
        {
            using var g = new RDAccelerationStructureGeometry
            {
                VertexBuffer = vertexBuf, VertexOffset = 0, VertexCount = (uint)scene.VertexCount, VertexStride = 12,
                VertexFormat = RenderingDevice.DataFormat.R32G32B32Sfloat,
                IndexBuffer = indexBuf, IndexOffset = (uint)(scene.MeshIndexOffset[mi] * 4), IndexCount = (uint)scene.MeshIndexCount[mi],
                Flags = scene.MeshCutout[mi] ? 0 : RenderingDevice.AccelerationStructureGeometryFlagBits.OpaqueBit,
            };
            var b = rd.BlasCreate(new Array<RDAccelerationStructureGeometry> { g }, RenderingDevice.AccelerationStructureFlagBits.PreferFastTraceBit);   // perf-ok: once per distinct mesh, at load
            rd.BlasBuild(b);
            blas.Add(b);
        }
        for (int i = 0; i < scene.InstanceMesh.Length; i++)
            instances.Add(new RDAccelerationStructureInstance
            {
                Blas = blas[scene.InstanceMesh[i]], Transform = scene.InstanceTransforms[i], Mask = 0xFF,
                Flags = RenderingDevice.AccelerationStructureInstanceFlagBits.TriangleFacingCullDisableBit,
                HitSbtRange = 1L << 32, Id = (uint)scene.InstanceCut[i],
            });
        // a field with no caster still gets a structure: one capsule out of every ray's mask
        if (instances.Count == 0) instances.Add(Hidden(Capsule(RtSunShadow.ShapeKey(4, 4))));
        fieldTlas = rd.TlasCreate((uint)instances.Count, RenderingDevice.AccelerationStructureFlagBits.PreferFastTraceBit);
        rd.TlasBuild(fieldTlas, instances);
        foreach (var inst in instances) inst.Dispose();

        bodyTlas = rd.TlasCreate(RtSunShadow.BodySlots, RenderingDevice.AccelerationStructureFlagBits.PreferFastBuildBit);
        bodyInstances = new Array<RDAccelerationStructureInstance> { Hidden(Capsule(RtSunShadow.ShapeKey(4, 4))) };   // perf-ok: once per field load
        rd.TlasBuild(bodyTlas, bodyInstances);
        rd.CaptureTimestamp("rt shadow build end");

        cutBuf = rd.StorageBufferCreate((uint)scene.Cuts.Length, scene.Cuts);
        uvBuf = rd.StorageBufferCreate((uint)scene.CutUvs.Length, scene.CutUvs);
        idxBuf = rd.StorageBufferCreate((uint)scene.CutIndices.Length, scene.CutIndices);
        ubo = rd.UniformBufferCreate((uint)uboBytes.Length, uboBytes);
        sampler = rd.SamplerCreate(new RDSamplerState
        {
            MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear,
            RepeatU = RenderingDevice.SamplerRepeatMode.Repeat, RepeatV = RenderingDevice.SamplerRepeatMode.Repeat,
        });
        white = rd.TextureCreate(new RDTextureFormat { Format = RenderingDevice.DataFormat.R8G8B8A8Unorm, Width = 1, Height = 1, UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanUpdateBit }, new RDTextureView(), new Array<byte[]> { new byte[] { 255, 255, 255, 255 } });   // perf-ok: once per field load
        NewVis(visSize);
        BlasCount = blas.Count;
        InstanceCount = scene.InstanceMesh.Length;
        TriangleCount = scene.Triangles;
        BuildCpuMs = sw.Elapsed.TotalMilliseconds;
        lastMemory = rd.GetMemoryUsage(RenderingDevice.MemoryType.Total);
        VramMb = (lastMemory - before) / (1024.0 * 1024.0);
        scene.Vertices = scene.Indices = null;   // on the device now
        setup = 1;
        GD.Print($"rt shadow: {BlasCount} meshes, {InstanceCount} instances, {TriangleCount} triangles, {scene.CutTextures.Length} cutout maps; prep {PrepMs:F1} ms, build {BuildCpuMs:F1} ms cpu, device memory +{VramMb:F1} MB");
    }

    /// <summary>The structure build's CPU time on the render thread (the GPU time follows in <see cref="BuildGpuMs"/>).</summary>
    public double BuildCpuMs;

    void Fail(string why)
    {
        GD.PushError("rt shadow: " + why);
        setup = -1;
    }

    bool Compile(string body, out Rid sh, out Rid pl)
    {
        sh = pl = default;
        var spirv = rd.ShaderCompileSpirVFromSource(new RDShaderSource
        {
            Language = RenderingDevice.ShaderLanguage.Glsl,
            SourceCompute = "#version 460\n" + $"#define TEXTURES {textureSlots}\n" + Trace + body,
        });
        if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
        {
            GD.PushError("rt shadow shader: " + spirv.CompileErrorCompute);
            return false;
        }
        sh = rd.ShaderCreateFromSpirV(spirv);
        pl = rd.ComputePipelineCreate(sh);
        return pl.IsValid;
    }

    static RDAccelerationStructureInstance Hidden(Rid b) => new()
    {
        Blas = b, Transform = Transform3D.Identity, Mask = 0, HitSbtRange = 1L << 32, Id = RtScene.NoCut,
        Flags = RenderingDevice.AccelerationStructureInstanceFlagBits.TriangleFacingCullDisableBit,
    };

    /// <summary>The bottom-level structure of a capsule shape, built the first time the shape is asked for.</summary>
    Rid Capsule(int key)
    {
        if (capsuleBlas.TryGetValue(key, out var b)) return b;
        var (r, h) = RtSunShadow.ShapeOf(key);
        var (pos, idx) = RtCapsule.Mesh(r, Math.Max(h, r));
        b = Solid(pos, idx, pos.Length);
        capsuleBlas[key] = b;
        return b;
    }

    /// <summary>The bottom-level structure of a prop mesh (its file triangles, both faces traced), built the first time the
    /// mesh is shown. The mesh's arrays are not changed after load, so the render thread reads them as they are.</summary>
    Rid PropMesh(ModelMesh m)
    {
        if (propBlas.TryGetValue(m, out var b)) return b;
        int nv = m.Positions.Length / 3, ni = m.Indices.Length - m.Indices.Length % 3;
        var idx = new int[ni];
        for (int i = 0; i < ni; i++) idx[i] = Math.Clamp(m.Indices[i], 0, nv - 1);
        b = Solid(m.Positions, idx, nv * 3);
        propBlas[m] = b;
        return b;
    }

    /// <summary>An opaque bottom-level structure from float xyz positions (the first <paramref name="floats"/>) and a
    /// triangle list.</summary>
    Rid Solid(float[] pos, int[] idx, int floats)
    {
        var vb = new byte[floats * 4];
        Buffer.BlockCopy(pos, 0, vb, 0, vb.Length);
        var ib = new byte[idx.Length * 4];
        Buffer.BlockCopy(idx, 0, ib, 0, ib.Length);
        var v = rd.VertexBufferCreate((uint)vb.Length, vb, AsInput);
        var i = rd.IndexBufferCreate((uint)idx.Length, RenderingDevice.IndexBufferFormat.Uint32, ib, false, AsInput);
        shapeBuffers.Add(v);
        shapeBuffers.Add(i);
        using var g = new RDAccelerationStructureGeometry
        {
            VertexBuffer = v, VertexCount = (uint)(floats / 3), VertexStride = 12, VertexFormat = RenderingDevice.DataFormat.R32G32B32Sfloat,
            IndexBuffer = i, IndexCount = (uint)idx.Length, Flags = RenderingDevice.AccelerationStructureGeometryFlagBits.OpaqueBit,
        };
        var b = rd.BlasCreate(new Array<RDAccelerationStructureGeometry> { g }, RenderingDevice.AccelerationStructureFlagBits.PreferFastTraceBit);   // perf-ok: once per distinct prop mesh or capsule size
        rd.BlasBuild(b);
        return b;
    }

    void NewVis(Vector2I size)
    {
        var t = rd.TextureCreate(new RDTextureFormat
        {
            Format = RenderingDevice.DataFormat.R8Unorm, Width = (uint)size.X, Height = (uint)size.Y,
            UsageBits = RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanCopyFromBit,
        }, new RDTextureView());
        visSize = size;
        vis = t;
        lock (gate) visOut = t;
    }

    /// <summary>Main thread: frees a visibility texture the field shaders no longer read (queued after its replacement).</summary>
    public void Retire(Rid old) => RenderingServer.CallOnRenderThread(Callable.From(() => { if (rd != null && old.IsValid && old != vis) rd.FreeRid(old); }));

    /// <summary>The bodies' structure from the newest published frame: rebuilt only when a capsule moved, changed shape,
    /// came or went.</summary>
    void UpdateBodies()
    {
        lock (gate)
        {
            if (published != null)
            {
                (current, published) = (published, null);
                spare ??= new BodyFrame();
            }
        }
        var f = current;
        toSun = f.ToSun;
        int n = f.Count;
        bool changed = n != lastCount;
        for (int i = 0; i < n && !changed; i++)
            changed = f.Shapes[i] != lastShapes[i] || f.Meshes[i] != lastMeshes[i] || !f.Transforms[i].IsEqualApprox(lastTransforms[i]);
        if (!changed) return;
        while (bodyInstances.Count < Math.Max(n, 1)) bodyInstances.Add(Hidden(Capsule(RtSunShadow.ShapeKey(4, 4))));
        for (int i = 0; i < n; i++)
        {
            var inst = bodyInstances[i];
            if (f.Shapes[i] != lastShapes[i] || f.Meshes[i] != lastMeshes[i] || i >= lastCount)
                inst.Blas = f.Meshes[i] is { } m ? PropMesh(m) : Capsule(f.Shapes[i]);
            inst.Transform = f.Transforms[i];
            inst.Mask = 0xFF;
            lastShapes[i] = f.Shapes[i];
            lastMeshes[i] = f.Meshes[i];
            lastTransforms[i] = f.Transforms[i];
        }
        for (int i = n; i < Math.Max(lastCount, 1); i++)
        {
            if (i >= bodyInstances.Count) break;
            bodyInstances[i].Mask = 0;
            lastShapes[i] = -1;
            lastMeshes[i] = null;
        }
        lastCount = n;
        bodyLive = n;
        bool timed = frames < TimedFrames;
        if (timed) rd.CaptureTimestamp("rt shadow bodies start");
        rd.TlasBuild(bodyTlas, bodyInstances);
        if (timed) rd.CaptureTimestamp("rt shadow bodies end");
    }

    /// <summary>Last frame's timestamps (the device reports a frame's once it has finished).</summary>
    void ReadTimes()
    {
        ulong at = rd.GetCapturedTimestampsFrame();
        if (at == readFrame) return;   // another view's callback in the same frame
        readFrame = at;
        uint count = rd.GetCapturedTimestampsCount();
        ulong buildStart = 0, bodiesStart = 0, passStart = 0;
        for (uint i = 0; i < count; i++)
        {
            string name = rd.GetCapturedTimestampName(i);
            ulong t = rd.GetCapturedTimestampGpuTime(i);
            switch (name)
            {
                case "rt shadow build start": buildStart = t; break;
                case "rt shadow build end": if (buildStart > 0 && BuildGpuMs == 0) BuildGpuMs = (t - buildStart) / 1e6; break;
                case "rt shadow bodies start": bodiesStart = t; break;
                case "rt shadow bodies end": if (bodiesStart > 0) { TlasGpuMs += (t - bodiesStart) / 1e6; TlasFrames++; } break;
                case "rt shadow pass start": passStart = t; break;
                case "rt shadow pass end": if (passStart > 0) { PassGpuMs += (t - passStart) / 1e6; PassFrames++; } break;
            }
        }
    }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData)
    {
        using var data = renderData;
        if (effectCallbackType != (int)EffectCallbackTypeEnum.PreOpaque) return;
        if (setup == 0) { Init(); return; }
        if (setup != 1) return;
        using var sceneBuffers = renderData.GetRenderSceneBuffers();
        if (sceneBuffers is not RenderSceneBuffersRD buffers) return;
        var size = buffers.GetInternalSize();
        if (size.X < 1 || size.Y < 1) return;
        if (readsLeft > 0) { readsLeft--; ReadTimes(); }
        if (size.X > visSize.X || size.Y > visSize.Y)
        {
            // a bigger view: a new texture the main thread binds; the old one is freed once it no longer reads it
            NewVis(new Vector2I(Math.Max(size.X, visSize.X), Math.Max(size.Y, visSize.Y)));
            return;
        }
        UpdateBodies();
        using var sd = renderData.GetRenderSceneData();
        if (sd == null) return;
        var invProj = sd.GetCamProjection().Inverse();
        var cam = sd.GetCamTransform();
        var u = uboFloats;
        for (int c = 0; c < 4; c++)
        {
            var col = invProj[c];
            u[c * 4] = col.X; u[c * 4 + 1] = col.Y; u[c * 4 + 2] = col.Z; u[c * 4 + 3] = col.W;
        }
        Col(u, 16, cam.Basis.Column0, 0); Col(u, 20, cam.Basis.Column1, 0); Col(u, 24, cam.Basis.Column2, 0); Col(u, 28, cam.Origin, 1);
        Col(u, 32, toSun.Normalized(), 0);
        u[36] = size.X; u[37] = size.Y; u[38] = bodyLive > 0 ? 1 : 0; u[39] = 0;
        Buffer.BlockCopy(u, 0, uboBytes, 0, uboBytes.Length);
        rd.BufferUpdate(ubo, 0, (uint)uboBytes.Length, uboBytes);
        var depth = buffers.GetDepthLayer(0, false);
        if (!set.IsValid || !rd.UniformSetIsValid(set) || depth != setDepth || vis != setVis)
        {
            set = Uniforms(shader, depth, vis, default, default);
            setDepth = depth;
            setVis = vis;
        }
        bool timed = frames < TimedFrames;
        if (timed) rd.CaptureTimestamp("rt shadow pass start");
        long list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, pipe);
        rd.ComputeListBindUniformSet(list, set, 0);
        rd.ComputeListDispatch(list, (uint)(size.X + 7) / 8, (uint)(size.Y + 7) / 8, 1);
        rd.ComputeListEnd();
        if (timed) rd.CaptureTimestamp("rt shadow pass end");
        frames++;
        if (pickPixels != null) RunPick(depth);
    }

    Vector2I[] pickPixels;
    Action<Vector3?[]> pickDone;

    /// <summary>Check helper (main thread): the world position of the surface the next frame draws at each pixel (from its
    /// depth buffer), null where it draws the sky, answered on the main thread by <paramref name="done"/>.</summary>
    public void Pick(Vector2I[] pixels, Action<Vector3?[]> done) => RenderingServer.CallOnRenderThread(Callable.From(() =>
    {
        if (setup != 1 || pixels.Length == 0) { Callable.From(() => done(null)).CallDeferred(); return; }
        pickPixels = pixels;
        pickDone = done;
    }));

    void RunPick(Rid depth)
    {
        var pixels = pickPixels;
        var done = pickDone;
        pickPixels = null;
        pickDone = null;
        if (!pickPipe.IsValid && !Compile(PickCode, out pickShader, out pickPipe)) { Callable.From(() => done(null)).CallDeferred(); return; }
        var pf = new float[pixels.Length * 4];
        for (int i = 0; i < pixels.Length; i++) { pf[i * 4] = pixels[i].X; pf[i * 4 + 1] = pixels[i].Y; }
        var pb = new byte[pf.Length * 4];
        Buffer.BlockCopy(pf, 0, pb, 0, pb.Length);
        var pbuf = rd.StorageBufferCreate((uint)pb.Length, pb);
        var obuf = rd.StorageBufferCreate((uint)pb.Length, new byte[pb.Length]);
        uboFloats[39] = pixels.Length;
        Buffer.BlockCopy(uboFloats, 0, uboBytes, 0, uboBytes.Length);
        rd.BufferUpdate(ubo, 0, (uint)uboBytes.Length, uboBytes);
        var s = Uniforms(pickShader, depth, default, pbuf, obuf);
        long list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, pickPipe);
        rd.ComputeListBindUniformSet(list, s, 0);
        rd.ComputeListDispatch(list, (uint)(pixels.Length + 63) / 64, 1, 1);
        rd.ComputeListEnd();
        var raw = rd.BufferGetData(obuf, 0, (uint)pb.Length);
        rd.FreeRid(pbuf);
        rd.FreeRid(obuf);
        var outF = new float[pf.Length];
        Buffer.BlockCopy(raw, 0, outF, 0, raw.Length);
        var at = new Vector3?[pixels.Length];
        for (int i = 0; i < at.Length; i++)
            if (outF[i * 4 + 3] > 0.5f) at[i] = new Vector3(outF[i * 4], outF[i * 4 + 1], outF[i * 4 + 2]);
        Callable.From(() => done(at)).CallDeferred();
    }

    static void Col(float[] u, int at, Vector3 v, float w) { u[at] = v.X; u[at + 1] = v.Y; u[at + 2] = v.Z; u[at + 3] = w; }

    /// <summary>The uniform set of the screen pass (depth and vis) or the probe (points and hits).</summary>
    Rid Uniforms(Rid sh, Rid depth, Rid visTex, Rid points, Rid hits)
    {
        var list = new Array<RDUniform>();   // perf-ok: on a new view size, a probe or a pick, not per frame
        void Add(RenderingDevice.UniformType type, int binding, params Rid[] ids)
        {
            var r = new RDUniform { UniformType = type, Binding = binding };   // perf-ok: disposed after UniformSetCreate below
            foreach (var id in ids) r.AddId(id);
            list.Add(r);
        }
        Add(RenderingDevice.UniformType.AccelerationStructure, 0, fieldTlas);
        Add(RenderingDevice.UniformType.AccelerationStructure, 1, bodyTlas);
        if (depth.IsValid) Add(RenderingDevice.UniformType.SamplerWithTexture, 2, sampler, depth);
        if (visTex.IsValid) Add(RenderingDevice.UniformType.Image, 3, visTex);
        Add(RenderingDevice.UniformType.UniformBuffer, 4, ubo);
        Add(RenderingDevice.UniformType.StorageBuffer, 5, cutBuf);
        Add(RenderingDevice.UniformType.StorageBuffer, 6, uvBuf);
        Add(RenderingDevice.UniformType.StorageBuffer, 7, idxBuf);
        var tex = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = 8 };   // perf-ok: disposed after UniformSetCreate below
        for (int i = 0; i < textureSlots; i++)
        {
            tex.AddId(sampler);
            tex.AddId(i < scene.CutTextures.Length && scene.CutTextures[i].IsValid ? scene.CutTextures[i] : white);
        }
        list.Add(tex);
        if (points.IsValid) Add(RenderingDevice.UniformType.StorageBuffer, 9, points);
        if (hits.IsValid) Add(RenderingDevice.UniformType.StorageBuffer, 10, hits);
        var s = rd.UniformSetCreate(list, sh, 0);
        foreach (var r in list) r.Dispose();

        return s;
    }

    /// <summary>Check helper (main thread): whether a ray from each world point is blocked by the same structures, answered
    /// on the main thread by <paramref name="done"/> (true = blocked). Point i's ray runs along <paramref name="dirs"/>[i] for
    /// <paramref name="reach"/>[i] units, or toward the sun without end where the reach is 0 (or the arrays are null).</summary>
    public void Probe(Vector3[] points, Vector3[] dirs, float[] reach, Action<bool[]> done) => RenderingServer.CallOnRenderThread(Callable.From(() =>
    {
        if (setup != 1 || points.Length == 0) { Callable.From(() => done(null)).CallDeferred(); return; }
        if (!probePipe.IsValid && !Compile(ProbeCode, out probeShader, out probePipe)) { Callable.From(() => done(null)).CallDeferred(); return; }
        var pb = new byte[points.Length * 32];
        var pf = new float[points.Length * 8];
        for (int i = 0; i < points.Length; i++)
        {
            Col(pf, i * 8, points[i], 0);
            if (dirs != null && reach != null && reach[i] > 0) Col(pf, i * 8 + 4, dirs[i].Normalized(), reach[i]);
        }
        Buffer.BlockCopy(pf, 0, pb, 0, pb.Length);
        var pbuf = rd.StorageBufferCreate((uint)pb.Length, pb);
        var hbuf = rd.StorageBufferCreate((uint)(points.Length * 4), new byte[points.Length * 4]);
        // the frame block with the point count; the screen pass writes it again next frame
        uboFloats[39] = points.Length;
        Col(uboFloats, 32, toSun.Normalized(), 0);
        Buffer.BlockCopy(uboFloats, 0, uboBytes, 0, uboBytes.Length);
        rd.BufferUpdate(ubo, 0, (uint)uboBytes.Length, uboBytes);
        var s = Uniforms(probeShader, default, default, pbuf, hbuf);
        long list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, probePipe);
        rd.ComputeListBindUniformSet(list, s, 0);
        rd.ComputeListDispatch(list, (uint)(points.Length + 63) / 64, 1, 1);
        rd.ComputeListEnd();
        var raw = rd.BufferGetData(hbuf, 0, (uint)(points.Length * 4));
        rd.FreeRid(pbuf);
        rd.FreeRid(hbuf);
        var hit = new bool[points.Length];
        for (int i = 0; i < hit.Length; i++) hit[i] = BitConverter.ToUInt32(raw, i * 4) != 0;
        Callable.From(() => done(hit)).CallDeferred();
    }));

    /// <summary>Check helper (main thread): the visibility texture's pixels (row length = its width) and its size.</summary>
    public void ReadVisibility(Action<byte[], Vector2I> done) => RenderingServer.CallOnRenderThread(Callable.From(() =>
    {
        if (setup != 1) { Callable.From(() => done(null, default)).CallDeferred(); return; }
        var px = rd.TextureGetData(vis, 0);
        var size = visSize;
        Callable.From(() => done(px, size)).CallDeferred();
    }));

    /// <summary>Main thread: frees the device objects on the render thread after the frames already queued.</summary>
    public void Release() => RenderingServer.CallOnRenderThread(Callable.From(FreeRids));

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete) FreeRids();
    }

    void FreeRids()
    {
        if (rd == null) return;
        setup = -1;
        void Free(ref Rid r) { if (r.IsValid) rd.FreeRid(r); r = default; }
        Free(ref fieldTlas); Free(ref bodyTlas);
        foreach (var b in blas) rd.FreeRid(b);
        blas.Clear();
        foreach (var b in capsuleBlas.Values) rd.FreeRid(b);
        capsuleBlas.Clear();
        foreach (var b in propBlas.Values) rd.FreeRid(b);
        propBlas.Clear();
        foreach (var b in shapeBuffers) rd.FreeRid(b);
        shapeBuffers.Clear();
        Free(ref vertexBuf); Free(ref indexBuf); Free(ref cutBuf); Free(ref uvBuf); Free(ref idxBuf); Free(ref ubo);
        Free(ref vis); Free(ref white); Free(ref sampler);
        Free(ref pickShader); Free(ref probeShader); Free(ref shader);   // frees the pipelines too
        pickPipe = probePipe = pipe = set = default;
        if (bodyInstances != null)
        {
            foreach (var i in bodyInstances) i.Dispose();
            bodyInstances = null;
        }
        rd = null;
    }
}
