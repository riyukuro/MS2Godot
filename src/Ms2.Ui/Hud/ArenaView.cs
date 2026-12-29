using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What the large button of the arena window does now.</summary>
public enum ArenaAct { None, Register, Unregister, Join }

/// <summary>What the window of the arenas for one player shows: the arenas to choose from, the chosen one, and what can be done there now.
/// An arena's number counts from 1.</summary>
public sealed class ArenaView : WindowView
{
    public const int Arenas = 3;
    public const string TitleKey = "$s_individual_pvp_title", RewardKey = "$s_regist_arena_reward_description",
        RegisterKey = "$s_regist_arena_btn", CancelKey = "$s_common_cancel", EnterKey = "$s_regist_arena_enter_btn", RegisterTipKey = "$s_regist_arena_tooltip";

    public Action Moved = static () => { };
    /// <summary>The seal of the arena the player waits for is put on it anew.</summary>
    public Action Sealed = static () => { };
    public Action<int> Pick = static _ => { };
    public Action<ArenaAct> Do = static _ => { };

    readonly string[] names = new string[Arenas], waits = new string[Arenas];
    readonly bool[] shut = new bool[Arenas];

    public bool Has(int arena) => names[arena - 1] != null;
    public string NameOf(int arena) => names[arena - 1] ?? "";
    /// <summary>How long a player waits there for a match, or why the arena is shut.</summary>
    public string WaitOf(int arena) => waits[arena - 1] ?? "";
    public bool IsShut(int arena) => shut[arena - 1];
    public int Chosen { get; private set; }
    public string Name { get; private set; } = "";
    /// <summary>What the arena is, with markup.</summary>
    public string Detail { get; private set; } = "";
    /// <summary>The file of its picture, empty for none.</summary>
    public string Banner { get; private set; } = "";
    readonly ItemInfoSlot[] rewards = new ItemInfoSlot[2];
    public IReadOnlyList<ItemInfoSlot> Rewards => rewards;
    public ArenaAct Act { get; private set; }
    /// <summary>The arena the player waits for, 0 for none.</summary>
    public int Signed { get; private set; }

    public static string LabelOf(ArenaAct act) => act switch { ArenaAct.Unregister => CancelKey, ArenaAct.Join => EnterKey, _ => RegisterKey };

    public void ShowName(int arena, string name, string wait) { (names[arena - 1], waits[arena - 1], shut[arena - 1]) = (name, wait, false); Moved(); }
    public void ShowWait(int arena, string wait) { if (waits[arena - 1] == wait || shut[arena - 1]) return; waits[arena - 1] = wait; Moved(); }
    public void Shut(int arena, string why) { if (!Has(arena)) return; (shut[arena - 1], waits[arena - 1]) = (true, why); Moved(); }
    public void ShowArena(int arena, string name, string detail, string banner, ItemInfoSlot first, ItemInfoSlot second)
    {
        (Chosen, Name, Detail, Banner, rewards[0], rewards[1]) = (arena, name, detail, banner, first, second);
        Moved();
    }
    public void ShowAct(ArenaAct act) { if (act == Act) return; Act = act; Moved(); }
    public void ShowSigned(int arena, bool anew)
    {
        if (arena != Signed) { Signed = arena; Moved(); }
        if (anew && arena != 0) Sealed();
    }
    /// <summary>The window closes: the items of the rewards are let go.</summary>
    public void Drop() => rewards[0] = rewards[1] = null;

    public void Choose(int arena) { if (Has(arena) && !IsShut(arena)) Pick(arena); }
    public void Press() { if (Act != ArenaAct.None) Do(Act); }
}
