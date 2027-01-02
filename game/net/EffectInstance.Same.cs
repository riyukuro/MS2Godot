using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Options;

namespace Ms2Godot.Net;

// One material for an ordinary mesh of a played effect, whichever copy of the effect draws it. A blow that lands on sixty
// monsters plays its hit effect sixty times in one frame: with a material (and a glow mask's) for each mesh of each copy that
// was 1320 materials of about fifteen parameters, set up one by one in the frame the blow landed. The copies differ only in
// what their controllers move by their own time, the opacity, three colours and the maps' rows, and those stand on the
// instances (EachValues, Put), as the clones of a particle system's animated masters have them (CloneShare). So the first
// copy sets the materials up, and another one adds its nodes and its values.
//
// With a material of its own stays a mesh that moves more than its instance has places for (OnInstance), one with a flipbook
// (its frame is the material's), a leader's (EffectInstance.Shared.cs: one draw for all copies already), and every mesh of an
// effect placed in the field: it is built once, and a block of the renderer's table of instance values for each of a field's
// meshes would buy nothing.
public sealed partial class EffectInstance
{
    /// <summary>What decides the look of a mesh's material beside the mesh itself.</summary>
    readonly record struct SameKey(EffectMesh Mesh, ModelBuilder Builder, bool Lit, bool Danger, EffectOpacityGroup Group, bool Mirrored);

    /// <summary>The comparers of an effect's own keys run once, for <see cref="PrecompiledGenerics"/>.</summary>
    internal static void CompareKeys()
    {
        PrecompiledGenerics.Compare<SameKey>();
        PrecompiledGenerics.Compare<MeshForm>();
        PrecompiledGenerics.Compare<SurfaceForm>();
    }

    /// <summary>The material (with its glow mask's) and the state at time 0 of a mesh as the copies now in play draw it. The
    /// last of them to go disposes the materials, so they hold no texture longer than an effect's own do.</summary>
    sealed class SameDraw
    {
        public SameKey Key; public int Users;
        public readonly CloneShare Share = new();

        public void Leave()
        {
            if (--Users > 0) return;
            sames.Remove(Key);
            foreach (var (_, (mat, glow)) in Share.Frames) { mat.Dispose(); glow?.Dispose(); }   // the nodes drawing with them hold them until they go
        }
    }

    // the meshes in play now; main thread, as every effect is built and freed there
    static readonly Dictionary<SameKey, SameDraw> sames = new();

    /// <summary>Whether the copies of a played effect draw this mesh through one material.</summary>
    internal static bool DrawsSame(EffectMesh em) => !em.Master && em.Flips.Count == 0 && OnInstance(em);

    /// <summary>Whether every value that moves on this mesh can stand on its instance, so that others can draw through its
    /// material: what <see cref="EachValues"/> names, on a renderer with room for it. A morph's weights and a lit surface's
    /// specular and gloss map have no place there. The one rule for the clones of a master mesh (<see cref="EachOwn"/>) and for
    /// the copies of a played effect: a new kind of moving value is named in EachValues and written by Put, or kept out here
    /// (EffectSameCheck fails on a part of <see cref="EffectMesh"/> it does not know).</summary>
    static bool OnInstance(EffectMesh em) => em.Morph == null && !em.Surface && !SmallTable && !OwnMaterials;

    SameDraw joining;   // of the mesh being built, until the effect lists it (Build): left again if the build fails (Abandoned)

    SameDraw JoinSame(EffectMesh em)
    {
        // a two-sided mesh draws alike in a mirrored world
        var key = new SameKey(em, mb, useLighting, danger, opacityGroup, mirrored && em.Mesh.Cull != FaceCull.None);
        if (!sames.TryGetValue(key, out var d)) sames[key] = d = new SameDraw { Key = key };
        d.Users++;
        return d;
    }

    /// <summary>The state of an ordinary mesh: the first copy's is built whole and leaves the next ones its state at time 0,
    /// which they start from with a node of their own.</summary>
    MeshState BuildSame(EffectMesh em, bool skin)
    {
        var d = joining = JoinSame(em);
        MeshState ms;
        if (d.Share.Start == null)
        {
            ms = BuildMeshState(em, null, skin, d.Share);
            owned.Remove(ms.Mat);
        }
        else
        {
            ms = d.Share.Start.Another();
            var mesh = SharedMesh(mb, em, skin, null);   // before the node: nobody would own the node of a mesh that fails
            ms.Node = Own(new MeshInstance3D { Mesh = mesh, MaterialOverride = ms.Mat, Name = NodeName(em.Mesh.Name ?? "mesh"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            if (em.Mesh.Shimmer) WatchShimmer(ms.Node);
        }
        ms.Same = d;
        ms.At3D = ms.Node.GetInstance();
        return ms;
    }

    /// <summary>The rest of a mesh of <see cref="BuildSame"/> once its bones are there: its glow twin and its values.</summary>
    void StartSame(MeshState ms)
    {
        var (mat, glow) = ms.Each.Frames[0];
        if (GlowTwin(ms, glow) is { } gm && glow == null)
        {
            owned.Remove(gm);
            ms.Each.Frames[0] = (mat, gm);
        }
        PutAll(ms);
    }

    /// <summary>Draws a mesh through the material for what the effect is now: another opacity group, or a world turned inside
    /// out. The first to need that one makes it as a copy of the one it had.</summary>
    void Reshare(MeshState ms)
    {
        var old = ms.Same;
        var d = JoinSame(ms.Def);
        if (d == old) { d.Users--; return; }
        ShaderMaterial mat, glow;
        try { (mat, glow) = CopySame(ms, d); }
        catch { d.Leave(); throw; }   // it goes on drawing with the one it had
        ms.Same = d; ms.Each = d.Share;
        ms.Node.MaterialOverride = ms.Mat = mat;
        if (ms.Twin != null) ms.Twin.MaterialOverride = ms.Glow = glow;
        old.Leave();
    }

    /// <summary>The materials of <paramref name="d"/>, made from those the mesh draws with now if it has none yet.</summary>
    (ShaderMaterial Mat, ShaderMaterial Glow) CopySame(MeshState ms, SameDraw d)
    {
        var share = d.Share;
        var (mat, glow) = share.Frames.GetValueOrDefault(0);
        if (mat == null)
        {
            mat = MaterialCopy.Of(ms.Mat);
            mat.Shader = ShaderOf(ms.Def, ms.Add, d.Key.Mirrored, 0, true);
            mat.SetShaderParameter(FxParam.OpacityGroup, (int)opacityGroup);
            share.Start = ms.Same.Share.Start.Another();
            share.Start.Mat = mat; share.Start.Each = share;
        }
        if (glow == null && ms.Glow != null)
        {
            glow = MaterialCopy.Of(ms.Glow);
            glow.Shader = MaskShader(ms.Def.Mesh, d.Key.Mirrored, 0, true);
            glow.SetShaderParameter(FxParam.OpacityGroup, (int)opacityGroup);
        }
        return share.Frames[0] = (mat, glow);
    }

    /// <summary>Gives a mesh a material of its own, equal to the one it shared: for a texture only this effect shows
    /// (<see cref="SetMeshBaseTexture"/>). Its moving values stay on its instance.</summary>
    void LeaveSame(MeshState ms)
    {
        if (ms.Same == null) return;
        ms.Node.MaterialOverride = ms.Mat = Own(MaterialCopy.Of(ms.Mat));
        if (ms.Twin != null) ms.Twin.MaterialOverride = ms.Glow = Own(MaterialCopy.Of(ms.Glow));
        ms.Each = new CloneShare { Fx = this };
        ms.Same.Leave();
        ms.Same = null;
    }
}
