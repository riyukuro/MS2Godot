using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// The engine's reader of the model files (<see cref="NativeMeshes"/>) against <see cref="ModelData.Load"/>: every model of the archives in
/// MS2_MESH_ARCHIVES (all of Resource/Model), each MS2_MESH_STEP-th, read both ways. Every array, bind, count and flag of a mesh is equal, one with
/// a morph has the same targets and weights and the same copies at other weights (<see cref="ModelMesh.AtWeight"/>), and the
/// engine mesh each makes has the same surface to the byte (format, vertex, attribute, skin and index data, box), in the vertex format
/// the workers have pipelines compiled for (<see cref="ModelBuilder.FormOf"/>). So has the form of an effect whose shader takes the
/// vertex colours, and <see cref="ModelBuilder.BuildMesh"/> makes that one with no array of the mesh in the game. The form of an effect
/// whose shader adds a keyed morph has the targets as the file gives them, and its build keeps no array of them either. Needs an engine
/// with the module; runs headless. Exit code 0 when all agree.
/// </summary>
public partial class NativeMeshCheck : Node
{
    static string Env(string name, string or) => System.Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : or;

    readonly List<string> fails = new();
    void Fail(string s) { lock (fails) if (fails.Count < 40) fails.Add(s); }

    public override async void _Ready()
    {
        try { await Run(); } catch (Exception e) { Fail(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "native meshes: ALL OK" : "native meshes: FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static readonly MeshArray[] FloatParts = Enum.GetValues<MeshArray>().Where(p => p < MeshArray.Joints).ToArray();

    static float[] FloatsOf(ModelMesh m, MeshArray p) => p switch
    {
        MeshArray.Position => m.Positions, MeshArray.Normal => m.Normals, MeshArray.Tangent => m.Tangents, MeshArray.Binormal => m.Binormals,
        MeshArray.Uv0 => m.Uvs, MeshArray.Uv1 => m.Uvs1, MeshArray.Uv2 => m.Uvs2, MeshArray.Uv3 => m.Uvs3, MeshArray.Color => m.Colors, _ => m.Weights,
    };

    static bool Same(float[] a, float[] b)
    {
        if (a == null || b == null) return (a?.Length ?? 0) == (b?.Length ?? 0);
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (!a[i].Equals(b[i])) return false;   // NaN equals NaN, -0 equals 0
        return true;
    }

    static bool Same(int[] a, int[] b) => (a ?? Array.Empty<int>()).AsSpan().SequenceEqual(b ?? Array.Empty<int>());

    static string Differs(ModelMesh a, ModelMesh b)
    {
        if (a.Block != b.Block || a.Name != b.Name || a.Skinned != b.Skinned || a.Lines != b.Lines || a.VertexCount != b.VertexCount) return "head";
        if (a.HasColors != b.HasColors || a.HasNormals != b.HasNormals || a.HasTangents != b.HasTangents || a.HasUvs1 != b.HasUvs1) return "what it has";
        if (a.Skinned && !Same(a.SkinJoints?.Used, b.SkinJoints?.Used)) return "used bones";   // before the arrays are taken out
        if (a.Skinned && !Same(a.SkinJoints?.Compact, b.SkinJoints?.Compact)) return "joints of the skin";
        if ((a.SkinBinds?.Count ?? 0) != (b.SkinBinds?.Count ?? 0)) return "binds";
        foreach (var p in FloatParts) if (!Same(FloatsOf(a, p), FloatsOf(b, p))) return p.ToString();
        return !Same(a.Joints, b.Joints) ? "joints" : !Same(a.Indices, b.Indices) ? "index" : null;
    }

    static readonly float[] AtWeights = { 0, 0.0004f, 0.37f, 1, -0.6f };

    // the morph's targets as the drawing code asks for them, and the copies drawn at another weight
    string MorphDiffers(ModelMesh a, ModelMesh b, ref int copies)
    {
        foreach (var of in new Func<ModelMesh, MorphAnim>[] { m => m.Morph, m => m.AnyMorph, m => m.CapMorph, m => m.HairMorph })
        {
            MorphAnim x = of(a), y = of(b);
            if ((x == null) != (y == null)) return "morph on one side only";
            if (x == null) continue;
            if (!Same(x.Static, y.Static)) return "morph weights";
            if ((x.Base == null) != (y.Base == null) || !Same(x.Base, y.Base)) return "morph base";
            if (x.Deltas.Length != y.Deltas.Length || x.Deltas.Where((d, t) => !Same(d, y.Deltas[t])).Any()) return "morph targets";
            if (x.Start != y.Start || x.Stop != y.Stop || x.Frequency != y.Frequency || x.Phase != y.Phase || x.Clamp != y.Clamp ||
                x.Weights.Length != y.Weights.Length || x.Weights.Where((k, t) => !Same(k?.Times, y.Weights[t]?.Times) || !Same(k?.Values, y.Weights[t]?.Values)).Any()) return "morph keys";
        }
        if (a.CapMorph == null && a.HairMorph == null) return null;
        foreach (float w in AtWeights)
        {
            ModelMesh x = a.AtWeight(w), y = b.AtWeight(w);
            if (y.Geometry == null) return $"copy at {w} made in the game";
            if (y.CapMorph != null || y.HairMorph != null) return "a copy with a morph";
            bool uv2 = ModelBuilder.DetailOnUv2(x);
            using var arrays = ModelBuilder.MeshArrays(x, out _, uv2: uv2);
            using var ours = new ArrayMesh();
            ours.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            using var theirs = NativeMeshes.Make(y, y.Skinned ? NativeMeshes.JointMapOf(y, null) : null, uv2);
            if (theirs == null) return $"no mesh at {w}";
            if (SurfaceDiffers(ours, theirs) is { } s) return $"at {w}: surface {s}";
            if (Differs(x, y) is { } d) return $"at {w}: {d}";
            copies++;
        }
        return null;
    }

    static readonly string[] SurfaceParts = { "vertex_data", "attribute_data", "skin_data", "index_data" };

    static string SurfaceDiffers(ArrayMesh a, ArrayMesh b)
    {
        using var x = RenderingServer.MeshGetSurface(a.GetRid(), 0);
        using var y = RenderingServer.MeshGetSurface(b.GetRid(), 0);
        foreach (var k in new[] { "format", "vertex_count", "index_count", "aabb", "primitive" })
            if (x.ContainsKey(k) != y.ContainsKey(k) || x.ContainsKey(k) && x[k].ToString() != y[k].ToString()) return $"{k} {x[k]} / {y[k]}";
        foreach (var k in SurfaceParts)
        {
            byte[] p = x.ContainsKey(k) ? x[k].AsByteArray() : null, q = y.ContainsKey(k) ? y[k].AsByteArray() : null;
            if (!(p ?? Array.Empty<byte>()).AsSpan().SequenceEqual(q ?? Array.Empty<byte>())) return k;
        }
        return null;
    }

    // the vertex format a worker has the pipelines compiled for ahead (ModelBuilder.FormOf) against the made surface's: a
    // skeleton's shader reads no joints, so there the joints and weights are left out
    static string FormDiffers(ModelMesh m, bool uv2, ulong made, bool vertexColor = false)
    {
        const ulong joints = (ulong)(Mesh.ArrayFormat.FormatBones | Mesh.ArrayFormat.FormatWeights), version = (ulong)RenderingServer.ArrayFormat.FlagFormatCurrentVersion;
        ulong plain = ModelBuilder.FormOf(m, uv2, vertexColor) & ~version, skinned = ModelBuilder.FormOf(m, uv2, vertexColor, bones: true) & ~version;   // the mesh tells its format without the version
        if (plain != (made & ~joints)) return $"form ahead {plain:x}, made {made & ~joints:x}";
        return m.Skinned && skinned != made ? $"skinned form ahead {skinned:x}, made {made:x}" : null;
    }

    static ulong FormMade(ArrayMesh m) => (ulong)m.SurfaceGetFormat(0) & ~(ulong)RenderingServer.ArrayFormat.FlagFormatCurrentVersion;

    // the form of an effect mesh whose shader takes the vertex colours (EffectInstance.SharedMesh), also where the mesh's own
    // material does not
    static string ColoredDiffers(ModelMesh p, ModelMesh q)
    {
        using var arrays = ModelBuilder.MeshArrays(p, out _, uv2: true, vertexColor: true);
        using var ours = new ArrayMesh();
        ours.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        using var theirs = NativeMeshes.Make(q, q.Skinned ? NativeMeshes.JointMapOf(q, null) : null, true, vertexColor: true);
        if (theirs == null) return "no coloured mesh";
        return SurfaceDiffers(ours, theirs) is { } s ? $"coloured surface {s}" : FormDiffers(q, true, FormMade(theirs), vertexColor: true);
    }

    // the form of an effect mesh whose keyed morph the shader adds: target 0 as the vertices, the offsets in CUSTOM0-3, its box
    static string MorphedDiffers(ModelBuilder mb, ModelMesh p, ModelMesh q)
    {
        MorphAnim a = p.AnyMorph, b = q.AnyMorph;
        if (a.Count != a.Deltas.Length || b.Count != a.Count) return "count of targets";
        using var ours = ModelBuilder.MeshArrays(p, out ulong f, p.Skinned, uv2: true, vertexColor: true, effectMorph: a);
        using var theirs = ModelBuilder.MeshArrays(q, out ulong g, q.Skinned, uv2: true, vertexColor: true, effectMorph: b);
        if (f != g) return "format";
        var first = MemoryMarshal.Cast<float, byte>(a.Base ?? p.Positions);
        for (int k = 0; k < (int)Mesh.ArrayType.Max; k++)
        {
            using Variant x = ours[k], y = theirs[k];
            if (x.VariantType != y.VariantType || !Bytes(x).SequenceEqual(Bytes(y))) return $"array {(Mesh.ArrayType)k}";
            if (k == (int)Mesh.ArrayType.Vertex && !Bytes(y).SequenceEqual(first)) return "target 0";
            int t = k - (int)Mesh.ArrayType.Custom0;
            if (t >= 0 && t < a.Count && !Bytes(y).SequenceEqual(MemoryMarshal.Cast<float, byte>(a.Deltas[t]))) return $"target {t + 1}";
        }
        using var mesh = mb.BuildMesh(q, q.Skinned, uv2: true, vertexColor: true, effectMorph: b, material: false);
        return mesh.CustomAabb != ModelBuilder.MorphAabb(a.Base ?? p.Positions, a) ? "box" : null;
    }

    static ReadOnlySpan<byte> Bytes(Variant v) => v.VariantType switch
    {
        Variant.Type.PackedVector3Array => MemoryMarshal.Cast<Vector3, byte>(v.AsVector3Array()),
        Variant.Type.PackedVector2Array => MemoryMarshal.Cast<Vector2, byte>(v.AsVector2Array()),
        Variant.Type.PackedColorArray => MemoryMarshal.Cast<Color, byte>(v.AsColorArray()),
        Variant.Type.PackedFloat32Array => MemoryMarshal.Cast<float, byte>(v.AsFloat32Array()),
        Variant.Type.PackedInt32Array => MemoryMarshal.Cast<int, byte>(v.AsInt32Array()),
        _ => default,
    };

    const int LargeMesh = 1000;             // vertices: the arrays of one are 40 KB and more
    const long LargeMeshBytes = 16 << 10;

    // the objects the game makes for it on this thread: the lesser of two builds, the first may compile the code
    static long BuildBytes(ModelBuilder mb, ModelMesh q, MorphAnim morph = null)
    {
        long least = long.MaxValue;
        for (int i = 0; i < 2; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            using var mesh = mb.BuildMesh(q, q.Skinned, uv2: true, vertexColor: true, effectMorph: morph, material: false);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        return least;
    }

    async Task Run()
    {
        if (!NativeMeshes.Use(true)) { Fail("this engine has no MS2NifServer"); return; }
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        int step = int.Parse(Env("MS2_MESH_STEP", "1"), CultureInfo.InvariantCulture), files = 0, meshes = 0, made = 0, here = 0, refused = 0, morphs = 0, copies = 0, colored = 0, notOwn = 0, large = 0, keyed = 0, largeKeyed = 0;
        long most = 0, mostKeyed = 0;
        var mb = new ModelBuilder(spec, packs);
        string[] archives = Env("MS2_MESH_ARCHIVES", "") is { Length: > 0 } given ? given.Split(',')
            : Directory.GetFiles(Path.Combine(Settings.DataDir, "Resource", "Model"), "*.m2d").Select(f => "Resource/Model/" + Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal).ToArray();
        foreach (var archive in archives)
        {
            var nifs = packs.List(archive).Where(e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).Where((_, i) => i % step == 0).ToArray();
            for (int from = 0; from < nifs.Length && fails.Count < 20; from += 64)
            {
                var batch = nifs.AsMemory(from, Math.Min(64, nifs.Length - from));
                var read = new (ModelData Ours, ModelData Engine)[batch.Length];
                foreach (bool engine in new[] { false, true })
                {
                    NativeMeshes.Use(engine);
                    Parallel.For(0, batch.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
                    {
                        try
                        {
                            var md = ModelData.Load(NifFile.Load(spec, packs.Read(archive, batch.Span[i])));
                            if (engine) read[i].Engine = md; else read[i].Ours = md;
                        }
                        catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException) { }
                    });
                }
                for (int i = 0; i < batch.Length; i++)
                {
                    var (a, b) = read[i];
                    string at = archive + "/" + batch.Span[i];
                    if (a == null || b == null) { if (a != null || b != null) Fail($"{at}: read by one side only"); refused++; continue; }
                    files++;
                    if (a.Meshes.Count != b.Meshes.Count || a.Lines.Count != b.Lines.Count || !a.Warnings.SequenceEqual(b.Warnings)) { Fail($"{at}: meshes or warnings"); continue; }
                    for (int k = 0; k < a.Meshes.Count; k++)
                    {
                        var (p, q) = (a.Meshes[k], b.Meshes[k]);
                        meshes++;
                        if (q.Geometry == null) { here++; continue; }
                        bool morph = p.AnyMorph != null || p.CapMorph != null || p.HairMorph != null;
                        if (k == 0 || made < 4000 || morph)
                        {
                            bool uv2 = ModelBuilder.DetailOnUv2(p);
                            using var arrays = ModelBuilder.MeshArrays(p, out _, uv2: uv2);
                            using var ours = new ArrayMesh();
                            ours.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                            using var theirs = NativeMeshes.Make(q, q.Skinned ? NativeMeshes.JointMapOf(q, null) : null, uv2);
                            if (theirs == null) Fail($"{at} {q.Name}: no mesh");
                            else if (SurfaceDiffers(ours, theirs) is { } s) Fail($"{at} {q.Name}: surface {s}");
                            else if (FormDiffers(q, uv2, FormMade(theirs)) is { } f) Fail($"{at} {q.Name}: {f}");
                            made++;
                        }
                        if (p.HasColors && (colored < 4000 || !p.VertexColors.Any && notOwn < 4000))
                        {
                            if (q.VertexCount >= LargeMesh)
                            {
                                long bytes = BuildBytes(mb, q);
                                most = Math.Max(most, bytes); large++;
                                if (bytes > LargeMeshBytes) Fail($"{at} {q.Name}: {bytes >> 10} KB of objects for a coloured mesh of {q.VertexCount} vertices");
                            }
                            if (ColoredDiffers(p, q) is { } c) Fail($"{at} {q.Name}: {c}");
                            colored++;
                            if (!p.VertexColors.Any) notOwn++;
                        }
                        if (p.AnyMorph is { Count: > 0 and <= ModelBuilder.EffectMorphTargets } && q.AnyMorph != null)
                        {
                            if (q.VertexCount >= LargeMesh)
                            {
                                long bytes = BuildBytes(mb, q, q.AnyMorph);
                                mostKeyed = Math.Max(mostKeyed, bytes); largeKeyed++;
                                if (bytes > LargeMeshBytes) Fail($"{at} {q.Name}: {bytes >> 10} KB of objects for a mesh of {q.VertexCount} vertices with {q.AnyMorph.Count} targets");
                            }
                            if (MorphedDiffers(mb, p, q) is { } o) Fail($"{at} {q.Name}: morphing, {o}");
                            keyed++;
                        }
                        if (Differs(p, q) is { } d) Fail($"{at} {q.Name}: {d}");
                        if (morph) morphs++;
                        if (MorphDiffers(p, q, ref copies) is { } g) Fail($"{at} {q.Name}: {g}");
                    }
                }
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
        GD.Print($"native meshes: {files} models, {meshes} meshes ({here} read in the game), {morphs} with a morph and {copies} copies at a weight, {made} surfaces compared, {refused} files neither side reads");
        GD.Print($"native meshes: {colored} compared with their vertex colours, {notOwn} of them not of their own material; {large} large ones, at most {most} bytes of objects each");
        GD.Print($"native meshes: {keyed} built with their targets, {largeKeyed} of them large, at most {mostKeyed} bytes of objects each");
        if (largeKeyed == 0) Fail("no large mesh with targets");
        if (files == 0) Fail("no model read");
        if (notOwn == 0 || large == 0) Fail("no mesh with vertex colours its material does not take, or no large coloured one");
        if (here > 0) Fail($"{here} meshes read in the game");
    }
}
