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

    /// <summary>The sequence plays with its kf's own cycle, not a caller's flag: 0 loops, 1 goes back and forth, 2 stops at its
    /// end. True: it keeps playing until the state plays another (cycles 0 and 1).</summary>
    public static bool Holds(int kfCycle) => kfCycle != 2;
}
