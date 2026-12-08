using System.Numerics;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;

namespace Ms2.Ui;

/// <summary>
/// CUGCBallObject (ugcballobject.cpp:66-370, class id 0x06200073): one kickable home ball, a PhysX sphere of the clamped
/// radius (60 to 300, scale radius / 75) with restitution 1, dynamic friction 0.1 and mass 1 (CreateActor, :145-183), the
/// owner's sync every 100 ms (vfunc_53, :231-268), the sync and hit packets (FUN_140dee050, FUN_140dee220) and the wake on a
/// gravity change (FUN_140ded6d0, :135-142).
/// The PhysX scene is stood in for by a floor probe and a level wall sweep (<see cref="StopAtWall"/>): the scene's bounce
/// threshold (NX_BOUNCE_THRESHOLD -10, ms2.cpp:1077) and the averaged restitution against the static ground (1 and 0: 0.5),
/// and PhysX 2.8's default sleep velocities (0.15 m/s, 0.14 rad/s) with the 0.4 s wake counter. Ticked in place with no
/// per-frame allocation.
/// </summary>
public sealed class UgcBallEntity
{
    public const string ModelAsset = "ugc_fi_prop_ball_A01";
    public const float MinRadius = 60f;
    public const float MaxRadius = 300f;
    public const float ScaleDivisor = 75f;
    /// <summary>The ball material's restitution (CreateActor, ugcballobject.cpp:153).</summary>
    public const float Restitution = 1.0f;
    /// <summary>The restitution of a ground contact: PhysX's default NX_CM_AVERAGE of the ball's 1 and the static ground's 0.</summary>
    public const float EffectiveRestitution = 0.5f;
    /// <summary>NX_BOUNCE_THRESHOLD -10 (ms2.cpp:1077): a contact's normal speed up to 10 m/s does not bounce.</summary>
    public const float BounceThreshold = 10f;
    public const float DynamicFriction = 0.1f;
    public const float Mass = 1.0f;
    public const uint SyncIntervalMs = 100u;
    public const float KickForceScale = 1500f;
    public const float KickLiftZ = 0.75f;
    public const float CorrectionEpsilonSq = 1.1920929e-07f;
    /// <summary>PhysX 2.8's default sleep velocities (NX_DEFAULT_SLEEP_LIN_VEL_SQUARED 0.15², NX_DEFAULT_SLEEP_ANG_VEL_SQUARED
    /// 0.14²): the body sleeps after <see cref="WakeCounter"/> seconds below both.</summary>
    public const float SleepLinearSq = 0.15f * 0.15f, SleepAngularSq = 0.14f * 0.14f;
    /// <summary>wakeUp(0.4) (FUN_140ded6d0, ugcballobject.cpp:140), PhysX's wake counter.</summary>
    public const float WakeCounter = 0.39999998f;
    public const float PhysScale = 0.01f;   // NiPhysXTypes: 100 game units = 1 PhysX meter
    /// <summary>A hit whose normal is steeper than this (|z| of the unit normal) is a wall to the sweep; a flatter one is
    /// the floor ray's.</summary>
    public const float WallNormalMaxZ = 0.7f;
    /// <summary>How far below its last rest point an awake ball falls before the port puts it back there (see
    /// <see cref="Step"/>).</summary>
    public const float FallResetDepth = 3000f;

    public int ObjectId { get; }
    public long OwnerCharId { get; }
    /// <summary>m_fRadius in game units, clamped to [60, 300] (Init, ugcballobject.cpp:91-95).</summary>
    public float Radius { get; }
    /// <summary>SetScale(radius / 75) (ugcballobject.cpp:96, 254).</summary>
    public float Scale => Radius / ScaleDivisor;
    /// <summary>The sphere's radius in PhysX meters (radius / 100, :162).</summary>
    public float RadiusMeters => Radius * PhysScale;

    /// <summary>The sphere's centre in MS2 game units (Z up).</summary>
    public Vector3 PositionMs2;
    /// <summary>The linear velocity in PhysX m/s (the sync packet's units).</summary>
    public Vector3 LinearVelocity;
    /// <summary>The angular velocity in rad/s.</summary>
    public Vector3 AngularVelocity;
    public Quaternion Orientation = Quaternion.Identity;
    /// <summary>m_vVel in PhysX meters: the last sync's error (FUN_140dee050, :283), worked off by <see cref="Step"/>.</summary>
    public Vector3 CorrectionMeters;
    /// <summary>m_nLastSend (vfunc_53, :256, :266).</summary>
    public uint LastSendMs;
    public bool Awake = true;
    /// <summary>PhysX's wake counter: counts down only while the body is below the sleep velocities.</summary>
    public float WakeTimer = WakeCounter;
    /// <summary>Where the ball last touched the floor, at the place the floor was read (its spawn point until then): the
    /// point a ball that fell out of the field goes back to.</summary>
    public Vector3 RestMs2;

    /// <summary>CUGCBallObject::Init (@0x140decfc0, ugcballobject.cpp:83-104) and CreateActor (:170-172).</summary>
    public UgcBallEntity(int objectId, long ownerCharId, Vector3 initialPosMs2, float radius)
    {
        ObjectId = objectId;
        OwnerCharId = ownerCharId;
        // a NaN radius fails both of Init's compares and would stay NaN; the port keeps the ball drawable
        Radius = !float.IsFinite(radius) ? MinRadius : Math.Clamp(radius, MinRadius, MaxRadius);
        // CreateActor (:171-172): globalPose.t = pos * 0.01; globalPose.t.z -= (radius / 100) * 0.5
        PositionMs2 = new Vector3(initialPosMs2.X, initialPosMs2.Y, initialPosMs2.Z - Radius * 0.5f);
        RestMs2 = PositionMs2;
    }

    /// <summary>CUGCBallObject::FUN_140ded6d0 (@0x140ded6d0, ugcballobject.cpp:135-142): wakeUp(0.4).</summary>
    public void WakeUp()
    {
        Awake = true;
        WakeTimer = WakeCounter;
    }

    /// <summary>
    /// CUGCBallObject::FUN_140dee050 (@0x140dee050, ugcballobject.cpp:271-287), the sync (sub 2): the owner's own packet is
    /// skipped; else the error to the packet's position is kept (m_vVel, :283) and the packet's velocities are set.
    /// The client adds the error to m_vVel and works it off only on the owner (vfunc_53, :238-243), whom the server never
    /// sends a sync (HomeActionHandler: Broadcast without the sender); the port keeps only the latest packet's error (two
    /// packets before a step do not double it) and works it off on the receiver (<see cref="Step"/>). A packet at rest with
    /// no error does not wake a sleeping ball, so the owner's syncs every 100 ms do not keep it awake.
    /// </summary>
    public bool ApplySync(long senderCharId, long myCharId, Vector3 posMs2, Vector3 linVel, Vector3 angVel)
    {
        if (OwnerCharId == senderCharId && senderCharId == myCharId) return false;
        var globalM = PositionMs2 * PhysScale;
        var packetM = posMs2 * PhysScale;
        CorrectionMeters = globalM - packetM;
        LinearVelocity = linVel;
        AngularVelocity = angVel;
        if (linVel.LengthSquared() > SleepLinearSq || angVel.LengthSquared() > SleepAngularSq
            || CorrectionMeters.LengthSquared() > CorrectionEpsilonSq)
            WakeUp();
        return true;
    }

    /// <summary>
    /// CUGCBallObject::FUN_140dee220 (@0x140dee220, ugcballobject.cpp:290-303), the hit (sub 3): only for the local player
    /// (the server sends it to the owner), addForceAtPos(force, NX_FORCE) for one step.
    /// STILL-OPEN: the client's force point mixes game units (the ball's position) with meters (the direction times
    /// radius / 100, :298); the port takes the point on the sphere opposite the direction.
    /// </summary>
    public bool ApplyHit(long targetCharId, long myCharId, Vector3 force, Vector3 dir, float impulseDt = 1f / 60f)
    {
        if (targetCharId != myCharId) return false;
        LinearVelocity += (force / Mass) * impulseDt;
        var arm = -dir * RadiusMeters;
        float inertia = 0.4f * Mass * RadiusMeters * RadiusMeters;
        if (inertia > 1e-6f)
        {
            var torque = Vector3.Cross(arm, force);
            AngularVelocity += (torque / inertia) * impulseDt;
        }
        WakeUp();
        return true;
    }

    /// <summary>The ball's box m_spBox posed at its position (Init :97-103, FUN_140ded420 :113): a CBoxCollision of
    /// (2r, 2r, 2r) with no rotation (CBoxCollision::vfunc_3 / vfunc_4, boxcollision.cpp:46-105).</summary>
    public HitBox Box() => HitBox.Pose(new Vector3(Radius * 2f), Vector3.Zero, PositionMs2, Vector3.Zero);

    /// <summary>
    /// CUGCBallObject::FUN_140ded420 (@0x140ded420, ugcballobject.cpp:107-132), one tag area of the world pass: the ball's
    /// box against <paramref name="area"/>; on a hit the force is the record's direction (SkillTargetRecord m_ptDir, the
    /// cast's rotation turned to a direction, stateskill.cpp:2533) with z + 0.75, times 1500, and the direction is the unit
    /// vector from the ball to <paramref name="playerPosMs2"/>; the HomeAction (7, 3) goes out. The function returns 1 either
    /// way (<see cref="Ms2.Ui.Hud.TombTagPass.RunMovers"/>).
    /// </summary>
    public bool TryKick(in SkillHitShape area, Vector3 tagDir, Vector3 playerPosMs2, out Vector3 force, out Vector3 dir)
    {
        force = dir = Vector3.Zero;
        if (!area.Intersects(Box())) return false;
        var delta = playerPosMs2 - PositionMs2;
        float len = delta.Length();
        if (len > 1e-6f) dir = delta / len;   // efd::Point3::UnitizeVector leaves a zero vector zero
        force = new Vector3(tagDir.X, tagDir.Y, tagDir.Z + KickLiftZ) * KickForceScale;
        return true;
    }

    /// <summary>
    /// One physics step and CUGCBallObject::vfunc_53 (@0x140dedc60, ugcballobject.cpp:231-268), in MS2 space: the sync error
    /// worked off (a tenth of what is left each step, so the whole error is moved), gravity, the floor contact, PhysX's
    /// sleep, and whether the owner sends its sync (more than 100 ms since the last one, asleep or not, :257).
    /// <paramref name="floorZMs2"/> is read only for an awake ball.
    /// </summary>
    public void Step(float dt, float gravityMs2, float? floorZMs2, uint nowMs, long myCharId, out bool sendSync,
        BallWallSweep wallAt = null)
    {
        sendSync = false;
        if (dt <= 0f) return;

        if (CorrectionMeters.LengthSquared() > CorrectionEpsilonSq)
        {
            PositionMs2 -= CorrectionMeters * (0.1f / PhysScale);
            CorrectionMeters *= 0.9f;
        }

        if (Awake)
        {
            float gM = gravityMs2 * PhysScale;
            LinearVelocity.Z += gM * dt;
            var probedAt = PositionMs2;   // where floorZMs2 was read
            var move = LinearVelocity * (dt / PhysScale);
            if (wallAt != null) move = StopAtWall(move, wallAt);
            PositionMs2 += move;

            if (floorZMs2.HasValue)
            {
                float minCenterZ = floorZMs2.Value + Radius;
                if (PositionMs2.Z < minCenterZ)
                {
                    PositionMs2.Z = minCenterZ;
                    RestMs2 = new Vector3(probedAt.X, probedAt.Y, minCenterZ);
                    if (LinearVelocity.Z < 0f)
                    {
                        // NX_BOUNCE_THRESHOLD (ms2.cpp:1077); the one step's gravity also never bounces
                        float impactSpeed = -LinearVelocity.Z;
                        float minBounce = MathF.Max(BounceThreshold, MathF.Abs(gM * dt) * 1.5f);
                        LinearVelocity.Z = impactSpeed > minBounce ? impactSpeed * EffectiveRestitution : 0f;
                    }
                    float drag = MathF.Max(0f, 1f - DynamicFriction * dt * 10f);
                    LinearVelocity.X *= drag;
                    LinearVelocity.Y *= drag;
                    if (RadiusMeters > 1e-4f)
                    {
                        AngularVelocity.X = -LinearVelocity.Y / RadiusMeters;
                        AngularVelocity.Y = LinearVelocity.X / RadiusMeters;
                    }
                }
            }

            float angSpeed = AngularVelocity.Length();
            if (angSpeed > 1e-5f)
            {
                var axis = AngularVelocity / angSpeed;
                var dq = Quaternion.CreateFromAxisAngle(axis, angSpeed * dt);
                Orientation = Quaternion.Normalize(dq * Orientation);
                float angDrag = MathF.Max(0f, 1f - DynamicFriction * dt * 2f);
                AngularVelocity *= angDrag;
            }

            // PhysX has no floor under the field and the server no bound, so a ball kicked off the field (25 m/s from one
            // kick, TryKick and ApplyHit) fell for good while its owner synced it ever lower; the port puts it back at rest
            // where it last touched the floor, and the owner's next sync (every 100 ms, asleep or not) moves it for everyone
            if (PositionMs2.Z < RestMs2.Z - FallResetDepth)
            {
                PositionMs2 = RestMs2;
                LinearVelocity = AngularVelocity = Vector3.Zero;
                CorrectionMeters = Vector3.Zero;
                Awake = false;
                WakeTimer = 0f;
                goto Sync;
            }

            // PhysX's sleep: the wake counter runs down only while both velocities are under the sleep values and starts
            // over when either is above, so a ball at the top of its flight does not stop in the air
            if (LinearVelocity.LengthSquared() < SleepLinearSq && AngularVelocity.LengthSquared() < SleepAngularSq)
            {
                WakeTimer -= dt;
                if (WakeTimer <= 0f)
                {
                    Awake = false;
                    WakeTimer = 0f;
                    LinearVelocity = AngularVelocity = Vector3.Zero;
                }
            }
            else WakeTimer = WakeCounter;
        }

        Sync:
        if (OwnerCharId == myCharId && nowMs - LastSendMs > SyncIntervalMs)
        {
            LastSendMs = nowMs;
            sendSync = true;
        }
    }

    /// <summary>
    /// The PhysX scene's static shapes beside the ball (the floor is <see cref="Step"/>'s ray): one sweep along the step's
    /// level move, the move plus the radius long; on a wall the ball stops a radius short of it and the velocity into the
    /// wall bounces back at the restitution the floor uses.
    /// </summary>
    Vector3 StopAtWall(Vector3 move, BallWallSweep wallAt)
    {
        var level = new Vector3(move.X, move.Y, 0f);
        float len = level.Length();
        if (len < 1e-3f) return move;
        var dir = level / len;
        if (!wallAt(PositionMs2, PositionMs2 + dir * (len + Radius), out var hit, out var normal)) return move;
        var nLevel = new Vector3(normal.X, normal.Y, 0f);
        float nLen = nLevel.Length();
        if (MathF.Abs(normal.Z) > WallNormalMaxZ || nLen < 1e-4f) return move;
        nLevel /= nLen;
        float into = Vector3.Dot(LinearVelocity, nLevel);
        if (into < 0f) LinearVelocity -= (1f + EffectiveRestitution) * into * nLevel;
        float free = MathF.Max(0f, Vector3.Dot(hit - PositionMs2, dir) - Radius);
        return new Vector3(dir.X * free, dir.Y * free, move.Z);
    }
}

/// <summary>A ray from <paramref name="fromMs2"/> to <paramref name="toMs2"/> (MS2 units) against the field's static
/// shapes: the nearest hit and its unit normal, both in MS2 space.</summary>
public delegate bool BallWallSweep(Vector3 fromMs2, Vector3 toMs2, out Vector3 hitMs2, out Vector3 normalMs2);

/// <summary>The home field's balls (the world's movers, m_738) with no per-frame allocation.</summary>
public sealed class UgcBallManager
{
    readonly List<UgcBallEntity> balls = new();
    readonly Dictionary<int, UgcBallEntity> byId = new();

    public event Action<UgcBallEntity> Added;
    public event Action<UgcBallEntity> Removed;

    public int Count => balls.Count;
    /// <summary>The balls in the order they were added (the pass walks m_738, worldservice_1.cpp:9379).</summary>
    public IReadOnlyList<UgcBallEntity> All => balls;
    public UgcBallEntity Find(int objectId) => byId.TryGetValue(objectId, out var b) ? b : null;

    public void Clear()
    {
        for (int i = balls.Count - 1; i >= 0; i--) Removed?.Invoke(balls[i]);
        balls.Clear();
        byId.Clear();
    }

    /// <summary>FUN_140dee4a0 (@0x140dee4a0, ugcballobject.cpp:317-360): HomeAction kind 7, sub 0 add, 1 remove, 2 sync,
    /// 3 hit.</summary>
    public bool Apply(UgcBallMessage message, long myCharId)
    {
        switch (message)
        {
            case UgcBallMessage.Add add:
            {
                if (byId.TryGetValue(add.ObjectId, out var existing))
                {
                    balls.Remove(existing);
                    byId.Remove(add.ObjectId);
                    Removed?.Invoke(existing);
                }
                var ball = new UgcBallEntity(add.ObjectId, add.OwnerId, new Vector3(add.X, add.Y, add.Z), add.Radius);
                balls.Add(ball);
                byId[add.ObjectId] = ball;
                Added?.Invoke(ball);
                return true;
            }
            case UgcBallMessage.Remove rem:
            {
                if (!byId.Remove(rem.ObjectId, out var ball)) return false;
                balls.Remove(ball);
                Removed?.Invoke(ball);
                return true;
            }
            case UgcBallMessage.Update upd:
            {
                if (!byId.TryGetValue(upd.ObjectId, out var ball)) return false;
                return ball.ApplySync(upd.SenderId, myCharId,
                    new Vector3(upd.Px, upd.Py, upd.Pz),
                    new Vector3(upd.Vx, upd.Vy, upd.Vz),
                    new Vector3(upd.Ax, upd.Ay, upd.Az));
            }
            case UgcBallMessage.Hit hit:
            {
                if (!byId.TryGetValue(hit.ObjectId, out var ball)) return false;
                return ball.ApplyHit(hit.TargetId, myCharId,
                    new Vector3(hit.Fx, hit.Fy, hit.Fz),
                    new Vector3(hit.Dx, hit.Dy, hit.Dz));
            }
            default:
                return false;
        }
    }

    /// <summary>WorldService::FUN_141bca630 (worldservice_1.cpp:856-864): a gravity change wakes every ball.</summary>
    public void WakeAll()
    {
        for (int i = 0; i < balls.Count; i++) balls[i].WakeUp();
    }

    /// <summary>One step of every ball; <paramref name="floorAt"/> and <paramref name="wallAt"/> are asked only for an
    /// awake ball.</summary>
    public void StepAll(float dt, float gravityMs2, Func<UgcBallEntity, float?> floorAt, uint nowMs, long myCharId,
        Action<UgcBallEntity> onOwnerSync, BallWallSweep wallAt = null)
    {
        for (int i = 0; i < balls.Count; i++)
        {
            var b = balls[i];
            float? floor = b.Awake && floorAt != null ? floorAt(b) : null;
            b.Step(dt, gravityMs2, floor, nowMs, myCharId, out bool sendSync, wallAt);
            if (sendSync) onOwnerSync?.Invoke(b);
        }
    }
}
