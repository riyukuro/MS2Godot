using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>Port extension, not in the client: a round button that holds a skill set (<see cref="TouchSets"/>). The finger holds the set's
/// key action among the other keys of the controls (<see cref="touchKeys"/>), so whatever lets those go lets the set go too.</summary>
public partial class HudScene
{
    readonly TouchSets touchSets = new() { Changed = static (i, slot) => Settings.SaveTouchSetPlace(i, slot + 1) };
    object touchSetsFed;            // the character's sets last given to them
    int touchSetsShown = -1;        // the version the buttons show

    void ReadTouchSets() { for (int i = 0; i < TouchSets.Count; i++) touchSets.Read(i, Settings.TouchSetPlace(i) - 1); }

    void FollowTouchSets()
    {
        var now = CompactOn ? compactFed : null;
        if ((object)now == touchSetsFed) return;
        touchSetsFed = now;
        touchSets.Follow(now);
    }

    /// <summary>What the buttons show of the sets; true when it is other. The picture is the set's first skill that the character can use.</summary>
    bool ShowTouchSets(SlotWorld w)
    {
        bool changed = touchSetsShown != touchSets.Version;
        touchSetsShown = touchSets.Version;
        for (int i = 0; i < touchSlots.Length; i++)
        {
            var t = touchSlots[i];
            var set = touchSets.On(i);
            uint first = 0;
            for (int s = 0; set != null && first == 0 && s < set.Skills.Count; s++) if (w.Jobs?.IsLearned((uint)set.Skills[s]) == true) first = (uint)set.Skills[s];
            changed |= t.SetSkill != first;
            if (t.SetSkill != first || first != 0 && !IsInstanceValid(t.SetIcon))
                t.SetIcon = first == 0 ? null : touchView.IconOf(w.Tables.GetSkillData(first)?.Icon, false, out t.SetIconOff);
            (t.Set, t.SetName, t.SetSkill) = (touchSets.ActionOf(i), set?.Name, first);
        }
        // the chain gives its button to a set that was put on it
        int chain = System.Math.Min(touchChainPlace, touchLayout.PagePlaces - 1);
        touchReader.ChainPlace = chain >= 0 && touchSlots[chain].Set != 0 ? -1 : chain;
        return changed;
    }

    /// <summary>The set that a slot's round button holds, for the windows that show the buttons; null where the controls are off.</summary>
    SkillMacroTab ShownTouchSet(int slot)
    {
        if (!touchOn) return null;
        FollowTouchSets();
        return touchSets.On(slot);
    }

    /// <summary>A number for the set that is no skill's and, below 0, no item's.</summary>
    long TouchSetId(int slot) => ShownTouchSet(slot) is { } set ? -(1L << 40) - set.KeyAction : 0;

    /// <summary>The picture of what a finger finds on a slot's button.</summary>
    string QuickLook(int slot)
    {
        if (ShownTouchSet(slot) is not { } set) return playerInfo?.SlotIconName(slot);
        var w = RefreshSlotWorld();
        foreach (int s in set.Skills) if (w.Jobs?.IsLearned((uint)s) == true) return w.Tables.GetSkillData((uint)s)?.Icon;
        return null;
    }

    /// <summary>Takes away what the button shows: the set, or without one what the slot has.</summary>
    void EmptyTouchSlot(int slot)
    {
        if (ShownTouchSet(slot) is { } set) touchSets.Clear(set.KeyAction);
        else playerInfo?.RemoveSlot(slot);
    }
}
