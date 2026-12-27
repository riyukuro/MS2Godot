using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What of the daily missions changed for the window that shows them.</summary>
[Flags]
public enum DailyChange { None = 0, Tabs = 1, List = 2, Guide = 4, Rows = 8 }

/// <summary>A group of the missions; <see cref="Ready"/> counts its rewards that wait, <see cref="Taken"/> those that were taken.</summary>
public sealed class DailyGroup(string label, bool on)
{
    public readonly string Label = label;
    /// <summary>It has a mission.</summary>
    public readonly bool On = on;
    public int Taken, Ready;
}

/// <summary>A mission of the chosen group. <see cref="Text"/> is written in the game's markup.</summary>
public sealed record DailyRow(int Id, string Icon, string Text, bool Ready, bool Taken, int Points, long Exp, ItemInfoSlot Reward, string ItemName);

/// <summary>The daily missions as their window holds them: the groups, the missions of the chosen one, the points of the day and what
/// they give, and what a press reports.</summary>
public sealed class DailyMissionView : WindowView
{
    public Action<DailyChange> Moved = static _ => { };
    public Func<int, bool> Claiming = static _ => false;
    /// <summary>The tooltips of a mission's points and experience.</summary>
    public Func<int, string, IDictionary<string, object>> GainTip = static (_, _) => null;

    public IReadOnlyList<DailyGroup> Groups { get; private set; } = [];
    public int Group { get; private set; }
    public void SetGroups(IReadOnlyList<DailyGroup> groups, int group) { (Groups, Group) = (groups, group); Moved(DailyChange.Tabs); }
    public void SetCounts(int group, int taken, int ready)
    {
        if ((uint)group >= (uint)Groups.Count || Groups[group] is var g && g.Taken == taken && g.Ready == ready) return;
        (Groups[group].Taken, Groups[group].Ready) = (taken, ready);
        Moved(DailyChange.Tabs);
    }
    public bool CanPick(int group) => (uint)group < (uint)Groups.Count && Groups[group].On;
    public void PickGroup(int group)
    {
        if (!CanPick(group) || group == Group) return;
        Group = group;
        Tell("onChangeIndex", group);
        Moved(DailyChange.Tabs);
    }

    /// <summary>Goes up when the list is another group's.</summary>
    public int Filled { get; private set; }
    int filledFor = -1;
    readonly List<DailyRow> rows = new();
    public IReadOnlyList<DailyRow> Rows => rows;
    public void SetRows(IEnumerable<DailyRow> list)
    {
        rows.Clear();
        rows.AddRange(list);
        if (filledFor != Group) { filledFor = Group; Filled++; }
        Moved(DailyChange.List);
    }
    public int IndexOf(int id) => rows.FindIndex(r => r.Id == id);
    public void SetRow(DailyRow row)
    {
        if (IndexOf(row.Id) is not (>= 0 and var i)) return;
        rows[i] = row;
        Moved(DailyChange.Rows);
    }

    /// <summary>What the points of the day give.</summary>
    public readonly RewardPath Path = new();
    public int MostPoints { get; private set; }
    public void SetPath(IEnumerable<PathReward> rewards) { Path.Set(rewards); Moved(DailyChange.Guide); }
    public void SetPoints(int points, int most)
    {
        if (!Path.Reach(points) && most == MostPoints) return;
        MostPoints = most;
        Moved(DailyChange.Guide);
    }

    public bool CanClaim(int row) => (uint)row < (uint)rows.Count && rows[row] is { Ready: true, Taken: false } r && !Claiming(r.Id);
    public bool CanTake(int reward) => Path.Ready(reward) && !Claiming(Path[reward].Id);
    public void PickClaim(int row) { if (CanClaim(row)) Claim(rows[row].Id); }
    public void PickReward(int reward) { if (CanTake(reward)) Claim(Path[reward].Id); }
    void Claim(int quest) { Tell("onReceiveItem", quest); Moved(DailyChange.Rows | DailyChange.Guide); }
}
