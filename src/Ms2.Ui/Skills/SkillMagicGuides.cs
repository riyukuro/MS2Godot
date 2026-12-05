using System.Numerics;
using Ms2.Net.Packets;

namespace Ms2.Ui.Skills;

/// <summary>
/// CSkillMagicControlGuide (class 0x06200081, cubecraft_1.cpp:1278-1460), the point a magic control skill's magics follow, made
/// only by the server's guide create of type 2 (CSceneStateGame::OnGuideObject, scenestategame.cpp:12286-12313). In the game's
/// axes (x, y ground, z up).
/// </summary>
public sealed class SkillMagicGuide
{
    /// <summary>The packet's guide id and owner (character id).</summary>
    public int GuideId;
    public long OwnerUid;
    /// <summary>The packet's magic block: the tag id (FUN_1410a67f0, m_spInfo->m_n18: the registry key and the cast id the magics
    /// look the guide up by), skill, level, source level and index, and the (tag sub, hit index) records.</summary>
    public GuideMagic Magic;
    /// <summary>m_bLocal / m_bControl: the guide of the local player, which it steers.</summary>
    public bool Local;
    /// <summary>m_kAim, the create's position: the point the range is measured from (GetOriginPosition).</summary>
    public Vector3 Origin;
    /// <summary>The guide's point (vfunc_18) and its unit forward on the ground (GetForwardDirection).</summary>
    public Vector3 Position, Forward;
    /// <summary>m_fDc8 / m_fDcc, the row's magicControl moveSpeed and maxDistance (FUN_1410a5ea0, cubecraft_1.cpp:1320-1321).</summary>
    public float Speed, MaxDistance;
    /// <summary>m_bReleased (ReleaseGuide): it no longer moves (GetMoveSpeed 0, vfunc_125 returns).</summary>
    public bool Released;
    /// <summary>The input direction the last step took (the record's move, GameObject m_pos98): x, y camera-relative.</summary>
    public Vector3 MoveInput;

    public long TagId => Magic?.TagId ?? 0;

    /// <summary>GetMoveSpeed (@0x1410a6790): 0 once released.</summary>
    public float MoveSpeed => Released ? 0f : Speed;

    /// <summary>
    /// CSkillMagicControlGuide::vfunc_125 (@0x1410a64d0) and StateSkillMagicControl (state 0x41, stateskillmagiccontrol.cpp):
    /// nothing with maxDistance 0 or once released; else, for the local guide, vfunc_3 steps the unit world direction
    /// <paramref name="worldDir"/> (CalcMoveDirectionNoYaw of the move input) times GetMoveSpeed times <paramref name="dt"/>
    /// seconds and goes back to the old point when the planar distance from the origin reaches maxDistance or the height
    /// differs from the origin's; vfunc_8 faces the move direction. <paramref name="moveInput"/> is the camera-relative input
    /// the guide's record carries. Returns whether the point moved.
    /// STILL-OPEN: the step is the guide controller's (vfunc_68 sweeps it through the physics scene); the port moves it on the
    /// origin's plane with no wall sweep.
    /// </summary>
    public bool Step(Vector3 worldDir, Vector3 moveInput, float dt)
    {
        if (MaxDistance == 0f || Released || !Local) return false;
        MoveInput = moveInput;
        if (worldDir == Vector3.Zero) return false;
        var dir = Vector3.Normalize(new Vector3(worldDir.X, worldDir.Y, 0f));
        Forward = dir;
        var old = Position;
        var next = old + dir * (MoveSpeed * dt);
        next.Z = old.Z;
        Position = next;
        float dx = Origin.X - next.X, dy = Origin.Y - next.Y;
        if (MathF.Sqrt(dx * dx + dy * dy) >= MaxDistance || Origin.Z != next.Z) Position = old;
        return Position != old;
    }
}

/// <summary>
/// The skill magic guides of the field: WorldService's ref objects keyed by the tag id (AddRefObject / FindRefObject,
/// worldservice_1.cpp:4471-4495) and each pc's guide slot 2 (PC::SetGuide / GetSkillMagicControlGuide).
/// </summary>
public sealed class SkillMagicGuides
{
    readonly List<SkillMagicGuide> live = new();

    public int Count => live.Count;
    public SkillMagicGuide this[int index] => live[index];

    /// <summary>
    /// The create (mode 0, type 2) of guide <paramref name="guideId"/> owned by <paramref name="ownerUid"/> at
    /// <paramref name="position"/> facing <paramref name="direction"/>: FUN_1410a5ea0 takes the row's moveSpeed and maxDistance of
    /// <paramref name="skill"/> (none when the table has no row) and the position as the origin; vfunc_127 releases the owner's
    /// current guide and puts this one in its slot. A second create with the same id replaces the first (WorldService keeps
    /// one object per id). Returns the guide and, through <paramref name="released"/>, the guide it released (null for none).
    /// </summary>
    public SkillMagicGuide Create(int guideId, long ownerUid, bool local, Vector3 position, Vector3 direction, GuideMagic magic,
        SkillData skill, out SkillMagicGuide released)
    {
        for (int i = live.Count - 1; i >= 0; i--)
            if (live[i].GuideId == guideId) live.RemoveAt(i);
        released = Current(ownerUid);
        if (released != null) released.Released = true;
        var flat = new Vector3(direction.X, direction.Y, 0f);
        var g = new SkillMagicGuide
        {
            GuideId = guideId, OwnerUid = ownerUid, Magic = magic, Local = local,
            Origin = position, Position = position,
            Forward = flat.LengthSquared() > 1e-12f ? Vector3.Normalize(flat) : Vector3.UnitY,
            Speed = skill?.MagicControlMoveSpeed ?? 0f, MaxDistance = skill?.MagicControlMaxDistance ?? 0f,
        };
        live.Add(g);
        return g;
    }

    /// <summary>The owner's guide slot 2: its newest guide not released (ReleaseGuide clears the slot).</summary>
    public SkillMagicGuide Current(long ownerUid)
    {
        for (int i = live.Count - 1; i >= 0; i--)
            if (live[i].OwnerUid == ownerUid && !live[i].Released) return live[i];
        return null;
    }

    /// <summary>The local player's guide in its slot (the one it steers), null for none.</summary>
    public SkillMagicGuide OwnCurrent()
    {
        for (int i = live.Count - 1; i >= 0; i--)
            if (live[i].Local && !live[i].Released) return live[i];
        return null;
    }

    /// <summary>FindRefObject(<paramref name="tagId"/>): the guide registered for the tag, released or not. No allocation.</summary>
    public bool Find(long tagId, out Vector3 position, out Vector3 forward)
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var g = live[i];
            if (g.TagId != tagId || tagId == 0) continue;
            position = g.Position;
            forward = g.Forward;
            return true;
        }
        position = forward = default;
        return false;
    }

    /// <summary>The guide with id <paramref name="guideId"/> owned by <paramref name="ownerUid"/>, null for none.</summary>
    public SkillMagicGuide Get(int guideId, long ownerUid)
    {
        foreach (var g in live)
            if (g.GuideId == guideId && g.OwnerUid == ownerUid) return g;
        return null;
    }

    /// <summary>The guide with id <paramref name="guideId"/>, null for none (the sync, mode 2, names only the id).</summary>
    public SkillMagicGuide Get(int guideId)
    {
        foreach (var g in live)
            if (g.GuideId == guideId) return g;
        return null;
    }

    /// <summary>
    /// The remove (mode 1, vfunc_128 @0x1410a63d0): ReleaseGuide when it is the owner's current guide (by tag id), then
    /// RemoveRefObject; the caller then drops the tag's caster models (CMagicService::RemoveCasterModels(tag, 1, 1)).
    /// Returns the guide removed, null for none.
    /// </summary>
    public SkillMagicGuide Remove(int guideId, long ownerUid)
    {
        var g = Get(guideId, ownerUid);
        if (g == null) return null;
        g.Released = true;
        live.Remove(g);
        return g;
    }

    /// <summary>The release (mode 3, :12346-12357): ReleaseGuide of the owner's guide with that id. Returns it, null for none.</summary>
    public SkillMagicGuide Release(int guideId, long ownerUid)
    {
        var g = Get(guideId, ownerUid);
        if (g == null || g.Released) return null;
        g.Released = true;
        return g;
    }

    /// <summary>StateSkill::vfunc_5 (stateskill.cpp:556-561): the end of the local player's magic control cast releases its
    /// current guide when that guide's tag id is the cast id <paramref name="castId"/>. Returns it, null for none.</summary>
    public SkillMagicGuide ReleaseCast(long castId)
    {
        var g = OwnCurrent();
        if (g == null || g.TagId != castId) return null;
        g.Released = true;
        return g;
    }

    /// <summary>StateSkill::vfunc_5 (stateskill.cpp:556-561), run on every exit of a skill state with a record: a skill with
    /// magicControl enable != 0 releases the own current guide whose tag id is its cast id (<see cref="ReleaseCast(long)"/>).
    /// No check of the state that follows: the exit releases even when the next motion goes on. Returns it, null for none.</summary>
    public SkillMagicGuide ReleaseCast(SkillData skill, long castId) => skill is { MagicControlEnable: not 0 } ? ReleaseCast(castId) : null;

    /// <summary>The field's end: the world's objects go with it.</summary>
    public void Clear() => live.Clear();
}
