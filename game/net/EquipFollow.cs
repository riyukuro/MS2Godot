using System;
using Godot;
using Ms2Godot.Movement;

namespace Ms2Godot.Net;

/// <summary>
/// CAnimationManager::PlayAnimation's tail (animationmanager.cpp:283-288) for a PC body, the own pc's and another pc's: after
/// the body's sequence, PC::vfunc_136 hands the asked name (the kf's own sequence name without the weapon prefix) and the
/// skill motion's weaponSequenceName (the skill state, PC::FUN_141658d20; "" outside it) to the worn kfm models
/// (<see cref="EquipApplier.FollowKfms"/>). One instance per body; it keeps the name test it hands the resolver so a play
/// allocates nothing.
/// </summary>
public sealed class EquipFollow
{
    ActionAnims anims;
    Func<string, bool> bodyHas;

    /// <summary>The animation manager's m_78, the name the last follow asked for, which the PC's effect objects play
    /// (CEffectObject::vfunc_53).</summary>
    public string Asked { get; private set; }

    /// <summary>The asked name of <paramref name="key"/> for a body whose own sequence test is <paramref name="has"/>: the kf's
    /// own name, without the weapon prefix when the body has the bare sequence.</summary>
    public static string AskedName(ActionAnims anims, string key, string prefix, Func<string, bool> has)
    {
        string played = anims.Kf.TryGetValue(key, out var kf) && !string.IsNullOrEmpty(kf.Name) ? kf.Name : key;
        return Ms2.Ui.SequenceResolve.Request(played, prefix, has);
    }

    /// <summary>Follows <paramref name="key"/> on the models worn on <paramref name="body"/>'s model at
    /// <paramref name="speed"/>. Nothing without a body or its sequences.</summary>
    public void Follow(AnimationPlayer body, ActionAnims bodyAnims, string key, float speed, string weaponSequence, string prefix)
    {
        if (body == null || bodyAnims == null) return;
        if (!ReferenceEquals(anims, bodyAnims)) { anims = bodyAnims; bodyHas = n => bodyAnims.Sequence(n, false) != null; }
        Asked = AskedName(bodyAnims, key, prefix, bodyHas);
        EquipApplier.FollowKfms(body.GetParent(), weaponSequence, prefix, Asked, speed);
    }
}
