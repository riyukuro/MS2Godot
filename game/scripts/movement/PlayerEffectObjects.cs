using System.Collections.Generic;
using Ms2.Formats.World;

namespace Ms2Godot;

/// <summary>
/// The own PC as the owner of the effect objects its effects make (<see cref="EffectObject"/>): its id set (PC::m_set1210),
/// the name its animation manager last asked for, and its skill state.
/// </summary>
public partial class Player : IEffectObjectOwner
{
    readonly HashSet<int> effectObjects = new();

    /// <inheritdoc/>
    public HashSet<int> EffectObjects => effectObjects;

    /// <inheritdoc/>
    public string AskedSequence { get; private set; }

    /// <summary>State 0x10 is the own cast's sequence (<see cref="ClientStateId"/>); its speed and the skill motion's
    /// moveType.</summary>
    public bool InSkillState(out float speed, out int moveType)
    {
        bool on = skillSequence != null;
        speed = on ? skillSpeed : 1f;
        moveType = on ? skillMotion.Move.SkillMoveType : 0;
        return on;
    }

    /// <summary>PC::FUN_141663be0 with the cast's own sequence (m_pSequence->GetName(), the kf's name) at
    /// <paramref name="speed"/> and "loopstart": the next round's seek (stateskill.cpp:938-939, :1606).</summary>
    public void SeekEffectObjects(float speed)
    {
        if (effectObjects.Count == 0 || skillSequence == null) return;
        string name = Anims != null && Anims.Kf.TryGetValue(skillSequence, out var kf) && !string.IsNullOrEmpty(kf.Name) ? kf.Name : skillSequence;
        EffectObjectWorld.Shared.Seek(this, name, speed, "loopstart");
    }
}
