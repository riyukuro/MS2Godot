using System;

namespace Ms2.Ui;

/// <summary>
/// How a state's PlayAnimation(name, speed, bForce, false) picks and plays a sequence (PCBase::PlayAnimation @0x14166dd20,
/// pcbase.cpp:1521, hands it to CAnimationManager::PlayAnimation, animationmanager.cpp:238-293; ResolveAnimationName :209 has the
/// same lookup).
/// </summary>
public static class SequenceResolve
{
    /// <summary>
    /// The sequence played for <paramref name="name"/>: none when the actor's kfm lacks the bare name; else, with the actor's
    /// prefix (PC::vfunc_60 @0x141658a30, pc.cpp:1737-1749: the weapon action's m_strPrefix while weapons are out, else the
    /// equipment's SetName, else none), prefix + name when the actor has it, else the bare name. <paramref name="has"/> is the
    /// actor's lookup.
    /// </summary>
    public static string Resolve(string name, string prefix, Func<string, bool> has)
    {
        if (string.IsNullOrEmpty(name) || has == null || !has(name)) return null;
        if (!string.IsNullOrEmpty(prefix) && has(prefix + name)) return prefix + name;
        return name;
    }

    /// <summary>PC::vfunc_60 (@0x141658a30, pc.cpp:1737-1749): the weapon action's prefix while the weapons are held and the
    /// weapon has an action (m_nD80 and m_spWeaponActionD70), else the equipment's set name (CEquipment::GetSetName,
    /// equipment.cpp:2074). The own player and every other player ask the same.</summary>
    public static string PcPrefix(bool weaponsHeld, bool hasAction, string weaponPrefix, string setName) =>
        weaponsHeld && hasAction ? weaponPrefix ?? "" : setName ?? "";

    /// <summary>
    /// The name the fall states ask for (StateFall::vfunc_4 @0x1417c6ef0, statefall.cpp:93-130; StateFallDamage::vfunc_4
    /// @0x1417c7c90, statefalldamage.cpp:51-70): with a set name (CEquipment::GetSetName) and an actor that has set name + the
    /// action's name, that name, else the action's name. <see cref="Resolve"/> then puts the actor's prefix (the weapon
    /// prefix, or the set name again when the weapons are not held) on it. No other state reads the set name by itself.
    /// </summary>
    public static string Asked(string name, string setName, Func<string, bool> has)
    {
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(setName) || has == null) return name;
        return has(setName + name) ? setName + name : name;
    }

    /// <summary>
    /// The name the state asked for, from the sequence <see cref="Resolve"/> played (<paramref name="played"/>): the bare name
    /// when the played one is <paramref name="prefix"/> + a name the actor also has, else the played one. CAnimationManager::
    /// PlayAnimation (animationmanager.cpp:283-288) hands the equipment the asked name (kName), not the resolved one.
    /// </summary>
    public static string Request(string played, string prefix, Func<string, bool> has)
    {
        if (string.IsNullOrEmpty(played) || string.IsNullOrEmpty(prefix) || played.Length <= prefix.Length
            || !played.StartsWith(prefix, StringComparison.Ordinal) || has == null) return played;
        string bare = played[prefix.Length..];
        return has(bare) ? bare : played;
    }

    /// <summary>
    /// The sequence a worn kfm model plays when its wearer's body plays <paramref name="name"/> (CKfmModel::
    /// PlayAnimationWithFallback @0x141440380, kfmmodel.cpp:852-880): <paramref name="weaponSequence"/> (PC::FUN_141658d20,
    /// pc.cpp:1779-1797: the skill motion's weaponSequenceName while the PC is in the skill state, else ""), else
    /// <paramref name="prefix"/> + <paramref name="name"/> (the body's PC::vfunc_60 prefix), else <paramref name="name"/>,
    /// else "Idle_A"; null when the model has none of them (it keeps what it plays). <paramref name="has"/> is the model's
    /// exact, case-sensitive lookup of its sequence names (GetAnimationIdFromName, AnimationService.inl:229-240).
    /// </summary>
    public static string Follow(string weaponSequence, string prefix, string name, Func<string, bool> has)
    {
        if (has == null) return null;
        if (!string.IsNullOrEmpty(weaponSequence) && has(weaponSequence)) return weaponSequence;
        name ??= "";
        string withPrefix = string.IsNullOrEmpty(prefix) ? name : prefix + name;
        if (withPrefix.Length > 0 && has(withPrefix)) return withPrefix;
        if (name.Length > 0 && has(name)) return name;
        return has(IdleSequence) ? IdleSequence : null;
    }

    /// <summary>The sequence a kfm model falls back to and plays once loaded (CKfmModel::vfunc_6, kfmmodel.cpp:403-408).</summary>
    public const string IdleSequence = "Idle_A";

    /// <summary>The sequence plays with its kf's own cycle, not a caller's flag: 0 loops, 1 goes back and forth, 2 stops at its
    /// end. True: it keeps playing until the state plays another (cycles 0 and 1).</summary>
    public static bool Holds(int kfCycle) => kfCycle != 2;
}
