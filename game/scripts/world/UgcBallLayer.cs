using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2Godot.Net;

namespace Ms2Godot.World;

/// <summary>
/// Draws and steps the field's <c>CUGCBallObject</c> home balls (<see cref="UgcBallManager"/>, ugcballobject.cpp:66-370).
/// The physics tick runs only while a ball is in the field, asks the floor only for an awake ball (one reused ray query, freed
/// with the layer) and moves a ball's node only when its pose changed: no per-frame allocation.
/// The kick is the world pass's movers loop (<see cref="Ms2.Ui.Hud.TombTagPass.RunMovers"/>).
/// </summary>
public sealed partial class UgcBallLayer : Node3D
{
    readonly PackSet packs;
    readonly ModelBuilder builder;
    readonly UgcBallManager manager = new();
    readonly List<VisualEntry> visuals = new();
    readonly Func<UgcBallEntity, float?> floorProbe;
    readonly Action<UgcBallEntity> ownerSync;
    readonly BallWallSweep wallSweep;
    /// <summary>Made at the first probe, freed in <see cref="_ExitTree"/>.</summary>
    PhysicsRayQueryParameters3D rayQuery;
    /// <summary>The wall sweep's query, made at the first sweep, freed in <see cref="_ExitTree"/>.</summary>
    PhysicsRayQueryParameters3D wallQuery;
    /// <summary>The space state of the running tick (read once per tick).</summary>
    PhysicsDirectSpaceState3D tickSpace;

    LiveSession boundSession;
    Action<UgcBallMessage> onBall;
    Func<float> gravityProvider;

    struct VisualEntry
    {
        public UgcBallEntity Ball;
        public Node3D Root;
        public System.Numerics.Vector3 Position;
        public System.Numerics.Quaternion Orientation;
    }

    public UgcBallManager Manager => manager;

    public UgcBallLayer(PackSet packs, ModelBuilder builder, Func<float> gravityProvider = null)
    {
        this.packs = packs;
        this.builder = builder;
        this.gravityProvider = gravityProvider;
        Name = "UgcBalls";
        floorProbe = ProbeFloorMs2;
        ownerSync = SendOwnerSync;
        wallSweep = SweepWallMs2;
        manager.Added += OnBallAdded;
        manager.Removed += OnBallRemoved;
    }

    public UgcBallLayer()
    {
        floorProbe = ProbeFloorMs2;
        ownerSync = SendOwnerSync;
        wallSweep = SweepWallMs2;
    }

    public override void _Ready() => SetPhysicsProcess(visuals.Count > 0);

    public override void _EnterTree()
    {
        var live = LiveSession.Instance;
        if (live != null)
        {
            boundSession = live;
            onBall = m => manager.Apply(m, live.CharacterId);
            live.UgcBallReceived += onBall;
        }
    }

    public override void _ExitTree()
    {
        if (boundSession != null && onBall != null)
        {
            boundSession.UgcBallReceived -= onBall;
            boundSession = null;
            onBall = null;
        }
        manager.Clear();
        rayQuery?.Dispose();
        rayQuery = null;
        wallQuery?.Dispose();
        wallQuery = null;
        tickSpace = null;
    }

    /// <summary>WorldService::FUN_141bca630 (worldservice_1.cpp:856-864): wakes all balls on gravity change.</summary>
    public void WakeAll() => manager.WakeAll();

    void OnBallAdded(UgcBallEntity ball)
    {
        var root = new Node3D { Name = $"UGCBall_{ball.ObjectId}" };
        Node3D meshNode = BuildBallVisual(ball.Scale);
        root.AddChild(meshNode);
        AddChild(root);
        SyncNodeTransform(root, ball);
        visuals.Add(new VisualEntry { Ball = ball, Root = root, Position = ball.PositionMs2, Orientation = ball.Orientation });
        SetPhysicsProcess(true);
    }

    void OnBallRemoved(UgcBallEntity ball)
    {
        for (int i = visuals.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(visuals[i].Ball, ball)) continue;
            if (IsInstanceValid(visuals[i].Root)) visuals[i].Root.QueueFree();
            visuals.RemoveAt(i);
            if (visuals.Count == 0) SetPhysicsProcess(false);
            return;
        }
    }

    Node3D BuildBallVisual(float scale)
    {
        if (packs != null && builder != null)
        {
            const string MapArchive = "Resource/Model/Map";
            string archive = MapArchive;
            string entry = packs.FindByFileName(MapArchive, UgcBallEntity.ModelAsset + ".nif");
            if (string.IsNullOrEmpty(entry))
            {
                archive = ModelBuilder.ModelArchive;
                entry = packs.FindByFileName(archive, UgcBallEntity.ModelAsset + ".nif");
            }
            if (!string.IsNullOrEmpty(entry))
            {
                try
                {
                    var md = builder.LoadModel(archive, entry);
                    if (md != null && md.Meshes.Count > 0)
                    {
                        var built = builder.Build(md, UgcBallEntity.ModelAsset);
                        if (built != null)
                        {
                            built.Scale = new Vector3(scale, scale, scale);
                            return built;
                        }
                    }
                }
                catch (Exception e) { GD.PushWarning($"ugc ball model {UgcBallEntity.ModelAsset}: {e.Message}"); }
            }
        }
        // Fallback sphere mesh matching CUGCBallObject's radius (75 * scale)
        var sphere = new SphereMesh { Radius = 75f * scale, Height = 150f * scale };
        return new MeshInstance3D { Mesh = sphere };
    }

    public override void _PhysicsProcess(double delta)
    {
        if (visuals.Count == 0) { SetPhysicsProcess(false); return; }
        float dt = (float)delta;
        float gravityMs2 = gravityProvider != null ? gravityProvider() : -980f;
        long myChar = boundSession?.CharacterId ?? 0;
        uint nowMs = (uint)Time.GetTicksMsec();
        tickSpace = null;
        manager.StepAll(dt, gravityMs2, floorProbe, nowMs, myChar, ownerSync, wallSweep);
        tickSpace = null;
        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(visuals);
        for (int i = 0; i < span.Length; i++)
        {
            ref var v = ref span[i];
            var b = v.Ball;
            if (b.PositionMs2 == v.Position && b.Orientation == v.Orientation) continue;
            v.Position = b.PositionMs2;
            v.Orientation = b.Orientation;
            SyncNodeTransform(v.Root, b);
        }
    }

    static void SyncNodeTransform(Node3D root, UgcBallEntity b)
    {
        root.Position = new Vector3(b.PositionMs2.X, b.PositionMs2.Z, -b.PositionMs2.Y);
        var q = b.Orientation;
        root.Quaternion = new Quaternion(q.X, q.Z, -q.Y, q.W);
    }

    /// <summary>
    /// The ground under an awake ball, standing in for the PhysX scene's static shapes: a ray down the ball's centre from its
    /// top to 400 below its bottom, on the groups a down ray takes (MoveConfig.DownRayGroups) and front faces only.
    /// </summary>
    float? ProbeFloorMs2(UgcBallEntity b)
    {
        var space = tickSpace ??= GetWorld3D()?.DirectSpaceState;
        if (space == null) return null;
        rayQuery ??= new PhysicsRayQueryParameters3D
        {
            CollisionMask = Ms2Godot.Movement.MoveConfig.DownRayGroups, HitBackFaces = false, HitFromInside = false,
            CollideWithAreas = false, CollideWithBodies = true,
        };
        var p = b.PositionMs2;
        rayQuery.From = new Vector3(p.X, p.Z + b.Radius, -p.Y);
        rayQuery.To = new Vector3(p.X, p.Z - b.Radius - 400f, -p.Y);
        return RayQuery.CastPosition(space, rayQuery)?.Y;
    }

    /// <summary>
    /// The walls beside an awake ball, standing in for the PhysX scene's static shapes the sphere touches: a ray along the
    /// ball's level move on the floor ray's groups (MoveConfig.DownRayGroups: what a pc collides with but npcs), both faces,
    /// since the sphere meets a wall from either side.
    /// </summary>
    bool SweepWallMs2(System.Numerics.Vector3 fromMs2, System.Numerics.Vector3 toMs2, out System.Numerics.Vector3 hitMs2,
        out System.Numerics.Vector3 normalMs2)
    {
        hitMs2 = normalMs2 = default;
        var space = tickSpace ??= GetWorld3D()?.DirectSpaceState;
        if (space == null) return false;
        wallQuery ??= new PhysicsRayQueryParameters3D
        {
            CollisionMask = Ms2Godot.Movement.MoveConfig.DownRayGroups, HitBackFaces = true, HitFromInside = false,
            CollideWithAreas = false, CollideWithBodies = true,
        };
        wallQuery.From = new Vector3(fromMs2.X, fromMs2.Z, -fromMs2.Y);
        wallQuery.To = new Vector3(toMs2.X, toMs2.Z, -toMs2.Y);
        if (!RayQuery.Cast(space, wallQuery, out var hit, out _)) return false;
        hitMs2 = new System.Numerics.Vector3(hit.Position.X, -hit.Position.Z, hit.Position.Y);
        normalMs2 = new System.Numerics.Vector3(hit.Normal.X, -hit.Normal.Z, hit.Normal.Y);
        return true;
    }

    void SendOwnerSync(UgcBallEntity b)
    {
        if (boundSession == null) return;
        boundSession.SendHomeAction(new HomeActionBallSyncRequest(
            b.ObjectId,
            b.PositionMs2.X, b.PositionMs2.Y, b.PositionMs2.Z,
            b.LinearVelocity.X, b.LinearVelocity.Y, b.LinearVelocity.Z,
            b.AngularVelocity.X, b.AngularVelocity.Y, b.AngularVelocity.Z));
    }
}
