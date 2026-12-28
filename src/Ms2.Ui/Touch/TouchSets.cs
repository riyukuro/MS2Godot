using System;
using System.Collections.Generic;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Touch;

/// <summary>
/// Port extension, not in the client: which quick slot's round button holds a skill set (<see cref="Skills.CompactCast"/>) in place
/// of the slot's own skill. A set is cast while its key action is held (0xaae61..0xaae63), and the button holds that action as a key
/// would. The places belong to the device; the quick slot under a set keeps what it has, and shows it again for a character with no
/// set of that action.
/// </summary>
public sealed class TouchSets
{
    public const int Count = SkillCompactControlController.MaxTabs;
    const long First = SkillCompactControlController.FirstTabKeyAction;

    readonly int[] places = { -1, -1, -1 };
    readonly SkillMacroTab[] sets = new SkillMacroTab[Count];

    /// <summary>A place changed by <see cref="Put"/> or <see cref="Clear"/>: which one, and the slot or -1.</summary>
    public Action<int, int> Changed = static (_, _) => { };
    /// <summary>Goes up with every change of the places or the sets.</summary>
    public int Version { get; private set; }

    static int IndexOf(long action) => action is >= First and < First + Count ? (int)(action - First) : -1;
    static long ActionAt(int index) => First + index;

    /// <summary>What <see cref="TouchKeys"/> holds for a set's action: no key of the client's has a number below 0.</summary>
    public static int KeyOf(long action) => IndexOf(action) is >= 0 and var i ? -1 - i : 0;

    /// <summary>The slot whose button the action has, whether a set has the action now or not; -1 for none.</summary>
    public int PlaceOf(long action) => IndexOf(action) is >= 0 and var i ? places[i] : -1;

    /// <summary>The action of the set on a slot's button, 0 for none.</summary>
    public long ActionOf(int slot)
    {
        if (slot >= 0)
            for (int i = 0; i < Count; i++) if (places[i] == slot && sets[i] != null) return ActionAt(i);
        return 0;
    }

    /// <summary>The set on a slot's button, null for none.</summary>
    public SkillMacroTab On(int slot) => ActionOf(slot) is not 0 and var a ? sets[IndexOf(a)] : null;

    /// <summary>The place kept on the device, as it is read.</summary>
    public void Read(int index, int slot)
    {
        if (slot < 0 || slot >= TouchLayout.Slots) slot = -1;
        if (places[index] == slot) return;
        places[index] = slot;
        Version++;
    }

    /// <summary>The character's sets now: the first one of an action is the one that its key casts.</summary>
    public void Follow(IReadOnlyList<SkillMacroTab> tabs)
    {
        Array.Clear(sets);
        for (int i = 0; tabs != null && i < tabs.Count; i++)
            if (IndexOf(tabs[i].KeyAction) is >= 0 and var at && sets[at] == null) sets[at] = tabs[i];
        Version++;
    }

    /// <summary>The set of the action goes on a slot's button. One button holds one set.</summary>
    public void Put(long action, int slot)
    {
        if (IndexOf(action) is not (>= 0 and var at) || slot < 0 || slot >= TouchLayout.Slots) return;
        for (int i = 0; i < Count; i++) if (i != at && places[i] == slot) Set(i, -1);
        Set(at, slot);
    }

    public void Clear(long action) { if (IndexOf(action) is >= 0 and var i) Set(i, -1); }

    /// <summary>The slot got a skill or an item from the player: its button shows that and not the set any more.</summary>
    public void Uncover(int slot) => Clear(ActionOf(slot));

    void Set(int index, int slot)
    {
        if (places[index] == slot) return;
        places[index] = slot;
        Version++;
        Changed(index, slot);
    }
}
