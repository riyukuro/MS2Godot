using System.Numerics;
using Ms2.Net.Replay;

namespace Ms2.Ui.Skills;

/// <summary>
/// Another PC's StateGlide row and move (<see cref="IRemoteGlide"/>) on <see cref="GlideMotion"/>, the move the own glide
/// runs: the glide rows (<paramref name="findGlide"/>, SkillDataTable::GetGlideData), the skill level rows
/// (<paramref name="hasSkillLevel"/>, GetSkillLevelData) and the field's bounds top (<paramref name="boundsMaxZ"/>, the
/// height limit's FUN_1417ca000).
/// </summary>
public sealed class RemoteGlide(System.Func<int, GlideData> findGlide, System.Func<int, int, bool> hasSkillLevel,
    System.Func<float> boundsMaxZ) : IRemoteGlide
{
    readonly GlideMotion motion = new();

    /// <summary>The move (tests).</summary>
    public GlideMotion Motion => motion;

    public bool Load(int skill, int level, int glideId)
    {
        motion.Row = null;
        // StateMoveSkill::vfunc_38 (statemanager.cpp:770-779), then GetGlideData(m_n20) (stateglide.cpp:290-301)
        if (!hasSkillLevel(skill, level)) return false;
        motion.Row = findGlide(glideId);
        return motion.Row != null;
    }

    public int RowId => motion.Row?.Id ?? 0;
    public string EffectIdle => motion.Row?.EffectIdle ?? "";
    public string EffectRun => motion.Row?.EffectRun ?? "";
    public string AniIdle => motion.Row?.AniIdle ?? "";
    public string AniRun => motion.Row?.AniRun ?? "";
    public int NameTagOffset => motion.Row?.NameTagOffset ?? 0;
    public bool OnGroundDisable => motion.Row?.OnGroundDisable ?? false;
    public float HorizontalVelocity => motion.Row?.HorizontalVelocity ?? 0f;

    public void Start(int standCell, bool fromGlide, float z)
    {
        // FUN_1408a15b0(FUN_1408a0400(m_unk_af4)): the cell's height, as the own glide's GlideStartZ; unset leaves it NaN
        float startZ = standCell == 0x7fffffff ? float.NaN : CubeCell.Unpack(standCell).Z * CubeCell.Size;
        motion.Start(motion.Row, startZ, fromGlide, z, boundsMaxZ());
    }

    public Vector3 Step(float dt, Vector3 dir, float z, out Vector3 velocity)
    {
        if (motion.Row == null) { velocity = Vector3.Zero; return Vector3.Zero; }
        return motion.Step(dt, dir, z, boundsMaxZ(), out velocity, out _);
    }

    public void Clear() => motion.Row = null;
}
