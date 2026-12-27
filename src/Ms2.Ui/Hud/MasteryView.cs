using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What of the masteries changed for the window that shows them.</summary>
[Flags]
public enum MasteryChange { None = 0, Tabs = 1, Path = 2, Rows = 4, Picked = 8, Page = 16, Filter = 32 }

/// <summary>What the page of a chosen row looks like: a find with its places, an animal or a plant, a recipe, a rune's recipe, or the
/// furniture of a kind.</summary>
public enum MasteryPageKind { Find, Breed, Craft, Rune, Furniture }

/// <summary>A row of the list. The names and states have the client's markup; <see cref="Level"/> is a furniture kind's, else 0.</summary>
public sealed record MasteryRow(int Id, string Name, string State, bool Active, string Icon, int Rank, int Level);
/// <summary>What a recipe takes, with how much of it there is and is needed.</summary>
public sealed record MasteryNeed(ItemInfoSlot Item, string Count, bool Enough = true);
public sealed record MasteryThing(int Id, string Icon, bool Locked);

public sealed class MasteryPage
{
    public MasteryPageKind Kind { get; init; }
    public int Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>What it adds to the mastery, or the gear a rune is for.</summary>
    public string Gain { get; init; } = "";
    public string About { get; init; } = "";
    /// <summary>The maps it is found on, as links.</summary>
    public string Places { get; init; } = "";
    public string Icon { get; init; } = "";
    public int Rank { get; init; }
    public long Meso { get; init; }
    public bool CanCraft { get; init; }
    /// <summary>The rune is for a weapon the character's job does not hold.</summary>
    public bool OtherJob { get; init; }
    public IReadOnlyList<ItemInfoSlot> Results { get; init; } = [];
    public IReadOnlyList<MasteryNeed> Needs { get; init; } = [];
    public IReadOnlyList<MasteryThing> Things { get; init; } = [];
}

/// <summary>The masteries as their window holds them: the tab and the mastery that are open, its levels with their rewards, the list and
/// the chosen row's page, and what a press reports.</summary>
public sealed class MasteryView : WindowView
{
    public const int Tabs = 4, RuneTab = 3, Weapons = 3, Slots = 9, FewSlots = 6, Grades = 3;

    public Action<MasteryChange> Moved = static _ => { };
    public Func<int, bool> Claiming = static _ => false;
    /// <summary>The tooltips of an item of the furniture page.</summary>
    public Func<string, int, IDictionary<string, object>> Tip = static (_, _) => null;
    /// <summary>Opens the world map at a link of <see cref="MasteryPage.Places"/>.</summary>
    public Action<string> Follow = static _ => { };

    // ---- the tabs

    public int Tab { get; private set; }
    public int Sub { get; private set; }
    /// <summary>The tab of the runes is there.</summary>
    public bool HasRunes;
    readonly bool[] waits = new bool[Tabs];
    /// <summary>A reward of the tab waits to be taken.</summary>
    public bool Waits(int tab) => waits[tab];
    public void SetWaits(int tab, bool on) { if (waits[tab] == on) return; waits[tab] = on; Moved(MasteryChange.Tabs); }
    public IReadOnlyList<string> Subs { get; private set; } = [];
    public void SetSubs(IReadOnlyList<string> names) { if (names.SequenceEqual(Subs)) return; Subs = names; Moved(MasteryChange.Tabs); }
    public void SetTab(int tab, int sub) { (Tab, Sub) = (tab, sub); Moved(MasteryChange.Tabs | MasteryChange.Filter); }

    public bool HasTab(int tab) => (uint)tab < Tabs && (tab != RuneTab || HasRunes);
    public void PickTab(int tab) { if (HasTab(tab) && tab != Tab) Tell("onSelectCategory", tab); }
    public void PickSub(int sub) { if ((uint)sub < (uint)Subs.Count && sub != Sub) Tell("onSelectMastery", sub); }

    // ---- the levels

    /// <summary>The mastery has levels; the runes have none.</summary>
    public bool HasPath => Tab != RuneTab;
    public readonly RewardPath Path = new();
    /// <summary>The level the way begins at.</summary>
    public string Begin { get; private set; } = "";
    public string Level { get; private set; } = "";
    /// <summary>How far the next level is.</summary>
    public string Gauge { get; private set; } = "";
    public double Part { get; private set; }
    /// <summary>Goes up when the way is another mastery's.</summary>
    public int Ways { get; private set; }
    public void SetPath(IReadOnlyList<PathReward> rewards, int reached, string begin, string level, string gauge, double part, bool other)
    {
        Path.Set(rewards);
        Path.Reach(reached);
        (Begin, Level, Gauge, Part) = (begin, level, gauge, part);
        if (other) Ways++;
        Moved(MasteryChange.Path);
    }
    public bool CanClaim(int i) => Path.Ready(i) && !Claiming(Path[i].Id);
    public void PickReward(int i)
    {
        if (!CanClaim(i)) return;
        Tell("onReceiveItem", Path[i].Id);
        Moved(MasteryChange.Path);
    }

    // ---- the list

    public IReadOnlyList<MasteryRow> Rows { get; private set; } = [];
    /// <summary>The chosen row, -1 for none.</summary>
    public int Row { get; private set; } = -1;
    /// <summary>The first row that shows, which the window keeps for each mastery.</summary>
    public Func<int> First = static () => 0;
    public Action<int> ScrollTo = static _ => { };
    public void SetRows(IReadOnlyList<MasteryRow> rows) { Rows = rows; Moved(MasteryChange.Rows); }
    public void SetRow(int row) { Row = (uint)row < (uint)Rows.Count ? row : -1; Moved(MasteryChange.Picked); }
    public void PickRow(int row)
    {
        if ((uint)row >= (uint)Rows.Count || row == Row) return;
        SetRow(row);
        Tell("onSelectList", Rows[row].Id);
    }

    // ---- the page

    public MasteryPage Page { get; private set; }
    public void SetPage(MasteryPage page) { if (page == null && Page == null) return; Page = page; Moved(MasteryChange.Page); }
    public bool Crafts => Page is { Kind: MasteryPageKind.Craft or MasteryPageKind.Rune };
    /// <summary>Opens the box that asks how many.</summary>
    public void PickCraft() { if (Crafts && Page.CanCraft) Tell("onCraftOk", Page.Id); }

    // ---- what runes are shown

    public int Slot { get; private set; }
    public int Grade { get; private set; }
    /// <summary>The armor has a row of its own, with three kinds more.</summary>
    public bool AllSlots { get; private set; }
    readonly bool[] grades = new bool[Grades];
    public bool HasGrade(int i) => grades[i];
    public void SetGrades(bool all, ReadOnlySpan<bool> has) { AllSlots = all; has.CopyTo(grades); Moved(MasteryChange.Filter); }
    public void SetFilter(int slot, int grade) { (Slot, Grade) = (slot, grade); Moved(MasteryChange.Filter); }
    public int SlotCount => AllSlots ? Slots : FewSlots;
    public void PickSlot(int slot) { if ((uint)slot < (uint)SlotCount && slot != Slot) Filter(slot, Grade); }
    public void PickGrade(int grade) { if ((uint)grade < Grades && grades[grade] && grade != Grade) Filter(Slot, grade); }
    void Filter(int slot, int grade) { SetFilter(slot, grade); Tell("onChangeFilter"); }

    public void Again(MasteryChange what) => Moved(what);
}
