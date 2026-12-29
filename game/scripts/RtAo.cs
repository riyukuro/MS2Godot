using System;
using System.Collections.Generic;
using Godot;
using Godot.Collections;

namespace Ms2Godot;

/// <summary>
/// The ray traced ambient occlusion (the "RT ambient occlusion" option, <see cref="Settings.RtAo"/>, off by default): a
/// screen texture of how much of each pixel's ambient light reaches it, which field_lit multiplies into the ambient terms
/// only (global ms2_ao, switched by ms2_ao_rt); the sun-lit term, emission, glow, fog and the blended forms keep theirs.
/// <see cref="RtAoPass"/> traces short rays from the depth buffer against the field's static casters (the
/// <see cref="RtStructure"/> the ray traced sun shadow shares), filters them over frames and neighbours, and darkens under
/// the characters with one capsule each (<see cref="AddBody"/>). With the option off, or on a device without ray queries,
/// none of this is made and the field draws as before.
/// </summary>
public partial class RtAmbientOcclusion : Node
{
    /// <summary>The field's occlusion while one runs (main thread).</summary>
    public static RtAmbientOcclusion Current { get; private set; }

    /// <summary>The option is on and the device can trace (read when a character registers).</summary>
    public static bool Enabled => RtGate.AoActive(Settings.RtAo, rayQuery);   // the off path asks the device nothing
    static readonly Func<bool> rayQuery = RtSunShadow.DeviceHasRayQuery;

    public RtAoPass Pass { get; private set; }
    public Texture2Drd Occlusion { get; } = new();
    Rid shown;
    bool live;

    public RtAmbientOcclusion() { }

    /// <summary>The occlusion of a built field: its static casters in <paramref name="structure"/> (RtStructure.ForField).</summary>
    public RtAmbientOcclusion(RtStructure structure)
    {
        Name = "RtAmbientOcclusion";
        Pass = new RtAoPass();
        Pass.Start(structure, structure.ScreenSize);
        Current = this;
    }

    // ---- the character capsules: a registry the character code fills (FieldShadows), read by the running pass ----------

    sealed class Body
    {
        public Node3D Model;
        public Vector3 Centre;   // the capsule's centre in the model's space
        public float Radius = -1f, Half;   // world units (the model's scale applied); radius < 0: not fitted
        public ulong NextFit;    // ms of the next fit
        public bool Shown;       // visible in the tree at the last fit (read about once a second, not per frame)
    }

    static readonly List<Body> bodies = new();

    /// <summary>A character model: it gets a capsule while it is in the field and shown. While a field's pass runs it takes
    /// every model until the field ends (the field decided at its build; an option turned off mid-map keeps the map's
    /// occlusion whole, not mixed); between fields the option decides, so a model built before the next build is in it.
    /// Nothing when the option is off and no pass runs.</summary>
    public static void AddBody(Node3D model)
    {
        if (model == null || (Current == null && !Enabled)) return;
        bodies.RemoveAll(static b => !IsInstanceValid(b.Model));   // freed models never call RemoveBody (not per frame)
        foreach (var b in bodies)
            if (b.Model == model) return;
        bodies.Add(new Body { Model = model });
    }

    /// <summary>The model is out of the sun's shadow (<see cref="FieldShadows.CastersOff"/>): no capsule either.</summary>
    public static void RemoveBody(Node3D model)
    {
        if (model == null || bodies.Count == 0) return;
        for (int i = bodies.Count - 1; i >= 0; i--)
            if (bodies[i].Model == model) bodies.RemoveAt(i);
    }

    /// <summary>Characters registered for a capsule (a check).</summary>
    public static int BodyCount => bodies.Count;

    /// <summary>Capsules handed to the pass in the last frame: the shown, fitted characters nearest the camera (a check).</summary>
    public int Capsules { get; private set; }

    readonly float[] capsules = new float[RtAoMath.BodySlots * 8];
    readonly List<(float dist, int index, Transform3D xf)> near = new();
    ulong frameMs;

    /// <summary>The fields' shaders take the occlusion (the global switch is on).</summary>
    public bool Shown => live;

    public override void _Process(double delta)
    {
        if (Pass == null) return;
        var tex = Pass.Output;
        if (tex.IsValid && tex != shown)
        {
            var old = shown;
            Occlusion.TextureRdRid = tex;   // replaced on the render thread
            shown = tex;
            if (old.IsValid) Pass.Retire(old);   // queued after the replace
            if (!live) RenderingServer.GlobalShaderParameterSet("ms2_ao", Occlusion);
        }
        if (!live && shown.IsValid && Pass.Frames > 0)
        {
            live = true;
            RenderingServer.GlobalShaderParameterSet("ms2_ao_rt", 1f);
        }
        PublishBodies();
    }

    /// <summary>The capsules of the shown characters nearest the camera, for the next frames.</summary>
    void PublishBodies()
    {
        frameMs = Time.GetTicksMsec();
        var eye = GetViewport()?.GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
        near.Clear();
        for (int i = bodies.Count - 1; i >= 0; i--)
        {
            var b = bodies[i];
            if (!IsInstanceValid(b.Model)) { bodies.RemoveAt(i); continue; }
            if (frameMs >= b.NextFit) Fit(b, i);   // also reads whether the model is shown (up to a second late)
            if (!b.Shown || b.Radius < 0f) continue;
            var xf = b.Model.GlobalTransform;   // the one Godot call a shown body costs a frame
            near.Add((xf.Origin.DistanceSquaredTo(eye), i, xf));
        }
        if (near.Count > RtAoMath.BodySlots) near.Sort(static (a, b) => a.dist.CompareTo(b.dist));
        int n = Math.Min(near.Count, RtAoMath.BodySlots);
        for (int k = 0; k < n; k++)
        {
            var b = bodies[near[k].index];
            var xf = near[k].xf;
            var c = xf * b.Centre;
            var up = xf.Basis.Y.Normalized() * Math.Max(b.Half - b.Radius, 0f);
            Put(capsules, k * 8, c - up, b.Radius);
            Put(capsules, k * 8 + 4, c + up, 0f);
        }
        Capsules = n;
        Pass.SetBodies(capsules, n);
    }

    static void Put(float[] u, int at, Vector3 v, float w) { u[at] = v.X; u[at + 1] = v.Y; u[at + 2] = v.Z; u[at + 3] = w; }

    /// <summary>The capsule from the union of the model's mesh boxes in its own space (<see cref="RtAoMath.Capsule"/>);
    /// again about once a second (the models change equips and mounts), spread over frames by the body's index.</summary>
    void Fit(Body b, int index)
    {
        b.NextFit = frameMs + 1000 + (ulong)(index % 16) * 16;
        b.Radius = -1f;
        b.Shown = b.Model.IsVisibleInTree();
        if (!b.Shown) return;
        if (!b.Model.IsInsideTree() || b.Model.GetViewport() != GetViewport()) return;
        var at = b.Model.GlobalTransform;
        if (!Volume.Has(at)) return;   // scaled to nothing: it darkens nothing
        var inv = at.AffineInverse();
        var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var hi = -lo;
        bool any = false;
        Union(b.Model, inv, ref lo, ref hi, ref any);
        if (!any) return;
        var (cx, cy, cz, r, h) = RtAoMath.Capsule(lo.X, lo.Y, lo.Z, hi.X, hi.Y, hi.Z);
        if (r < 1f || h < 1f || h > 2000f) return;
        // the box is in the model's space: its scale applies to the capsule's size (placed with the model's rotation only)
        var s = b.Model.GlobalBasis.Scale;
        b.Centre = new Vector3(cx, cy, cz);
        b.Radius = r * (MathF.Abs(s.X) + MathF.Abs(s.Z)) * 0.5f;
        b.Half = h * MathF.Abs(s.Y);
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
        foreach (var c in n.GetChildren())   // perf-ok: about once a second a character, spread over frames
            if (c is Node3D { Visible: true } c3) Union(c3, inv, ref lo, ref hi, ref any);
    }

    /// <summary>Stops the occlusion: field_lit takes its ambient light whole again and the pass frees its device objects.</summary>
    public void Release()
    {
        if (Current == this) Current = null;
        if (!Settings.RtAo) bodies.Clear();   // the option turned off: no registry keeps freed or idle models
        RenderingServer.GlobalShaderParameterSet("ms2_ao_rt", 0f);
        live = false;
        // the global keeps the texture resource with a placeholder from here (queued before the free below)
        if (shown.IsValid) Occlusion.TextureRdRid = default;
        shown = default;
        Pass?.Release();
        Pass = null;
    }

    public override void _ExitTree()
    {
        if (Current == this) Release();
    }
}

/// <summary>
/// The ray traced ambient occlusion pass (a compositor effect on the field camera, after the depth prepass and the sun
/// pass). Two dispatches a frame: at half resolution, <see cref="RtAoMath.Rays"/> cosine-weighted rays a pixel out to
/// <see cref="RtAoMath.Radius"/> against the field's <see cref="RtStructure"/>, blended into the pixel's reprojected history
/// (<see cref="RtAoMath.Blend"/>, <see cref="RtAoMath.Accept"/>); at full resolution, a depth-aware gather of that history
/// (<see cref="RtAoMath.TapWeight"/>) times the characters' capsules (<see cref="RtAoMath.Body"/>), into the texture field_lit
/// reads. Render thread, except <see cref="Start"/>, <see cref="SetBodies"/>, <see cref="Retire"/>, <see cref="Release"/>
/// and the check's <see cref="ReadOcclusion"/>.
/// </summary>
public partial class RtAoPass : CompositorEffect
{
    const string FrameBlock = @"
// inv_proj, cam: this frame's; prev_view (world to view), prev_proj: the last frame's. params: xy the view size, zw the
// half size; more: x the frame index, y 1 when the history holds the last frame, z the capsule count
layout(set = 0, binding = 4, std140) uniform Frame { mat4 inv_proj; mat4 cam; mat4 prev_view; mat4 prev_proj; vec4 params; vec4 more; } f;
layout(set = 0, binding = 2) uniform sampler2D depth_tex;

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

// the surface's world normal at p (toward the camera), from the depth buffer
vec3 world_normal(ivec2 p, vec3 v, ivec2 size) {
	vec3 n = cross(side(p, ivec2(1, 0), v, size), side(p, ivec2(0, 1), v, size));
	n = dot(n, n) > 0.0 ? normalize(n) : vec3(0.0, 0.0, 1.0);
	if (dot(n, v) > 0.0) n = -n;
	return normalize(mat3(f.cam) * n);
}

float fade(float depth) { return 1.0 - smoothstep(FADE_START, FADE_END, depth); }
";

    const string TraceCode = FrameBlock + @"
layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;
layout(set = 0, binding = 11) uniform sampler2D hist_in;
layout(set = 0, binding = 12, rgba16f) uniform restrict writeonly image2D hist_out;

float ign(vec2 q) { return fract(52.9829189 * fract(dot(q, vec2(0.06711056, 0.00583715)))); }

// out per half pixel: x the ambient factor's history mean, y its frame count, z the view depth (0 for the sky)
void main() {
	ivec2 q = ivec2(gl_GlobalInvocationID.xy);
	ivec2 hsize = ivec2(f.params.zw), size = ivec2(f.params.xy);
	if (any(greaterThanEqual(q, min(hsize, imageSize(hist_out))))) return;
	ivec2 p = min(q * 2, size - 1);
	float d = texelFetch(depth_tex, p, 0).r;
	if (d <= 0.0) { imageStore(hist_out, q, vec4(1.0, 0.0, 0.0, 0.0)); return; }   // the sky
	vec3 v = view_pos(p);
	float depth = -v.z;
	if (depth >= FADE_END) { imageStore(hist_out, q, vec4(1.0, 1.0, min(depth, 60000.0), 0.0)); return; }
	vec3 wn = world_normal(p, v, size);
	vec3 wp = (f.cam * vec4(v, 1.0)).xyz;
	vec3 o = wp + wn * max(2.0, 0.003 * length(v));
	// a frame of the hemisphere around the normal
	vec3 t = normalize(abs(wn.y) < 0.99 ? cross(wn, vec3(0.0, 1.0, 0.0)) : cross(wn, vec3(1.0, 0.0, 0.0)));
	vec3 b = cross(wn, t);
	float frame = f.more.x;
	float r1 = ign(vec2(q) + 5.588238 * mod(frame, 64.0));
	float r2 = ign(vec2(q.yx) + vec2(17.0, 31.0) + 7.119254 * mod(frame, 64.0));
	float open = 0.0;
	for (int i = 0; i < RAYS; i++) {
		float u1 = (float(i) + r1) / float(RAYS);
		float u2 = fract(r2 + float(i) * 0.618034);
		float r = sqrt(u1), phi = 6.2831853 * u2;
		vec3 dir = t * (r * cos(phi)) + b * (r * sin(phi)) + wn * sqrt(max(0.0, 1.0 - u1));
		float h = 1.0 - nearest(o, dir, RADIUS) / RADIUS;   // RtAoMath.RayOcclusion
		open += 1.0 - h * h;
	}
	float cur = 1.0 - STRENGTH * (1.0 - open / float(RAYS)) * fade(depth);
	// the history: where this surface was in the last frame's view, if that half pixel still holds the same surface
	float mean = cur, count = 1.0;
	if (f.more.y > 0.5) {
		vec4 pv = f.prev_view * vec4(wp, 1.0);
		vec4 clip = f.prev_proj * pv;
		if (clip.w > 0.0) {
			vec2 pix = (clip.xy / clip.w * 0.5 + 0.5) * f.params.xy;
			ivec2 hq = ivec2(floor(pix * 0.5));
			if (all(greaterThanEqual(hq, ivec2(0))) && all(lessThan(hq, hsize))) {
				vec4 h = texelFetch(hist_in, hq, 0);
				float expected = -pv.z;
				if (h.y > 0.0 && h.z > 0.0 && abs(h.z - expected) < DEPTH_TOL * expected + DEPTH_SLACK) {
					count = min(h.y + 1.0, float(MAX_HISTORY));
					mean = h.x + (cur - h.x) / count;
				}
			}
		}
	}
	imageStore(hist_out, q, vec4(mean, count, depth, 0.0));
}
";

    const string ResolveCode = FrameBlock + @"
layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;
layout(set = 0, binding = 3, r8) uniform restrict writeonly image2D ao;
layout(set = 0, binding = 9, std430) restrict readonly buffer Bodies { vec4 body[]; };
layout(set = 0, binding = 11) uniform sampler2D hist;

float tap_weight(float depth, float tap_depth, float pixels) {
	if (tap_depth <= 0.0) return 0.0;
	float tol = 2.0 * (DEPTH_TOL * depth + DEPTH_SLACK);
	return max(0.0, 1.0 - abs(tap_depth - depth) / tol) * exp(-pixels * pixels / 2.88);
}

float body_occ(float dist, float radius, float facing) {
	if (radius <= 0.0 || dist >= radius + BODY_REACH) return 0.0;
	float k = radius / max(dist, radius);
	return BODY_STRENGTH * max(facing, 0.0) * k * k * (1.0 - smoothstep(radius, radius + BODY_REACH, dist));
}

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = ivec2(f.params.xy), hsize = ivec2(f.params.zw);
	// the image is smaller than the view for the one frame after the view grows (field_lit reads past it as open)
	if (any(greaterThanEqual(p, min(size, imageSize(ao))))) return;
	float d = texelFetch(depth_tex, p, 0).r;
	if (d <= 0.0) { imageStore(ao, p, vec4(1.0)); return; }   // the sky
	vec3 v = view_pos(p);
	float depth = -v.z;
	// the half pixels around: the 4x4 nearest, weighted by distance and depth, the longer histories more
	vec2 at = (vec2(p) + 0.5) * 0.5 - 0.5;
	ivec2 base = ivec2(floor(at)) - 1;
	float sum = 0.0, wsum = 0.0;
	for (int y = 0; y < 4; y++)
		for (int x = 0; x < 4; x++) {
			ivec2 hq = clamp(base + ivec2(x, y), ivec2(0), hsize - 1);
			vec4 h = texelFetch(hist, hq, 0);
			float w = tap_weight(depth, h.z, length(vec2(hq) - at)) * (0.25 + min(h.y, 4.0));
			sum += h.x * w;
			wsum += w;
		}
	float a = wsum > 1.0e-4 ? sum / wsum : 1.0;
	a = a >= OPEN_ABOVE ? 1.0 : a / OPEN_ABOVE;   // RtAoMath.Open
	int bodies = int(f.more.z);
	if (bodies > 0 && depth < FADE_END) {
		vec3 wp = (f.cam * vec4(v, 1.0)).xyz;
		vec3 wn = world_normal(p, v, size);
		float keep = 1.0;
		for (int i = 0; i < bodies; i++) {
			vec4 a0 = body[i * 2], b0 = body[i * 2 + 1];
			vec3 ab = b0.xyz - a0.xyz;
			float s = clamp(dot(wp - a0.xyz, ab) / max(dot(ab, ab), 1.0e-4), 0.0, 1.0);
			vec3 dv = a0.xyz + ab * s - wp;
			float l = length(dv);
			keep *= 1.0 - body_occ(l, a0.w, l > 0.0 ? dot(wn, dv / l) : 1.0);
		}
		a *= mix(1.0, keep, fade(depth));
	}
	imageStore(ao, p, vec4(a));
}
";

    static string Defines() =>
        $"#define RADIUS {F(RtAoMath.Radius)}\n#define RAYS {RtAoMath.Rays}\n#define MAX_HISTORY {RtAoMath.MaxHistory}\n" +
        $"#define DEPTH_TOL {F(RtAoMath.DepthTolerance)}\n#define DEPTH_SLACK {F(RtAoMath.DepthSlack)}\n" +
        $"#define FADE_START {F(RtAoMath.FadeStart)}\n#define FADE_END {F(RtAoMath.FadeEnd)}\n#define STRENGTH {F(RtAoMath.Strength)}\n" +
        $"#define BODY_STRENGTH {F(RtAoMath.BodyStrength)}\n#define BODY_REACH {F(RtAoMath.BodyReach)}\n" +
        $"#define OPEN_ABOVE {F(RtAoMath.OpenAbove)}\n";

    static string F(float v) => v.ToString("0.0#######", System.Globalization.CultureInfo.InvariantCulture);

    readonly object gate = new();
    readonly float[] bodyIn = new float[RtAoMath.BodySlots * 8];
    int bodyInCount;

    /// <summary>Main thread: the capsules for the next frames, two vec4 each (end a and its radius, end b), <paramref name="count"/> of them.</summary>
    public void SetBodies(float[] capsules, int count)
    {
        lock (gate)
        {
            System.Array.Copy(capsules, bodyIn, count * 8);
            bodyInCount = count;
        }
    }

    RenderingDevice rd;
    RtStructure st;
    Vector2I outSize;
    volatile int setup;   // 0 waiting, 1 ready, -1 failed
    Rid traceShader, tracePipe, resolveShader, resolvePipe, ubo, bodyBuf, output, histSampler;
    // the history pair: frame n reads hist[parity] (the last frame's) and writes hist[1 - parity]; each parity has its own
    // two uniform sets, made again when the depth buffer or the output changes
    readonly Rid[] hist = new Rid[2], traceSets = new Rid[2], resolveSets = new Rid[2], setDepth = new Rid[2], setOut = new Rid[2];
    int parity;
    readonly byte[] uboBytes = new byte[288];
    readonly float[] uboFloats = new float[72];
    readonly float[] bodyFloats = new float[RtAoMath.BodySlots * 8];
    readonly byte[] bodyBytes = new byte[RtAoMath.BodySlots * 32];
    Projection prevProj;
    Transform3D prevView;
    Vector2I lastSize;
    bool history;   // hist[parity] holds the last frame
    uint frame;

    volatile int frames;
    Rid outRid;
    public int Frames => frames;
    /// <summary>The occlusion texture the pass writes (main thread reads it to bind ms2_ao).</summary>
    public Rid Output { get { lock (gate) return outRid; } }

    /// <summary>Per-frame GPU time sums (ms) of the trace with its temporal step and of the resolve, over <see cref="PassFrames"/> frames.</summary>
    public double TraceGpuMs, ResolveGpuMs;
    public int PassFrames;
    const int TimedFrames = 240, ReadLag = 8;
    int readsLeft = TimedFrames + ReadLag;
    ulong readFrame = ulong.MaxValue;

    public RtAoPass()
    {
        EffectCallbackType = EffectCallbackTypeEnum.PreOpaque;
        AccessResolvedDepth = true;   // with multisampling the pass reads the resolved depth
    }

    /// <summary>Main thread: the pass traces <paramref name="s"/>, which it holds until <see cref="Release"/>.</summary>
    public void Start(RtStructure s, Vector2I size)
    {
        st = s;
        s.Acquire();
        outSize = size;
    }

    void Init()
    {
        if (setup != 0 || st == null) return;
        if (!st.Ready()) { if (st.Failed) setup = -1; return; }
        rd = st.Device;
        string defs = Defines();
        if (!st.Compile(TraceCode, out traceShader, out tracePipe, defs) || !st.Compile(ResolveCode, out resolveShader, out resolvePipe, defs)) { Fail("shader"); return; }
        ubo = rd.UniformBufferCreate((uint)uboBytes.Length, uboBytes);
        bodyBuf = rd.StorageBufferCreate((uint)bodyBytes.Length, bodyBytes);
        histSampler = rd.SamplerCreate(new RDSamplerState());   // nearest, clamped: the shaders fetch texels
        NewTextures(outSize);
        setup = 1;
    }

    void Fail(string why)
    {
        setup = -1;
        RtStructure.PassFailed("rt ao: " + why);
    }

    void NewTextures(Vector2I size)
    {
        var t = rd.TextureCreate(new RDTextureFormat
        {
            Format = RenderingDevice.DataFormat.R8Unorm, Width = (uint)size.X, Height = (uint)size.Y,
            UsageBits = RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanCopyFromBit,
        }, new RDTextureView());
        // the history is the pass's own: the old pair goes now (no shader outside reads it)
        for (int i = 0; i < 2; i++)
        {
            if (hist[i].IsValid) rd.FreeRid(hist[i]);   // frees the sets made with it too
            hist[i] = Hist(size);
            traceSets[i] = resolveSets[i] = setDepth[i] = setOut[i] = default;
        }
        parity = 0;
        history = false;
        outSize = size;
        output = t;
        lock (gate) outRid = t;
    }

    Rid Hist(Vector2I size) => rd.TextureCreate(new RDTextureFormat
    {
        Format = RenderingDevice.DataFormat.R16G16B16A16Sfloat, Width = (uint)(size.X + 1) / 2, Height = (uint)(size.Y + 1) / 2,
        UsageBits = RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.SamplingBit,
    }, new RDTextureView());

    /// <summary>Main thread: frees an occlusion texture the field shaders no longer read (queued after its replacement).</summary>
    public void Retire(Rid old) => RenderingServer.CallOnRenderThread(Callable.From(() => { if (rd != null && old.IsValid && old != output) rd.FreeRid(old); }));

    void ReadTimes()
    {
        ulong at = rd.GetCapturedTimestampsFrame();
        if (at == readFrame) return;   // another view's callback in the same frame
        readFrame = at;
        uint count = rd.GetCapturedTimestampsCount();
        ulong start = 0, traced = 0;
        for (uint i = 0; i < count; i++)
        {
            string name = rd.GetCapturedTimestampName(i);
            ulong t = rd.GetCapturedTimestampGpuTime(i);
            switch (name)
            {
                case "rt ao start": start = t; break;
                case "rt ao traced": traced = t; break;
                case "rt ao end":
                    if (start > 0 && traced >= start) { TraceGpuMs += (traced - start) / 1e6; ResolveGpuMs += (t - traced) / 1e6; PassFrames++; }
                    break;
                default: st.Timestamp(name, t); break;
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
        var target = output;
        if (size.X > outSize.X || size.Y > outSize.Y)
        {
            // a bigger view: a new texture the main thread binds for the next frame; this frame still writes the bound one
            // as far as it reaches (field_lit reads past it as open), the history starts again
            NewTextures(new Vector2I(Math.Max(size.X, outSize.X), Math.Max(size.Y, outSize.Y)));
        }
        if (size != lastSize) { history = false; lastSize = size; }
        int bodies;
        lock (gate)
        {
            bodies = bodyInCount;
            System.Array.Copy(bodyIn, bodyFloats, bodies * 8);
        }
        using var sd = renderData.GetRenderSceneData();
        if (sd == null) return;
        var proj = sd.GetCamProjection();
        var invProj = proj.Inverse();
        var cam = sd.GetCamTransform();
        var u = uboFloats;
        Mat(u, 0, invProj);
        Col(u, 16, cam.Basis.Column0, 0); Col(u, 20, cam.Basis.Column1, 0); Col(u, 24, cam.Basis.Column2, 0); Col(u, 28, cam.Origin, 1);
        var pv = prevView;
        Col(u, 32, pv.Basis.Column0, 0); Col(u, 36, pv.Basis.Column1, 0); Col(u, 40, pv.Basis.Column2, 0); Col(u, 44, pv.Origin, 1);
        Mat(u, 48, prevProj);
        int hx = (size.X + 1) / 2, hy = (size.Y + 1) / 2;
        u[64] = size.X; u[65] = size.Y; u[66] = hx; u[67] = hy;
        u[68] = frame; u[69] = history ? 1 : 0; u[70] = bodies; u[71] = 0;
        Buffer.BlockCopy(u, 0, uboBytes, 0, uboBytes.Length);
        rd.BufferUpdate(ubo, 0, (uint)uboBytes.Length, uboBytes);
        if (bodies > 0)
        {
            Buffer.BlockCopy(bodyFloats, 0, bodyBytes, 0, bodies * 32);
            rd.BufferUpdate(bodyBuf, 0, (uint)(bodies * 32), bodyBytes);
        }
        var depth = buffers.GetDepthLayer(0, false);
        int pi = parity;
        Rid read = hist[pi], written = hist[1 - pi];
        if (!traceSets[pi].IsValid || !rd.UniformSetIsValid(traceSets[pi]) || !resolveSets[pi].IsValid || !rd.UniformSetIsValid(resolveSets[pi])
            || depth != setDepth[pi] || target != setOut[pi])
        {
            if (traceSets[pi].IsValid && rd.UniformSetIsValid(traceSets[pi])) rd.FreeRid(traceSets[pi]);
            if (resolveSets[pi].IsValid && rd.UniformSetIsValid(resolveSets[pi])) rd.FreeRid(resolveSets[pi]);
            traceSets[pi] = TraceUniforms(depth, read, written);
            resolveSets[pi] = ResolveUniforms(depth, written, target);
            setDepth[pi] = depth;
            setOut[pi] = target;
        }
        var traceSet = traceSets[pi];
        var resolveSet = resolveSets[pi];
        bool timed = frames < TimedFrames;
        if (timed) rd.CaptureTimestamp("rt ao start");
        long list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, tracePipe);
        rd.ComputeListBindUniformSet(list, traceSet, 0);
        rd.ComputeListDispatch(list, (uint)(hx + 7) / 8, (uint)(hy + 7) / 8, 1);
        rd.ComputeListEnd();
        if (timed) rd.CaptureTimestamp("rt ao traced");
        list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, resolvePipe);
        rd.ComputeListBindUniformSet(list, resolveSet, 0);
        rd.ComputeListDispatch(list, (uint)(size.X + 7) / 8, (uint)(size.Y + 7) / 8, 1);
        rd.ComputeListEnd();
        if (timed) rd.CaptureTimestamp("rt ao end");
        parity = 1 - pi;   // this frame's written history is the next one's read
        prevProj = proj;
        prevView = cam.AffineInverse();
        history = true;
        frame++;
        frames++;
    }

    static void Col(float[] u, int at, Vector3 v, float w) { u[at] = v.X; u[at + 1] = v.Y; u[at + 2] = v.Z; u[at + 3] = w; }

    static void Mat(float[] u, int at, Projection m)
    {
        for (int c = 0; c < 4; c++)
        {
            var col = m[c];
            u[at + c * 4] = col.X; u[at + c * 4 + 1] = col.Y; u[at + c * 4 + 2] = col.Z; u[at + c * 4 + 3] = col.W;
        }
    }

    Rid TraceUniforms(Rid depth, Rid histIn, Rid histOut)
    {
        var list = new Array<RDUniform>();   // perf-ok: on a new view size or depth buffer, not per frame
        st.AddTrace(list);
        RtStructure.Add(list, RenderingDevice.UniformType.SamplerWithTexture, 2, histSampler, depth);
        RtStructure.Add(list, RenderingDevice.UniformType.UniformBuffer, 4, ubo);
        RtStructure.Add(list, RenderingDevice.UniformType.SamplerWithTexture, 11, histSampler, histIn);
        RtStructure.Add(list, RenderingDevice.UniformType.Image, 12, histOut);
        var s = rd.UniformSetCreate(list, traceShader, 0);
        foreach (var r in list) r.Dispose();
        return s;
    }

    Rid ResolveUniforms(Rid depth, Rid hist, Rid target)
    {
        var list = new Array<RDUniform>();   // perf-ok: on a new view size or depth buffer, not per frame
        st.AddTrace(list);
        RtStructure.Add(list, RenderingDevice.UniformType.SamplerWithTexture, 2, histSampler, depth);
        RtStructure.Add(list, RenderingDevice.UniformType.Image, 3, target);
        RtStructure.Add(list, RenderingDevice.UniformType.UniformBuffer, 4, ubo);
        RtStructure.Add(list, RenderingDevice.UniformType.StorageBuffer, 9, bodyBuf);
        RtStructure.Add(list, RenderingDevice.UniformType.SamplerWithTexture, 11, histSampler, hist);
        var s = rd.UniformSetCreate(list, resolveShader, 0);
        foreach (var r in list) r.Dispose();
        return s;
    }

    /// <summary>Check helper (main thread): the occlusion texture's pixels (row length = its width) and its size.</summary>
    public void ReadOcclusion(Action<byte[], Vector2I> done) => RenderingServer.CallOnRenderThread(Callable.From(() =>
    {
        if (setup != 1) { Callable.From(() => done(null, default)).CallDeferred(); return; }
        var px = rd.TextureGetData(output, 0);
        var size = outSize;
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
        setup = -1;
        var s = st;
        st = null;
        if (rd != null)
        {
            void Free(ref Rid r) { if (r.IsValid) rd.FreeRid(r); r = default; }
            Free(ref ubo); Free(ref bodyBuf); Free(ref output); Free(ref hist[0]); Free(ref hist[1]); Free(ref histSampler);
            Free(ref traceShader); Free(ref resolveShader);   // frees the pipelines and sets too
            tracePipe = resolvePipe = default;
            for (int i = 0; i < 2; i++) traceSets[i] = resolveSets[i] = setDepth[i] = setOut[i] = default;
            rd = null;
        }
        s?.Drop();
    }
}
