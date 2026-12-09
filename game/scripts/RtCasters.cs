using System;
using System.Collections.Generic;
using Ms2.Formats.Model;
using Ms2.Formats.World;

namespace Ms2Godot;

/// <summary>A 3x4 affine transform by rows (row X: Xx, Xy, Xz the basis row, Xt the translation; rows Y and Z alike), with no engine
/// type so the ray traced shadow tests link it. It maps a point as Godot's Transform3D does (basis * p + origin).</summary>
public readonly struct RtAffine
{
    public readonly float Xx, Xy, Xz, Xt, Yx, Yy, Yz, Yt, Zx, Zy, Zz, Zt;

    public RtAffine(float xx, float xy, float xz, float xt, float yx, float yy, float yz, float yt, float zx, float zy, float zz, float zt)
    {
        Xx = xx; Xy = xy; Xz = xz; Xt = xt;
        Yx = yx; Yy = yy; Yz = yz; Yt = yt;
        Zx = zx; Zy = zy; Zz = zz; Zt = zt;
    }

    public static RtAffine Identity => new(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0);

    /// <summary>The MS2 Z-up to Godot Y-up turn of the field's World node (FieldBuilder.ZupToYup): (x, y, z) to (x, z, -y).</summary>
    public static RtAffine ZupToYup => new(1, 0, 0, 0, 0, 0, 1, 0, 0, -1, 0, 0);

    /// <summary>An entity placement as ModelBuilder.ToGodot builds it: the scaled rotation, then the translation.</summary>
    public static RtAffine FromXform(Xform x)
    {
        var r = x.R;
        float s = (float)x.S;
        return new((float)r[0] * s, (float)r[1] * s, (float)r[2] * s, (float)x.T.X,
                   (float)r[3] * s, (float)r[4] * s, (float)r[5] * s, (float)x.T.Y,
                   (float)r[6] * s, (float)r[7] * s, (float)r[8] * s, (float)x.T.Z);
    }

    public static RtAffine Translation(float x, float y, float z) => new(1, 0, 0, x, 0, 1, 0, y, 0, 0, 1, z);

    /// <summary>a then b: (a * b) p = a (b p).</summary>
    public static RtAffine operator *(RtAffine a, RtAffine b) => new(
        a.Xx * b.Xx + a.Xy * b.Yx + a.Xz * b.Zx, a.Xx * b.Xy + a.Xy * b.Yy + a.Xz * b.Zy, a.Xx * b.Xz + a.Xy * b.Yz + a.Xz * b.Zz, a.Xx * b.Xt + a.Xy * b.Yt + a.Xz * b.Zt + a.Xt,
        a.Yx * b.Xx + a.Yy * b.Yx + a.Yz * b.Zx, a.Yx * b.Xy + a.Yy * b.Yy + a.Yz * b.Zy, a.Yx * b.Xz + a.Yy * b.Yz + a.Yz * b.Zz, a.Yx * b.Xt + a.Yy * b.Yt + a.Yz * b.Zt + a.Yt,
        a.Zx * b.Xx + a.Zy * b.Yx + a.Zz * b.Zx, a.Zx * b.Xy + a.Zy * b.Yy + a.Zz * b.Zy, a.Zx * b.Xz + a.Zy * b.Yz + a.Zz * b.Zz, a.Zx * b.Xt + a.Zy * b.Yt + a.Zz * b.Zt + a.Zt);

    public (float x, float y, float z) Apply(float x, float y, float z) =>
        (Xx * x + Xy * y + Xz * z + Xt, Yx * x + Yy * y + Yz * z + Yt, Zx * x + Zy * y + Zz * z + Zt);
}

/// <summary>One copy of a caster mesh in the ray traced scene: the mesh's index in <see cref="RtCasterSet.Meshes"/> (its
/// bottom-level structure) and its transform in the field's World node space (Z-up, before <see cref="RtAffine.ZupToYup"/>).</summary>
public readonly record struct RtInstance(int Mesh, RtAffine Transform);

/// <summary>
/// The field's sun shadow casters for the ray traced shadow: the same copies the shadow map draws (FieldBuilder.AddShadowCells:
/// an opaque mesh without NoShadow, each copy whose entity has IsCastingShadow), one bottom-level structure per distinct mesh
/// and one instance per copy. A mesh whose shape the vertex stage moves (billboard, morph) stays out, as do blended and
/// shimmer meshes, which AddDrawCells never takes. An alpha tested mesh with a base map is a cutout: its instance is tested
/// against the base map's alpha when a ray reaches it (<see cref="Cutout"/>).
/// </summary>
public sealed class RtCasterSet
{
    public readonly List<ModelMesh> Meshes = new();
    public readonly List<RtInstance> Instances = new();
    readonly Dictionary<ModelMesh, int> index = new(ReferenceEqualityComparer.Instance);

    public long Triangles { get; private set; }

    /// <summary>Whether mesh <paramref name="m"/> goes into the ray traced scene at all.</summary>
    public static bool Takes(ModelMesh m) =>
        m.Positions != null && m.Positions.Length >= 9 && m.Indices != null && m.Indices.Length >= 3
        && !m.NoShadow && !m.AlphaBlendOn && !m.Shimmer && m.Billboard < 0 && m.Morph == null && !m.Skinned;

    /// <summary>The mesh's triangles are tested against its base map's alpha (field_lit's alpha test) rather than solid.</summary>
    public static bool Cutout(ModelMesh m) => m.AlphaTests && m.Uvs != null && m.Textures.ContainsKey("base");

    /// <summary>Adds the casting copies among <paramref name="ents"/> of mesh <paramref name="mesh"/> placed at
    /// <paramref name="local"/> in its model; returns how many were added.</summary>
    public int Add(ModelMesh mesh, IReadOnlyList<FieldEntity> ents, RtAffine local)
    {
        if (!Takes(mesh)) return 0;
        int added = 0, mi = -1;
        for (int i = 0; i < ents.Count; i++)
        {
            if (!ents[i].CastsShadow) continue;
            if (mi < 0) mi = MeshIndex(mesh);
            Instances.Add(new RtInstance(mi, RtAffine.FromXform(ents[i].Transform) * local));
            Triangles += mesh.Indices.Length / 3;
            added++;
        }
        return added;
    }

    int MeshIndex(ModelMesh mesh)
    {
        if (index.TryGetValue(mesh, out int i)) return i;
        index[mesh] = Meshes.Count;
        Meshes.Add(mesh);
        return Meshes.Count - 1;
    }
}

/// <summary>The capsule a character or npc casts in the ray traced sun shadow, fitted to its model's box, and the capsule's
/// triangles. Coordinates are the owner's local space, Y up.</summary>
public static class RtCapsule
{
    /// <summary>The capsule of a model box: centred on the box, upright, as tall as the box, its radius a quarter of the box's
    /// mean horizontal extent (arms and weapons widen a box well beyond the body), no more than half the height.</summary>
    public static (float cx, float cy, float cz, float radius, float halfHeight) Fit(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
    {
        float h = Math.Max(maxY - minY, 0f) * 0.5f;
        float w = (Math.Max(maxX - minX, 0f) + Math.Max(maxZ - minZ, 0f)) * 0.5f;
        float r = Math.Min(w * 0.25f, h);
        return ((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f, r, h);
    }

    /// <summary>A closed capsule about the origin along Y: hemispheres of <paramref name="radius"/>, total height
    /// 2 * <paramref name="halfHeight"/> (at least 2 * radius). Positions xyz and a triangle list (the instances trace both faces).</summary>
    public static (float[] positions, int[] indices) Mesh(float radius, float halfHeight, int sides = 12, int rings = 4)
    {
        float cyl = Math.Max(halfHeight - radius, 0f);
        var pos = new List<float>();
        pos.AddRange(new[] { 0f, -cyl - radius, 0f });
        for (int row = 0; row < 2 * rings; row++)
        {
            bool top = row >= rings;
            int k = top ? row - rings : row;
            // the bottom hemisphere from just above the pole up to the equator, the top one from the equator up
            double a = top ? Math.PI * 0.5 * k / rings : -Math.PI * 0.5 + Math.PI * 0.5 * (k + 1) / rings;
            float y = (float)Math.Sin(a) * radius + (top ? cyl : -cyl);
            float rr = (float)Math.Cos(a) * radius;
            for (int s = 0; s < sides; s++)
            {
                double t = 2 * Math.PI * s / sides;
                pos.Add(rr * (float)Math.Cos(t)); pos.Add(y); pos.Add(rr * (float)Math.Sin(t));
            }
        }
        pos.AddRange(new[] { 0f, cyl + radius, 0f });
        int last = 1 + 2 * rings * sides;
        var idx = new List<int>();
        int Ring(int r, int s) => 1 + r * sides + (s % sides);
        for (int s = 0; s < sides; s++) idx.AddRange(new[] { 0, Ring(0, s), Ring(0, s + 1) });
        for (int r = 0; r + 1 < 2 * rings; r++)
            for (int s = 0; s < sides; s++)
            {
                idx.AddRange(new[] { Ring(r, s), Ring(r + 1, s), Ring(r + 1, s + 1) });
                idx.AddRange(new[] { Ring(r, s), Ring(r + 1, s + 1), Ring(r, s + 1) });
            }
        for (int s = 0; s < sides; s++) idx.AddRange(new[] { last, Ring(2 * rings - 1, s + 1), Ring(2 * rings - 1, s) });
        return (pos.ToArray(), idx.ToArray());
    }
}

/// <summary>Whether a field runs the ray traced sun shadow: the option is on, the device has ray queries, and the field's sun
/// casts a shadow map today (which the ray traced visibility then replaces). Otherwise no ray traced object is made.</summary>
public static class RtShadowGate
{
    public static bool Active(bool option, bool rayQuery, bool sunCastsMap) => option && rayQuery && sunCastsMap;
}
