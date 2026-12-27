using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// The bounds the renderer sorts blended draws on (<see cref="NativeSort"/>), read back and compared with the client's bounds
/// worked out here from the nodes, the skeletons and the poses of the same frame.
/// </summary>
static class SortSpheres
{
    /// <summary>A draw and the world bound the client's rule gives it.</summary>
    public readonly record struct Want(GeometryInstance3D Node, Vector3 Center, float Radius);

    /// <summary>The same with what the engine had for the frame.</summary>
    public readonly record struct Seen(Want Want, NativeSort.Given Given)
    {
        public GeometryInstance3D Node => Want.Node;
        public float Off => Given.Has == 0f ? float.PositiveInfinity : Math.Max(Given.Center.DistanceTo(Want.Center), Math.Abs(Given.Radius - Want.Radius));
        public bool Right => Off <= Same;
        public override string ToString() => $"{Node.Name}: the engine sorts it on {(Given.Has == 0f ? "nothing" : $"{Given.Center} r {Given.Radius}")}, its bound is {Want.Center} r {Want.Radius}";
    }

    /// <summary>Two numbers this near are the same after float rounding (game units; a block is 150).</summary>
    public const float Same = 0.05f;

    /// <summary>A display draws; a headless run draws nothing and its server keeps no skeletons.</summary>
    public static readonly bool Drawing = DisplayServer.GetName() != "headless";

    /// <summary>The character meshes under <paramref name="root"/> that are sorted now and drawn.</summary>
    public static List<Want> Characters(Node root) => CharacterAlphaSort.Listed()
        .Where(kv => kv.Key.IsVisibleInTree() && root.IsAncestorOf(kv.Key)).Select(kv => Of(kv.Key, kv.Value)).ToList();

    /// <summary>A character mesh's bound where the mesh is drawn now: NiSkinningMeshModifier::UpdateModelBounds, NiBound::Update.</summary>
    public static Want Of(MeshInstance3D mi, CharacterAlphaSort.Item it)
    {
        BakedPlayer.Owners.TryGetValue(mi, out var player);
        bool posed = player?.Row != null;
        Transform3D Bone(int b) => posed ? player.BoneGlobal(b, AnimClock.Now) : it.Skel.GetBoneGlobalPose(b);
        if (it.Bones == null)
        {
            var at = it.Model != null ? it.Skel.GlobalTransform * it.ToSkel
                : posed && it.Bone >= 0 ? it.Skel.GlobalTransform * Bone(it.Bone) * it.Local : mi.GlobalTransform;
            return new Want(mi, at * it.Center, at.Basis.Scale.X * it.Radius);
        }
        Vector3 c = default; float r = 0;
        for (int i = 0; i < it.Bones.Length; i++)
        {
            var (b, x) = (it.Model.BoneBounds[i].Bound, Bone(it.Bones[i]));
            var (bc, br) = (x * new Vector3(b[0], b[1], b[2]), x.Basis.Scale.X * b[3]);
            (c, r) = i == 0 ? (bc, br) : AlphaSort.Merge(c, r, bc, br);
        }
        var place = it.Skel.GlobalTransform * it.ToSkel;
        return new Want(mi, place * c, place.Basis.Scale.X * r);
    }

    public static List<Seen> Read(List<Want> wants)
    {
        var given = new NativeSort.Given[wants.Count];
        NativeSort.Read(wants.Select(w => w.Node.GetInstance().Id).ToArray(), given);
        return wants.Select((w, i) => new Seen(w, given[i])).ToList();
    }

    public static NativeSort.Given Read(GeometryInstance3D node)
    {
        var given = new NativeSort.Given[1];
        NativeSort.Read([node.GetInstance().Id], given);
        return given[0];
    }

    /// <summary>
    /// Lets one frame be drawn and gives its draws with what the engine sorted them on. The bounds are worked out as the frame goes
    /// to the renderer, and the engine is asked before the next one's steps move anything (FramePostDraw reaches the main thread
    /// too late for that with a render thread). A headless run compares at the start of the next frame instead.
    /// </summary>
    public static async Task<List<Seen>> Frame(SceneTree tree, Func<List<Want>> wants)
    {
        if (!Drawing)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            return Read(wants());
        }
        List<Want> at = null;
        List<Seen> seen = null;
        Exception failed = null;
        void Drawn() { try { at ??= wants(); } catch (Exception e) { failed = e; at = new(); } }
        void Next() { if (at != null && seen == null) seen = Read(at); }
        RenderingServer.FramePreDraw += Drawn;
        tree.PhysicsFrame += Next;
        tree.ProcessFrame += Next;
        try { while (seen == null) await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame); }
        finally
        {
            RenderingServer.FramePreDraw -= Drawn;
            tree.PhysicsFrame -= Next;
            tree.ProcessFrame -= Next;
        }
        if (failed != null) throw failed;
        return seen;
    }
}
