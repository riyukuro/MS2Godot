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
/// The field's static sun shadow casters for the ray traced shadow: of the copies the shadow map would draw
/// (FieldBuilder.AddShadowCells: an opaque mesh without NoShadow, each copy whose entity has IsCastingShadow), the ones that
/// never change, one bottom-level structure per distinct mesh and one instance per copy. The rest stay with the shadow map,
/// which the ray traced shadow keeps for everything that moves (<see cref="Add"/>): a mesh whose shape the vertex stage
/// moves (billboard, morph, skinned), a cutout whose opacity is not its base map's alpha times a constant, and copies whose
/// draw a runtime state hides or moves. Blended and shimmer meshes cast no map shadow (AddDrawCells never takes them). An
/// alpha tested mesh with a base map is a cutout: its instance is tested against the base map's alpha when a ray reaches
/// it (<see cref="Cutout"/>); an alpha tested mesh without one (no base map or no uvs) still drops pixels in field_lit,
/// so it stays with the map too.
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
        && !m.NoShadow && !m.AlphaBlendOn && !m.Shimmer && m.Billboard < 0 && m.Morph == null && !m.Skinned
        && !(m.AlphaTests && (!Cutout(m) || OpacityNotBaseAlpha(m)));

    /// <summary>field_lit's opacity is not the base map's alpha times the material alpha: the vertex alpha (vc_opacity, a
    /// mesh lit AMB_DIFF), an animated material alpha, or the glass material's specular added to it. The traced cutout tests
    /// the base map times the material alpha only, so such a cutout is left to the shadow map, which draws field_lit itself.</summary>
    public static bool OpacityNotBaseAlpha(ModelMesh m) => m.VertexColorsAmbDiff || m.AlphaAnim != null || m.ActiveMaterial == "MS2GlassMaterial";

    /// <summary>The mesh's triangles are tested against its base map's alpha (field_lit's alpha test) rather than solid.</summary>
    public static bool Cutout(ModelMesh m) => m.AlphaTests && m.Uvs != null && m.Textures.ContainsKey("base");

    /// <summary>Adds the casting copies among <paramref name="ents"/> of mesh <paramref name="mesh"/> placed at
    /// <paramref name="local"/> in its model, except those <paramref name="changes"/> holds for (a runtime state hides or
    /// moves their draw, which a structure built once does not follow); returns how many were added. The casting copies
    /// left out (all of them when the mesh is not taken) go to <paramref name="toMap"/>, for the shadow map.</summary>
    public int Add(ModelMesh mesh, IReadOnlyList<FieldEntity> ents, RtAffine local, Func<FieldEntity, bool> changes = null, List<FieldEntity> toMap = null)
    {
        bool takes = Takes(mesh);
        int added = 0, mi = -1;
        for (int i = 0; i < ents.Count; i++)
        {
            if (!ents[i].CastsShadow) continue;
            if (!takes || changes != null && changes(ents[i])) { toMap?.Add(ents[i]); continue; }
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

/// <summary>Whether a field runs the ray traced sun shadow: the option is on, the device has ray queries, and the field's sun
/// casts a shadow map (which then draws only the moving casters, the traced visibility the static ones). Otherwise no ray
/// traced object is made.</summary>
public static class RtShadowGate
{
    public static bool Active(bool option, bool rayQuery, bool sunCastsMap) => option && rayQuery && sunCastsMap;
}

/// <summary>The rendering device's ray traced shadow state: whether it traces rays from a compute shader, asked once as the
/// device does not change, and whether the visibility pass failed to start on it. After a failed start every later field
/// reads the device as unusable and builds the full shadow map rows; the field it failed on keeps the map's moving casters
/// only. <see cref="Usable"/> runs on the main thread (field load), <see cref="PassFailed"/> on the render thread.</summary>
public sealed class RtDevice
{
    bool? rayQuery;
    volatile bool failed;

    public bool Usable(Func<bool> query) => !failed && (rayQuery ??= query());

    public void PassFailed() => failed = true;
}
