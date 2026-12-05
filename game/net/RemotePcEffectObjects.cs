using System.Collections.Generic;
using Ms2.Formats.World;

namespace Ms2Godot.Net;

/// <summary>
/// Another PC as the owner of the effect objects its effects make (<see cref="EffectObject"/>): its id set (PC::m_set1210),
/// the name its animation manager last asked for, its skill state, and the skill state's seek and turn over the set.
/// </summary>
public sealed partial class RemotePc : IEffectObjectOwner
{
    readonly HashSet<int> effectObjects = new();

    /// <inheritdoc/>
    public HashSet<int> EffectObjects => effectObjects;

    /// <inheritdoc/>
    public string AskedSequence { get; private set; }

    /// <inheritdoc/>
    public bool InSkillState(out float speed, out int moveType) => States.InSkillState(out speed, out moveType);

    /// <summary>The state machine's calls into the set: PC::FUN_141663be0 with the body's sequence (m_pSequence->GetName())
    /// and "loopstart", and PC::FUN_141663d00 with the record's rotation.</summary>
    void WireEffectObjects()
    {
        States.EffectObjectSeek = speed =>
        {
            if (effectObjects.Count == 0 || currentName == null) return;
            string name = Anims != null && Anims.Kf.TryGetValue(currentName, out var kf) && !string.IsNullOrEmpty(kf.Name) ? kf.Name : currentName;
            EffectObjectWorld.Shared.Seek(this, name, speed, "loopstart");
        };
        States.EffectObjectTurn = rotZ =>
        {
            if (effectObjects.Count != 0) EffectObjectWorld.Shared.Turn(this, EffectObjectWorld.Yaw(rotZ));
        };
    }
}
