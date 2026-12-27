using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What of the level up package changed for the window that shows it.</summary>
[Flags]
public enum PackageChange { None = 0, Path = 1, Box = 2 }

/// <summary>The level up package as its window holds it: the rewards of the levels, what the chosen level's box holds, and what a press
/// reports.</summary>
public sealed class LevelUpPackageView : WindowView
{
    public Action<PackageChange> Moved = static _ => { };
    public Func<int, bool> Claiming = static _ => false;

    public readonly RewardPath Path = new();
    public void SetPath(IEnumerable<PathReward> rewards, int level) { Path.Set(rewards); Path.Reach(level); Moved(PackageChange.Path); }
    public void SetLevel(int level) { if (Path.Reach(level)) Moved(PackageChange.Path); }

    /// <summary>The level whose box shows, 0 for none.</summary>
    public int Chosen { get; private set; }
    public string BoxTitle { get; private set; } = "";
    public IReadOnlyList<ItemInfoSlot> Items { get; private set; } = [];
    public void Choose(int level) { if (level == Chosen) return; Chosen = level; Moved(PackageChange.Path | PackageChange.Box); }
    /// <summary>The chosen level has no box, so there are no places for its items either.</summary>
    public bool NoBox { get; private set; }
    public void SetBox(string title, IReadOnlyList<ItemInfoSlot> items) { (BoxTitle, Items, NoBox) = (title, items, title.Length == 0); Moved(PackageChange.Box); }

    public bool CanTake(int reward) => Path.Ready(reward) && !Claiming(Path[reward].Id);
    public void PickReward(int reward)
    {
        if (!CanTake(reward)) return;
        Tell("onReceiveItem", (uint)Path[reward].Id);
        Moved(PackageChange.Path);
    }
    /// <summary>Whether a place on the way is the chosen one; the way begins with the first level, -1.</summary>
    public bool IsChosen(int reward) => reward < 0 ? Path.Count == 0 || Chosen < Path[0].Goal : Path.IsAt(reward, Chosen);
    public void PickLevel(int reward)
    {
        if (reward >= Path.Count || IsChosen(reward)) return;
        int level = reward < 0 ? 1 : Path[reward].Goal;
        Path.Press(reward);
        if (level == Chosen) Moved(PackageChange.Path); else Choose(level);
        Tell("onLevelSelect", level);
    }
    public void Again() => Moved(PackageChange.Path);
}
