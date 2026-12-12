using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Ui.Skills;

namespace Ms2Godot.Net;

/// <summary>The effect service a tail's links play on: the field's (<see cref="World.RegionSkills"/>) or a window avatar's
/// (<see cref="Ui.WindowEffects"/>, the Mushking skin preview).</summary>
public interface ITailEffects
{
    /// <summary>GetLeastLoadedRoot: the node a link's node goes under.</summary>
    Node3D LinkRoot { get; }
    /// <summary>FUN_1411a49c0 with the link's node as the actor: the kept effect's handle, 0 when nothing spawned.</summary>
    public int SpawnOn(string effect, Node3D actor, int casterKind);
    void SetVisible(int handle, bool visible);
    void FadeOut(int handle, float seconds);
    /// <summary>InsertEffect at a place, owned by nothing.</summary>
    void Insert(string effect, Xform at, bool always, int randomIndex, int casterKind);
}

/// <summary>
/// A PC's tails from its additional effects (PC::m_mapTail1280, <see cref="BuffTailSet"/>) with their links on the field's
/// effect service: each link a node under the world effect root (the RegionSkills node) holding its kept effect
/// (FUN_1411a49c0 with the node as the request's actor), the end effect inserted at the link's place when it goes.
/// <see cref="Tick"/> is PC::Update's tail loop (pc.cpp:4478-4484); the owner is read from the PC's visual (its world place,
/// its turn about the up axis and its scale), in client space.
/// STILL-OPEN: SetNodeAlpha on a link reaches only meshes <see cref="NodeFade"/> marks, which effect parts are not, so the
/// owner's fade leaves the links drawn at full alpha (the tail keeps the alpha and hands it to <see cref="NodeFade"/>).
/// </summary>
public sealed class PcTails : ITailLinks
{
    readonly RemoteLayer layer;
    readonly ITailEffects directFx;
    readonly int casterKind;
    public readonly BuffTailSet Set;
    readonly Dictionary<int, (Node3D Node, int Handle)> links = new();
    int nextLink = 1;

    public PcTails(RemoteLayer layer, int casterKind, TailEffectTable table)
    {
        this.layer = layer;
        this.casterKind = casterKind;
        Set = new BuffTailSet(this, table.Find);
    }

    /// <summary>Direct effect-service constructor: scene checks without a network layer, and a window avatar's links (no
    /// buff tails then, <see cref="Set"/> stays empty).</summary>
    internal PcTails(ITailEffects fx, int casterKind, TailEffectTable table)
    {
        directFx = fx;
        this.casterKind = casterKind;
        Set = new BuffTailSet(this, table.Find);
    }

    /// <summary>The links alive now (for the checks).</summary>
    public int LinkNodes => links.Count;
    /// <summary>A link's node (for the checks); null for none.</summary>
    public Node3D LinkNode(int link) => links.TryGetValue(link, out var l) ? l.Node : null;

    ITailEffects Fx => directFx is GodotObject d && GodotObject.IsInstanceValid(d) ? directFx
        : layer != null && GodotObject.IsInstanceValid(layer) ? layer.EffectService : null;

    /// <summary>PC::Update's loop (pc.cpp:4480-4484) with the owner at <paramref name="visual"/>.</summary>
    public void Tick(Node3D visual, int objectId)
    {
        if (Set.Count == 0 || visual == null || !GodotObject.IsInstanceValid(visual) || !visual.IsInsideTree()) return;
        var g = visual.GlobalPosition;
        // Godot (x, y, z) is the client's (x, -z, y) (FieldBuilder.ToGodotPoint); a turn about Godot +y is the client's about +z
        var owner = new TailOwner(objectId, new System.Numerics.Vector3(g.X, -g.Z, g.Y), visual.GlobalRotation.Y, visual.Scale.X);
        Set.Update(owner);
    }

    public int Spawn(string effect, int ownerId, bool visible, System.Numerics.Vector3 at, float turn, float scale)
    {
        int id = nextLink++;
        var fx = Fx;
        var node = new Node3D { Name = "TailLink" };
        // CTailEffectObject::FUN_140acee90 @0x140acee90 (taileffectobject.cpp:165-225): bare NiNode under GetLeastLoadedRoot()
        node.SetMeta(EffectAttach.PlainNodeMeta, true);
        int h = 0;
        if (fx != null)
        {
            fx.LinkRoot.AddChild(node);
            // Place before SpawnOn so EffectSkipMgr::IsOutOfView @0x1411b86e0 and sound events see the link's position, not (0, 0, 0)
            node.GlobalTransform = new Transform3D(new Basis(Vector3.Up, turn).Scaled(new Vector3(scale, scale, scale)), new Vector3(at.X, at.Z, -at.Y));
            h = fx.SpawnOn(effect, node, casterKind);
            if (h != 0 && !visible) fx.SetVisible(h, false);
        }
        links[id] = (node, h);
        return id;
    }

    public void Place(int link, System.Numerics.Vector3 at, float turn, float scale)
    {
        if (!links.TryGetValue(link, out var l) || !GodotObject.IsInstanceValid(l.Node) || !l.Node.IsInsideTree()) return;
        l.Node.GlobalTransform = new Transform3D(new Basis(Vector3.Up, turn).Scaled(new Vector3(scale, scale, scale)), new Vector3(at.X, at.Z, -at.Y));
    }

    public void SetAlpha(int link, float alpha)
    {
        if (links.TryGetValue(link, out var l) && GodotObject.IsInstanceValid(l.Node)) NodeFade.Set(l.Node, alpha, false);
    }

    public void SetVisible(int link, bool visible)
    {
        if (links.TryGetValue(link, out var l) && l.Handle != 0 && Fx is { } fx) fx.SetVisible(l.Handle, visible);
    }

    public void Stop(int link)
    {
        if (!links.Remove(link, out var l)) return;
        if (l.Handle != 0 && Fx is { } fx) fx.FadeOut(l.Handle, 0);
        if (GodotObject.IsInstanceValid(l.Node)) l.Node.QueueFree();
    }

    public void InsertAt(string effect, System.Numerics.Vector3 at, float scale)
    {
        if (string.IsNullOrEmpty(effect) || Fx is not { } fx) return;
        fx.Insert(effect, new Xform(new Vec3(at.X, at.Y, at.Z), Xform.Identity.R, scale), true, 0, casterKind);
    }
}
