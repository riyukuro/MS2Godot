namespace Ms2.Ui.Hud;

/// <summary>What of the level-up guide changed for the window that shows it.</summary>
[Flags]
public enum GuideChange { None = 0, Path = 1, Event = 2, Contents = 4, All = -1 }

/// <summary>Something to do at a level: a boss, a dungeon or another thing (<paramref name="Kind"/>). <paramref name="Opens"/>: a press on
/// it opens its window or the map.</summary>
public sealed record GuideContent(int Id, int Kind, string Label, string Image, bool Opens);

/// <summary>The level-up guide as its window holds it: the rewards of the levels, those of an event in a box of their own, what there is
/// to do at the chosen level, and what a press reports.</summary>
public sealed class LevelUpGuideView : WindowView
{
    public const int Kinds = 3;

    public Action<GuideChange> Moved = static _ => { };
    public Func<int, bool> Claiming = static _ => false;
    public Func<int, IDictionary<string, object>> ContentTip = static _ => null;
    /// <summary>The items a boss or a dungeon may give.</summary>
    public Func<int, IEnumerable<(string Icon, string Name)>> ContentItems = static _ => [];

    // ---- the rewards

    public readonly RewardPath Path = new(), Event = new();
    public void SetPath(IEnumerable<PathReward> rewards, int level) { Path.Set(rewards); Path.Reach(level); Moved(GuideChange.Path); }
    /// <summary>The rewards of an event; the box shows while there are some and it was not shut.</summary>
    public void SetEvent(IEnumerable<PathReward> rewards, int level) { Event.Set(rewards); Event.Reach(level); Moved(GuideChange.Event); }
    public void SetLevel(int level) { if (Path.Reach(level) | Event.Reach(level)) Moved(GuideChange.Path | GuideChange.Event); }
    bool shut;
    /// <summary>The box was shut before the window changed its form.</summary>
    public void KeepShut() => shut = true;
    public bool EventShown => !shut && Event.Count > 0;
    public bool ShutEvent()
    {
        if (!EventShown) return false;
        shut = true;
        Moved(GuideChange.Event);
        return true;
    }
    /// <summary>The page of a phone shows the event's rewards when they are asked for.</summary>
    public bool HasEvent => Event.Count > 0;

    public bool CanTake(int reward) => CanTake(Path, reward);
    public bool CanTakeEvent(int reward) => CanTake(Event, reward);
    bool CanTake(RewardPath of, int reward) => of.Ready(reward) && !Claiming(of[reward].Id);
    public void PickReward(int reward) => Pick(Path, reward);
    public void PickEventReward(int reward) => Pick(Event, reward);
    void Pick(RewardPath of, int reward)
    {
        if (!CanTake(of, reward)) return;
        Tell("onReceiveItem", (uint)of[reward].Id);
        Again();
    }
    public void Again() => Moved(GuideChange.Path | GuideChange.Event);

    // ---- what there is to do

    /// <summary>The level whose contents show: a reward's, or the first one's.</summary>
    public int Chosen { get; private set; }
    public string Title { get; private set; } = "";
    public IReadOnlyList<GuideContent> Contents { get; private set; } = [];
    /// <summary>Goes up when the contents are others, so their list begins again.</summary>
    public int Filled { get; private set; }
    public void SetContents(int level, string title, IReadOnlyList<GuideContent> rows)
    {
        bool other = level != Chosen;
        (Chosen, Title, Contents) = (level, title, rows);
        Filled++;
        Moved(other ? GuideChange.Contents | GuideChange.Path : GuideChange.Contents);
    }

    readonly bool[] kinds = [true, true, true];
    public bool Shows(int kind) => (uint)kind >= Kinds || kinds[kind];
    public void SetKinds(bool[] on) => on.CopyTo(kinds, 0);
    public void PickKind(int kind) { kinds[kind] = !kinds[kind]; Tell("onContentsFilter"); }

    /// <summary>The first level's, for -1.</summary>
    public int LevelOf(int reward) => reward < 0 ? 1 : Path[reward].Goal;
    /// <summary>Whether a place on the way is the chosen one; the way begins with the first level.</summary>
    public bool IsChosen(int reward) => reward < 0 ? Path.Count == 0 || Chosen < Path[0].Goal : Path.IsAt(reward, Chosen);
    public void PickLevel(int reward)
    {
        if (reward >= Path.Count || IsChosen(reward)) return;
        Path.Press(reward);
        if (LevelOf(reward) == Chosen) Moved(GuideChange.Path);
        Tell("onLevelSelect", LevelOf(reward));
    }
    public void PickContent(int row)
    {
        if ((uint)row < (uint)Contents.Count && Contents[row].Opens) Tell("onClickContents", Contents[row].Id);
    }
}
