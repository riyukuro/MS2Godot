using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Ui;

namespace Ms2Godot.Net;

/// <summary>
/// Visuals for active fishing guides (local and remote PCs, CFishingGuideObject, cubecraft_1.cpp:922-1233) and the
/// local player's equipped fishing rod (StateFishing::EquipRod @0x140ddb740, statefishingdata.cpp:464-539).
/// All nodes, materials, meshes and per-guide records are created once on guide creation and reused in-place with zero
/// per-frame heap allocations.
/// </summary>
public sealed class LiveFishingVisuals
{
    static readonly StringName RodAttachBone = "Weapon_Hand_R_Point";
    static readonly StringName EndPointDummy = "End_Point01";
    const int LineSegments = 12;

    sealed class Visual
    {
        public long GuideId;
        public long OwnerUid;
        public Node3D FloatRoot;
        public MeshInstance3D FloatMesh;
        public MeshInstance3D LineMesh;
        public ImmediateMesh Immediate;
    }

    readonly Dictionary<long, Visual> visuals = new();
    readonly List<long> scratchDrop = new();
    Node3D parent;
    StandardMaterial3D lineMaterial;
    StandardMaterial3D floatMaterial;
    SphereMesh sharedFloatSphere;
    static CylinderMesh sharedRodMesh;
    static StandardMaterial3D rodMaterial;
    Node3D ownRodNode;
    Node3D ownRodTip;

    public int ActiveVisualCount => visuals.Count;
    public bool OwnRodAttached => ownRodNode != null && GodotObject.IsInstanceValid(ownRodNode);

    /// <summary>Equips the fishing rod mesh on the local player's right hand bone (or Visual fallback).</summary>
    public void EquipOwnRod(Player player, int rodItemId)
    {
        UnequipOwnRod();
        if (player == null || !GodotObject.IsInstanceValid(player) || player.Visual == null || rodItemId <= 0) return;
        ownRodNode = AttachRod(player.Visual, out ownRodTip);
    }

    /// <summary>The rod node on a pc body's hand bone (else on the body), with its tip dummy; shared mesh and material.</summary>
    public static Node3D AttachRod(Node3D visual, out Node3D tip)
    {
        sharedRodMesh ??= new CylinderMesh { TopRadius = 1.5f, BottomRadius = 2.5f, Height = 160f, RadialSegments = 6, Rings = 1 };
        rodMaterial ??= new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.38f, 0.22f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        Node3D holder = CreateRodHost(visual);
        var rod = new MeshInstance3D
        {
            Name = "RodMesh",
            Mesh = sharedRodMesh,
            MaterialOverride = rodMaterial,
            Position = new Vector3(0f, 80f, 0f),
        };
        holder.AddChild(rod);
        tip = new Node3D { Name = EndPointDummy, Position = new Vector3(0f, 160f, 0f) };
        holder.AddChild(tip);
        return holder;
    }

    /// <summary>Detaches and frees the local player's fishing rod node (StateFishing::vfunc_5 @0x140dda770).</summary>
    public void UnequipOwnRod()
    {
        if (ownRodNode != null && GodotObject.IsInstanceValid(ownRodNode))
            ownRodNode.QueueFree();
        ownRodNode = null;
        ownRodTip = null;
    }

    /// <summary>Synchronises float and line visuals for every active guide (local and remote) with zero per-frame allocations.</summary>
    public void Sync(Node3D root, FishingState fishing, long ownCharacterId, Player ownPlayer, RemoteLayer remote)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) { Clear(); return; }
        if (parent != root) { Clear(); parent = root; }

        var guides = fishing.Guides;
        var guideValues = fishing.GuideValues;
        if (visuals.Count > 0)
        {
            scratchDrop.Clear();
            foreach (var id in visuals.Keys)
                if (!guides.ContainsKey(id)) scratchDrop.Add(id);
            for (int i = 0; i < scratchDrop.Count; i++)
                RemoveVisual(scratchDrop[i]);
            scratchDrop.Clear();
        }
        if (guides.Count == 0) return;

        EnsureSharedResources();
        foreach (var g in guideValues)
        {
            if (!visuals.TryGetValue(g.GuideId, out var vis))
                vis = CreateVisual(g);

            var floatWorld = FieldBuilder.ToGodotPoint(new Vec3(g.Position.X, g.Position.Y, g.Position.Z));
            vis.FloatRoot.GlobalPosition = floatWorld;

            bool isOwn = g.OwnerUid == ownCharacterId;
            int pcSub;
            Vector3 rodTip;
            bool hasOwner = false;
            if (isOwn && ownPlayer != null && GodotObject.IsInstanceValid(ownPlayer))
            {
                pcSub = ownPlayer.FishingSub;
                rodTip = OwnRodTip(ownPlayer);
                hasOwner = true;
            }
            else if (!isOwn && remote != null && remote.TryFishingPc(g.OwnerUid, out var remoteRoot, out int rSub))
            {
                pcSub = rSub;
                rodTip = remoteRoot.GlobalPosition + new Vector3(0f, 120f, 0f);
                hasOwner = true;
            }
            else
            {
                pcSub = FishingState.SubIdle;
                rodTip = floatWorld;
            }

            bool showFloat = g.Visible || (hasOwner && pcSub != FishingState.SubStart);
            vis.FloatRoot.Visible = showFloat;

            var im = vis.Immediate;
            im.ClearSurfaces();
            if (hasOwner && showFloat)
            {
                var rodMs2 = new System.Numerics.Vector3(rodTip.X, -rodTip.Z, rodTip.Y);
                var floatMs2 = g.Position;
                if (FishingState.BuildLineControlPoints(pcSub, rodMs2, floatMs2, out var p0, out var p1, out var p2, out var p3))
                {
                    im.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
                    for (int s = 0; s <= LineSegments; s++)
                    {
                        float t = s / (float)LineSegments;
                        var pt = FishingState.EvaluateLinePoint(p0, p1, p2, p3, t);
                        im.SurfaceAddVertex(new Vector3(pt.X, pt.Z, -pt.Y));
                    }
                    im.SurfaceEnd();
                    vis.LineMesh.Visible = true;
                }
                else
                {
                    vis.LineMesh.Visible = false;
                }
            }
            else
            {
                vis.LineMesh.Visible = false;
            }
        }
    }

    Vector3 OwnRodTip(Player ownPlayer)
    {
        if (ownRodTip != null && GodotObject.IsInstanceValid(ownRodTip) && ownRodTip.IsInsideTree())
            return ownRodTip.GlobalPosition;
        if (ownRodNode != null && GodotObject.IsInstanceValid(ownRodNode) && ownRodNode.IsInsideTree())
            return ownRodNode.GlobalPosition;
        return ownPlayer.GlobalPosition + new Vector3(0f, 120f, 0f);
    }

    void EnsureSharedResources()
    {
        lineMaterial ??= new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.96f, 1f, 0.9f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        floatMaterial ??= new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.25f, 0.2f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        sharedFloatSphere ??= new SphereMesh { Radius = 12f, Height = 24f, RadialSegments = 8, Rings = 4 };
    }

    Visual CreateVisual(FishingState.GuideEntry g)
    {
        var floatRoot = new Node3D { Name = $"FishingGuide_{g.GuideId}" };
        var floatMesh = new MeshInstance3D { Name = "Float", Mesh = sharedFloatSphere, MaterialOverride = floatMaterial };
        floatRoot.AddChild(floatMesh);
        var im = new ImmediateMesh();
        var lineMesh = new MeshInstance3D { Name = $"FishingLine_{g.GuideId}", Mesh = im, MaterialOverride = lineMaterial };
        parent.AddChild(floatRoot);
        parent.AddChild(lineMesh);
        var vis = new Visual { GuideId = g.GuideId, OwnerUid = g.OwnerUid, FloatRoot = floatRoot, FloatMesh = floatMesh, LineMesh = lineMesh, Immediate = im };
        visuals[g.GuideId] = vis;
        return vis;
    }

    void RemoveVisual(long guideId)
    {
        if (!visuals.Remove(guideId, out var vis)) return;
        FreeVisual(vis);
    }

    /// <summary>The nodes queued free; the line's ImmediateMesh detached and disposed now, not left to the finalizer.</summary>
    static void FreeVisual(Visual vis)
    {
        if (vis.FloatRoot != null && GodotObject.IsInstanceValid(vis.FloatRoot)) vis.FloatRoot.QueueFree();
        if (vis.LineMesh != null && GodotObject.IsInstanceValid(vis.LineMesh)) { vis.LineMesh.Mesh = null; vis.LineMesh.QueueFree(); }
        vis.Immediate?.Dispose();
        vis.Immediate = null;
    }

    /// <summary>Removes all float guides, lines, and the equipped rod (field change, relogin, disconnect).</summary>
    public void Clear()
    {
        foreach (var vis in visuals.Values) FreeVisual(vis);
        visuals.Clear();
        UnequipOwnRod();
        parent = null;
    }

    static Node3D CreateRodHost(Node3D visual)
    {
        int count = visual.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            if (visual.GetChild(i) is Skeleton3D sk)
            {
                int bone = sk.FindBone(RodAttachBone);
                if (bone >= 0)
                {
                    var att = new BoneAttachment3D { Name = "FishingRod", BoneName = RodAttachBone };
                    sk.AddChild(att);
                    return att;
                }
            }
        }
        var holder = new Node3D { Name = "FishingRod" };
        visual.AddChild(holder);
        return holder;
    }
}
