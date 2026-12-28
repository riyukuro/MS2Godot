namespace Ms2.Ui.Hud;

/// <summary>A skill of the job in the list of a set.</summary>
public readonly record struct SetSkill(uint Id, string Name, string Icon, bool Learnt, bool On);

/// <summary>The named sets of skills, one key for each: what the sets are called and which skills are in the open one.</summary>
public sealed class SkillSetView : WindowView
{
    public const int Most = SkillCompactControlController.MaxTabs;
    const string Key = "$s_compact_control_";
    public const string TitleLabel = Key + "title", KeyLabel = Key + "setting_hot_key", HelpLabel = Key + "tooltip", KeyHint = Key + "hotkey_tooltip", ResetLabel = Key + "hotkey_reset", AllLabel = Key + "hotkey_select_all",
        RenameLabel = "$s_ms2godot_skillset_rename", RemoveLabel = "$s_ms2godot_skillset_remove", AddLabel = "$s_ms2godot_skillset_add",
        TouchLabel = "$s_ms2godot_skillset_touch", TouchPlaceLabel = "$s_ms2godot_skillset_touch_place", TouchHelpLabel = "$s_ms2godot_skillset_touch_help";

    /// <summary>What the window shows is other; true with other skills in the list.</summary>
    public Action<bool> Moved = static _ => { };

    readonly List<string> tabs = new();
    readonly List<SetSkill> skills = new();
    public IReadOnlyList<string> Tabs => tabs;
    public IReadOnlyList<SetSkill> Skills => skills;
    public string Current { get; private set; } = "";
    public int CurrentIndex => IndexOf(Current);
    int IndexOf(string name) => tabs.FindIndex(t => string.Equals(t, name, StringComparison.OrdinalIgnoreCase));
    /// <summary>The key of the open set; empty for none.</summary>
    public string KeyName { get; private set; } = "";
    public bool KeyMiddle { get; private set; }
    /// <summary>The next key that is pressed becomes the open set's.</summary>
    public bool Asking { get; private set; }
    /// <summary>The touch controls can hold a set; the quick slot whose round button holds the open one, -1 for none.</summary>
    public bool HasTouch { get; private set; }
    public int TouchPlace { get; private set; } = -1;
    public Action<int> PutOnTouch = static _ => { };
    public void SetTouch(bool has, int place)
    {
        if ((HasTouch, TouchPlace) == (has, place)) return;
        (HasTouch, TouchPlace) = (has, place);
        Moved(false);
    }
    public bool CanAdd => tabs.Count is > 0 and < Most;
    /// <summary>The first set stays.</summary>
    public static bool CanRemove(int tab) => tab > 0;

    /// <summary>The tooltip of a skill.</summary>
    public Func<uint, IDictionary<string, object>> TipOfSkill = static _ => null;

    public void SetTabs(IEnumerable<string> names)
    {
        tabs.Clear();
        tabs.AddRange(names);
        Moved(false);
    }
    public void Select(string name)
    {
        if (Current == name) return;
        Current = name;
        Moved(false);
    }
    public void SetSkills(IEnumerable<SetSkill> all)
    {
        skills.Clear();
        skills.AddRange(all);
        Moved(true);
    }
    /// <param name="middle">The name stands halfway down the field; a gamepad's button stands at the top.</param>
    public void SetKey(string name, bool middle)
    {
        (KeyName, KeyMiddle) = (name ?? "", middle);
        LeaveKey();
        Moved(false);
    }

    // ---- what is reported

    public void PickTab(int tab) { if ((uint)tab < (uint)tabs.Count && tab != CurrentIndex) Tell("onChangeTab", tabs[tab]); }
    public void Tick(int index)
    {
        if ((uint)index >= (uint)skills.Count || !skills[index].Learnt) return;
        var s = skills[index] = skills[index] with { On = !skills[index].On };
        Tell("onClickCompactControlCheckbox", (double)s.Id, s.On);
        Moved(false);
    }
    public void Add() { if (CanAdd) Tell("onAddTab"); }
    public void Rename(int tab) { if ((uint)tab < (uint)tabs.Count) Tell("onRenameTab", tabs[tab]); }
    /// <summary>The set goes at once, and the one before it opens when it was the open one.</summary>
    public void Remove(int tab)
    {
        if ((uint)tab >= (uint)tabs.Count || !CanRemove(tab)) return;
        string name = tabs[tab];
        bool open = tab == CurrentIndex;
        tabs.RemoveAt(tab);
        Tell("onRemoveTab", name);
        if (open) Tell("onChangeTab", tabs[tab - 1]);
        Moved(false);
    }
    public void AskKey()
    {
        if (Asking) return;
        Asking = true;
        Tell("onHotKeyFocusIn");
        Moved(false);
    }
    /// <summary>The key field lets go, with a new key or without one.</summary>
    public void LeaveKey()
    {
        if (!Asking) return;
        Asking = false;
        Tell("onHotKeyFocusOut");
        Moved(false);
    }
    public void All() => Tell("onSelectAll");
    /// <summary>
    /// The set's skills and key go. The original goes on waiting for a key after it without showing that (onResetHotKey sets
    /// m_cur's tab), so the next key pressed, even one to walk, was taken: here the reset ends the wait.
    /// </summary>
    public void Reset()
    {
        Asking = false;
        Tell("onResetHotKey");
        Tell("onHotKeyFocusOut");
        Moved(false);
    }
}
