using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Godot;
using Godot.Collections;
using Ms2.Formats.Model;

namespace Ms2Godot;

/// <summary>
/// A field's ray traced scene on the device, shared by the passes that trace it (the sun shadow, <see cref="RtSunPass"/>,
/// and the ambient occlusion, <see cref="RtAoPass"/>): one bottom-level structure per static caster mesh, one top-level
/// structure over their copies, and the cutouts' records and base maps. Built once on the render thread in the first pass
/// callback that needs it (<see cref="Ready"/>), freed there when the last pass lets go (<see cref="Drop"/>). Holds the GLSL
/// both passes trace with (<see cref="Compile"/>): the structure at binding 0, the cutouts at 5 to 8.
/// Adapted in part from MapLoader (mettaursp): the static scene as one acceleration structure per mesh plus instances.
/// </summary>
public sealed class RtStructure
{
    const string Trace = @"
#extension GL_EXT_ray_query : require
#extension GL_EXT_nonuniform_qualifier : require
layout(set = 0, binding = 0) uniform accelerationStructureEXT fieldAs;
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
	return rayQueryGetIntersectionTypeEXT(q, true) != gl_RayQueryCommittedIntersectionNoneEXT;
}

// the distance to the nearest kept hit along dir, or reach when there is none
float nearest(vec3 o, vec3 dir, float reach) {
	rayQueryEXT q;
	rayQueryInitializeEXT(q, fieldAs, gl_RayFlagsNoneEXT, 0xFF, o, 0.0, dir, reach);
	while (rayQueryProceedEXT(q)) {
		if (rayQueryGetIntersectionTypeEXT(q, false) == gl_RayQueryCandidateIntersectionTriangleEXT
			&& kept(rayQueryGetIntersectionInstanceCustomIndexEXT(q, false), rayQueryGetIntersectionPrimitiveIndexEXT(q, false), rayQueryGetIntersectionBarycentricsEXT(q, false))) {
			rayQueryConfirmIntersectionEXT(q);
		}
	}
	return rayQueryGetIntersectionTypeEXT(q, true) != gl_RayQueryCommittedIntersectionNoneEXT ? rayQueryGetIntersectionTEXT(q, true) : reach;
}
";

    static int live;

    /// <summary>Structures with device objects now (a check: none while every ray traced option is off).</summary>
    public static int Live => Volatile.Read(ref live);

    RtScene scene;
    readonly List<Texture2D> held = new();   // the cutout base maps, kept alive while the passes sample them
    int refs;
    volatile int setup;   // 0 waiting, 1 ready, -1 failed or freed
    RenderingDevice rd;
    Rid fieldTlas, vertexBuf, indexBuf, cutBuf, uvBuf, idxBuf, sampler, white;
    readonly List<Rid> blas = new();
    readonly List<Rid> shapeBuffers = new();
    int textureSlots;
    bool counted;

    /// <summary>Load figures, set on the render thread once the structures are built.</summary>
    public double PrepMs, BuildCpuMs, BuildGpuMs, VramMb;
    public int BlasCount, InstanceCount;
    public long TriangleCount;

    /// <summary>The structure's view size for the passes' screen textures: the root viewport's 3D size or the screen, the
    /// larger (the passes grow their textures when the view grows past it).</summary>
    public Vector2I ScreenSize { get; private set; }

    RtStructure() { }

    /// <summary>Main thread, at the field build: the scene of <paramref name="set"/> placed under <paramref name="world"/>
    /// (FieldBuilder.World), the cutouts' base maps from <paramref name="baseTexture"/>. Nothing is made on the device until
    /// a pass that holds it (<see cref="Acquire"/>) asks for it.</summary>
    public static RtStructure ForField(RtCasterSet set, Node3D world, Func<ModelMesh, Texture2D> baseTexture)
    {
        var s = new RtStructure();
        var sw = Stopwatch.StartNew();
        // the field build, with an option on only: one render thread wait per distinct cutout base map (Tria: 1), kept here
        var rids = new System.Collections.Generic.Dictionary<Texture2D, Rid>(ReferenceEqualityComparer.Instance);
        s.scene = RtScene.Build(set, world.GlobalTransform, m =>
        {
            var t = baseTexture(m);
            if (t == null) return default;
            if (rids.TryGetValue(t, out var known)) return known;
            s.held.Add(t);
            return rids[t] = RenderingServer.TextureGetRdTexture(t.GetRid());
        });
        s.PrepMs = s.scene.PrepMs = sw.Elapsed.TotalMilliseconds;
        var root = world.GetTree()?.Root;
        var size = root?.Size ?? new Vector2I(1920, 1080);
        float scale = Math.Max(root?.Scaling3DScale ?? 1f, 1f);
        var screen = DisplayServer.ScreenGetSize();
        s.ScreenSize = new Vector2I(Math.Max((int)(size.X * scale), screen.X), Math.Max((int)(size.Y * scale), screen.Y));
        return s;
    }

    /// <summary>A pass holds the structure (main thread, before its first frame).</summary>
    public void Acquire() => Interlocked.Increment(ref refs);

    /// <summary>Render thread: a pass lets go; the last one frees the device objects.</summary>
    public void Drop()
    {
        if (Interlocked.Decrement(ref refs) > 0) return;
        FreeRids();
    }

    /// <summary>Render thread: builds the structures the first time (inside a frame, so the device times the build like the
    /// per-frame work); true once they are there. False for good after a failure.</summary>
    public bool Ready()
    {
        if (setup == 0) Init();
        return setup == 1;
    }

    /// <summary>The structure failed to build (or was freed): the passes stop.</summary>
    public bool Failed => setup < 0;

    public RenderingDevice Device => rd;
    public Rid Sampler => sampler;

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
        Interlocked.Increment(ref live);
        counted = true;
        rd.CaptureTimestamp("rt build start");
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
        // a field with no caster still gets a structure: one triangle out of every ray's mask
        if (instances.Count == 0) instances.Add(Hidden(Solid(new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }, new[] { 0, 1, 2 }, 9)));
        fieldTlas = rd.TlasCreate((uint)instances.Count, RenderingDevice.AccelerationStructureFlagBits.PreferFastTraceBit);
        rd.TlasBuild(fieldTlas, instances);
        foreach (var inst in instances) inst.Dispose();
        rd.CaptureTimestamp("rt build end");

        cutBuf = rd.StorageBufferCreate((uint)scene.Cuts.Length, scene.Cuts);
        uvBuf = rd.StorageBufferCreate((uint)scene.CutUvs.Length, scene.CutUvs);
        idxBuf = rd.StorageBufferCreate((uint)scene.CutIndices.Length, scene.CutIndices);
        sampler = rd.SamplerCreate(new RDSamplerState
        {
            MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear,
            RepeatU = RenderingDevice.SamplerRepeatMode.Repeat, RepeatV = RenderingDevice.SamplerRepeatMode.Repeat,
        });
        white = rd.TextureCreate(new RDTextureFormat { Format = RenderingDevice.DataFormat.R8G8B8A8Unorm, Width = 1, Height = 1, UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanUpdateBit }, new RDTextureView(), new Array<byte[]> { new byte[] { 255, 255, 255, 255 } });   // perf-ok: once per field load
        BlasCount = blas.Count;
        InstanceCount = scene.InstanceMesh.Length;
        TriangleCount = scene.Triangles;
        BuildCpuMs = sw.Elapsed.TotalMilliseconds;
        VramMb = (rd.GetMemoryUsage(RenderingDevice.MemoryType.Total) - before) / (1024.0 * 1024.0);
        scene.Vertices = scene.Indices = null;   // on the device now
        setup = 1;
        GD.Print($"rt structure: {BlasCount} meshes, {InstanceCount} instances, {TriangleCount} triangles, {scene.CutTextures.Length} cutout maps; prep {PrepMs:F1} ms, build {BuildCpuMs:F1} ms cpu, device memory +{VramMb:F1} MB");
    }

    void Fail(string why)
    {
        GD.PushError("rt structure: " + why);
        setup = -1;
        // later fields build the full shadow map rows; this one keeps the map's moving casters only
        RtSunShadow.Device.PassFailed();
    }

    /// <summary>A pass's failure (its own shader or textures): later fields make no ray traced object.</summary>
    public static void PassFailed(string what)
    {
        GD.PushError(what);
        RtSunShadow.Device.PassFailed();
    }

    /// <summary>Render thread, after <see cref="Ready"/>: a compute pipeline from <paramref name="code"/>, which follows the
    /// trace functions (kept, blocked) and may use them; <paramref name="defines"/> go before them.</summary>
    public bool Compile(string code, out Rid sh, out Rid pl, string defines = "")
    {
        sh = pl = default;
        var spirv = rd.ShaderCompileSpirVFromSource(new RDShaderSource
        {
            Language = RenderingDevice.ShaderLanguage.Glsl,
            SourceCompute = "#version 460\n" + $"#define TEXTURES {textureSlots}\n" + defines + Trace + code,
        });
        if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
        {
            GD.PushError("rt shader: " + spirv.CompileErrorCompute);
            return false;
        }
        sh = rd.ShaderCreateFromSpirV(spirv);
        pl = rd.ComputePipelineCreate(sh);
        return pl.IsValid;
    }

    /// <summary>Adds a uniform to a set's list.</summary>
    public static void Add(Array<RDUniform> list, RenderingDevice.UniformType type, int binding, params Rid[] ids)
    {
        var r = new RDUniform { UniformType = type, Binding = binding };   // perf-ok: disposed after UniformSetCreate by the caller
        foreach (var id in ids) r.AddId(id);
        list.Add(r);
    }

    /// <summary>The trace's uniforms (bindings 0 and 5 to 8) for a pass's set.</summary>
    public void AddTrace(Array<RDUniform> list)
    {
        Add(list, RenderingDevice.UniformType.AccelerationStructure, 0, fieldTlas);
        Add(list, RenderingDevice.UniformType.StorageBuffer, 5, cutBuf);
        Add(list, RenderingDevice.UniformType.StorageBuffer, 6, uvBuf);
        Add(list, RenderingDevice.UniformType.StorageBuffer, 7, idxBuf);
        var tex = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = 8 };   // perf-ok: disposed after UniformSetCreate by the caller
        for (int i = 0; i < textureSlots; i++)
        {
            tex.AddId(sampler);
            tex.AddId(i < scene.CutTextures.Length && scene.CutTextures[i].IsValid ? scene.CutTextures[i] : white);
        }
        list.Add(tex);
    }

    /// <summary>A pass's read of the frame's timestamps: the build's GPU time.</summary>
    public void Timestamp(string name, ulong t)
    {
        if (name == "rt build start") buildStart = t;
        else if (name == "rt build end" && buildStart > 0 && BuildGpuMs == 0) BuildGpuMs = (t - buildStart) / 1e6;
    }

    ulong buildStart;

    static RDAccelerationStructureInstance Hidden(Rid b) => new()
    {
        Blas = b, Transform = Transform3D.Identity, Mask = 0, HitSbtRange = 1L << 32, Id = RtScene.NoCut,
        Flags = RenderingDevice.AccelerationStructureInstanceFlagBits.TriangleFacingCullDisableBit,
    };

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
        var b = rd.BlasCreate(new Array<RDAccelerationStructureGeometry> { g }, RenderingDevice.AccelerationStructureFlagBits.PreferFastTraceBit);   // perf-ok: once, for a field with no caster
        rd.BlasBuild(b);
        return b;
    }

    void FreeRids()
    {
        setup = -1;
        if (counted) { counted = false; Interlocked.Decrement(ref live); }
        if (rd == null) return;
        void Free(ref Rid r) { if (r.IsValid) rd.FreeRid(r); r = default; }
        Free(ref fieldTlas);
        foreach (var b in blas) rd.FreeRid(b);
        blas.Clear();
        foreach (var b in shapeBuffers) rd.FreeRid(b);
        shapeBuffers.Clear();
        Free(ref vertexBuf); Free(ref indexBuf); Free(ref cutBuf); Free(ref uvBuf); Free(ref idxBuf);
        Free(ref white); Free(ref sampler);
        rd = null;
    }
}
