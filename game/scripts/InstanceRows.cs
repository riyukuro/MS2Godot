using System.Runtime.CompilerServices;
using Godot;

namespace Ms2Godot;

/// <summary>
/// The field draws' instance transforms and colours, kept beside their MultiMesh. MultiMesh.GetInstanceTransform and
/// GetInstanceColor ask the rendering server for the value (multimesh_instance_get_transform / _get_color, value-returning
/// server calls): with a separate render thread every such read waits until the render thread has drawn the frame before,
/// so FieldFade's sight test (every 300 ms, one read per draw of every target near the camera ray) and every fade start
/// cost a wait on the render thread. Every write to a field draw goes through <see cref="SetTransform"/> /
/// <see cref="SetColor"/>, so the reads are local. A row nothing wrote here is read from the server once and kept.
/// One-instance copies (the fade shells, a trigger's fade copy) are never read back and write the MultiMesh directly.
/// Memory: 66 B per instance (a Transform3D, a Color, two flags) plus about 180 B per MultiMesh; measured on the restore
/// data, about 2.0 MB for 02000001_tw_tria (28,926 instances in 1,304 MultiMeshes), 0.85 MB for 02000161_bf and 0.7 MB for
/// 02000110_bf. A field's draws are built once with their final count and never resized, so no kept row goes stale.
/// </summary>
public static class InstanceRows
{
    sealed class Rows
    {
        public Transform3D[] Xf;
        public Color[] Colour;
        public bool[] HasXf, HasColour;

        public Rows(int n) { Xf = new Transform3D[n]; Colour = new Color[n]; HasXf = new bool[n]; HasColour = new bool[n]; }

        public void Fit(int n)
        {
            if (n <= Xf.Length) return;
            System.Array.Resize(ref Xf, n); System.Array.Resize(ref Colour, n);
            System.Array.Resize(ref HasXf, n); System.Array.Resize(ref HasColour, n);
        }
    }

    /// <summary>Weak on the MultiMesh: a field's rows go with its draws.</summary>
    static readonly ConditionalWeakTable<MultiMesh, Rows> rows = new();

    static Rows Of(MultiMesh mm, int index)
    {
        if (!rows.TryGetValue(mm, out var r)) rows.Add(mm, r = new Rows(System.Math.Max(mm.InstanceCount, index + 1)));
        else r.Fit(index + 1);
        return r;
    }

    public static void SetTransform(MultiMesh mm, int index, Transform3D xf)
    {
        mm.SetInstanceTransform(index, xf);
        var r = Of(mm, index);
        r.Xf[index] = xf; r.HasXf[index] = true;
    }

    public static void SetColor(MultiMesh mm, int index, Color colour)
    {
        mm.SetInstanceColor(index, colour);
        var r = Of(mm, index);
        r.Colour[index] = colour; r.HasColour[index] = true;
    }

    /// <summary>The instance's transform as last written.</summary>
    public static Transform3D Transform(MultiMesh mm, int index)
    {
        var r = Of(mm, index);
        if (!r.HasXf[index]) { r.Xf[index] = mm.GetInstanceTransform(index); r.HasXf[index] = true; }   // perf-ok: once per row never written here
        return r.Xf[index];
    }

    /// <summary>The box of <paramref name="mm"/>'s instances as the renderer makes it (its custom box, or the mesh box
    /// of every instance shown merged), from the kept transforms: MultiMesh.GetAabb waits on the render thread. A MultiMesh with a row that was not
    /// written here asks the renderer.</summary>
    public static Aabb Box(MultiMesh mm)
    {
        var custom = mm.CustomAabb;
        if (custom != default) return custom;
        int n = mm.VisibleInstanceCount;
        if (n < 0) n = mm.InstanceCount;
        if (n == 0 || mm.Mesh is not { } mesh) return default;
        if (!rows.TryGetValue(mm, out var r) || r.HasXf.Length < n || System.Array.IndexOf(r.HasXf, false, 0, n) >= 0) return mm.GetAabb();
        var one = MeshBox(mesh);
        var box = r.Xf[0] * one;
        for (int i = 1; i < n; i++) box = box.Merge(r.Xf[i] * one);
        return box;
    }

    /// <summary>The box the renderer takes for <paramref name="mesh"/>: its custom box where one is set (a billboard's or a
    /// morph's swept bounds, ModelBuilder), which Mesh.GetAabb leaves out.</summary>
    static Aabb MeshBox(Mesh mesh)
    {
        var custom = mesh switch { ArrayMesh a => a.CustomAabb, PrimitiveMesh p => p.CustomAabb, _ => default };
        return custom != default ? custom : mesh.GetAabb();
    }

    /// <summary>The instance's colour as last written.</summary>
    public static Color Color(MultiMesh mm, int index)
    {
        var r = Of(mm, index);
        if (!r.HasColour[index]) { r.Colour[index] = mm.GetInstanceColor(index); r.HasColour[index] = true; }   // perf-ok: once per row never written here
        return r.Colour[index];
    }
}
