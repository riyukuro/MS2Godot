using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

public enum PathState { Locked, Ready, Taken }

/// <summary>A reward on a way: it waits from <see cref="Goal"/> on and is taken by its button.</summary>
/// <param name="there">Whether the item can be made without reading a file; until then the reward has none to show.</param>
public sealed class PathReward(int id, PathState state, int goal, string label, Func<ItemInfoSlot> make, Func<bool> there = null)
{
    public PathReward(int id, PathState state, int goal, string label, ItemInfoSlot reward) : this(id, state, goal, label, (Func<ItemInfoSlot>)null)
    {
        this.reward = reward;
    }

    public int Id => id;
    public PathState State => state;
    public int Goal => goal;
    public string Label => label;
    /// <summary>It is known to have no item.</summary>
    public bool Bare => Made && reward == null;

    /// <summary>The item, null for none: made when it is first asked for, since most of a way is out of sight and an item's data is read from
    /// its file. Null too while that file is read.</summary>
    public ItemInfoSlot Reward
    {
        get
        {
            if (make is { } m && there?.Invoke() != false) { make = null; reward = m(); }
            return reward;
        }
    }
    ItemInfoSlot reward;
    internal bool Made => make == null;
}

/// <summary>The rewards that wait on the way to a level or a number of points, and how far the player is on it. Five windows show one.</summary>
public sealed class RewardPath
{
    readonly List<PathReward> rewards = new();
    public IReadOnlyList<PathReward> Rewards => rewards;
    public int Count => rewards.Count;
    public PathReward this[int i] => rewards[i];
    /// <summary>What the player has of what the goals count.</summary>
    public int Reached { get; private set; }

    public void Set(IEnumerable<PathReward> list) { rewards.Clear(); rewards.AddRange(list); }
    public bool Reach(int now) { if (now == Reached) return false; Reached = now; return true; }

    public int IndexOf(int id) { for (int i = 0; i < rewards.Count; i++) if (rewards[i].Id == id) return i; return -1; }

    /// <summary>The reward whose goal was pressed, 0 for none: of those with the same number it is the chosen one, also after the way was
    /// filled anew.</summary>
    public int Pressed { get; private set; }
    public void Press(int i) => Pressed = (uint)i < (uint)rewards.Count ? rewards[i].Id : 0;
    /// <summary>The one that was pressed in the other form of the window.</summary>
    public void KeepPressed(int id) => Pressed = id;
    /// <summary>Whether this is the one place that shows as chosen while that goal is: the global data has two rewards at one level. The
    /// pressed one, else the last of them.</summary>
    public bool IsAt(int i, int goal)
    {
        if (rewards[i].Goal != goal) return false;
        if (Pressed != 0 && IndexOf(Pressed) is >= 0 and var at && rewards[at].Goal == goal) return i == at;
        for (int n = i + 1; n < rewards.Count; n++) if (rewards[n].Goal == goal) return false;
        return true;
    }
    public bool Ready(int i) => (uint)i < (uint)rewards.Count && rewards[i].State == PathState.Ready;

    /// <summary>How much of the way from the reward before to this one is done.</summary>
    public double PartOf(int i)
    {
        for (int n = 0; n < i; n++) if (rewards[n].Goal > Reached) return 0;        // the way ends at the first goal that is not reached, whatever comes after it
        int from = i > 0 ? rewards[i - 1].Goal : 0, to = rewards[i].Goal;
        return to <= from ? Reached >= to ? 1 : 0 : Math.Clamp((double)(Reached - from) / (to - from), 0, 1);
    }

    /// <summary>The last goal that is reached, -1 for none.</summary>
    public int Here { get { int at = -1; for (int i = 0; i < rewards.Count && rewards[i].Goal <= Reached; i++) at = i; return at; } }

    /// <summary>The reward the player is at: the first that waits to be taken, or the next one ahead; the last when all are taken.</summary>
    public int Next
    {
        get
        {
            for (int i = 0; i < rewards.Count; i++) if (rewards[i].State == PathState.Ready) return i;
            for (int i = 0; i < rewards.Count; i++) if (rewards[i].Goal > Reached) return i;
            return Math.Max(0, rewards.Count - 1);
        }
    }
}

/// <summary>Where the parts of a reward stand on the way, in the places of the original's: <paramref name="SlotX"/> the item's from the
/// point where its piece of the way begins, <paramref name="Lead"/> the sign of the beginning in the view. <paramref name="Page"/>: so many
/// rewards show at once and the way ends with them, 0 when it ends with the last one.</summary>
public sealed record PathLook(double SlotX, double Lead, int Page = 0)
{
    /// <summary>From one point to the next: a point is under the middle of its item.</summary>
    public double Step => SlotX + SlotSize / 2;
    /// <summary>The point of the beginning.</summary>
    public double Start => Lead + 35;
    public const double SlotY = Drop + 2, SlotSize = 60, TakeWidth = 62, TakeHeight = 29, TakeY = Drop + 64, LevelWidth = 70, LevelHeight = 32, LevelY = Drop + 127, High = Drop + 162;
    /// <summary>A reward's piece stands that much lower than the beginning.</summary>
    public const double Drop = 4;
    /// <summary>The piece of the way under a reward begins and ends that far from it.</summary>
    public const double WayX = 9;
    public double WayWide => Step - 2 * WayX;
    public double TakeX => SlotX - 1;
    public double LevelX => SlotX - 5;
    /// <summary>How far a reward's parts go beyond its step.</summary>
    public double Over => SlotX + LevelWidth - Step;

    /// <summary>The list's rows: the beginning, then a row for each reward.</summary>
    public void SetRows(RowList list, RewardPath path)
    {
        (list.Sideways, list.Reach) = (true, Math.Max(0, Over));
        double end = Page > 0 && path.Count >= Page ? list.Width - Start - (Page - 1) * Step : Math.Max(0, Over);
        list.SetRows(path.Count + 1, Step, row => row == 0 ? Start : Step, end);
        list.Bar.Unit = (int)Step;
    }

    /// <summary>The places of the rewards that show, with the window's numbers for the item, the button that takes it and the goal under it
    /// (0: the goal is only a text). <paramref name="pick"/>: a press on the goal does something, so the pad stops there too.
    /// <paramref name="first"/>: the beginning has a goal of its own, numbered -1.</summary>
    public void Lay(PlaceList into, int list, RowList rows, RewardPath path, int slot, int take, int level, Func<int, bool> can, bool pick = false, bool first = false)
    {
        into.Begin(list);
        if (first && rows.First == 0 && rows.Count > 0) { into.In(0); into.Add(level, -1, rows.XOf(0) + Lead, rows.Y + LevelY, LevelWidth, LevelHeight, -1, pad: pick); }
        for (int row = Math.Max(1, rows.First); row < rows.End; row++)
        {
            into.In(row);
            int i = row - 1;
            var (r, x, y) = (path[i], rows.XOf(row), rows.Y);
            if (r.Reward != null) into.Add(slot, i, x + SlotX, y + SlotY, SlotSize, SlotSize, r.Id);
            if (r.State == PathState.Ready) into.Add(take, i, x + TakeX, y + TakeY, TakeWidth, TakeHeight, r.Id, !can(i));
            if (level != 0) into.Add(level, i, x + LevelX, y + LevelY, LevelWidth, LevelHeight, r.Id, pad: pick);
        }
    }

    /// <summary>Moves the way until reward <paramref name="i"/> stands where the way begins, as the original opens.</summary>
    public void ShowFrom(RowList list, int i) => list.Bar.MoveTo((int)((i + 1) * Step));
    /// <summary>The reward before the first one the player is not beyond stands first.</summary>
    public void ShowBefore(RowList list, RewardPath path)
    {
        int i = 0;
        while (i < path.Count && path[i].Goal < path.Reached) i++;
        ShowFrom(list, i - 1);
    }
}
