using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What of the adventure level changed for the window that shows it.</summary>
[Flags]
public enum AdventureChange { None = 0, Path = 1, Level = 2, Abilities = 4, Missions = 8 }

/// <summary>An ability the adventure level gives. <see cref="Percent"/> is how strong it is, <see cref="Label"/> the level it comes at, or
/// from which it has its strength.</summary>
public sealed record AdventureAbility(uint Id, string Icon, bool Locked, float Percent, string Label);

/// <summary>A mission of the week. <see cref="Text"/> and <see cref="ItemName"/> are written in the game's markup.</summary>
public sealed record AdventureMission(uint Id, string Text, bool Ready, bool Taken, ItemInfoSlot Reward, string ItemName);

/// <summary>The adventure level as its window holds it: the rewards of the levels, how far the level is, its abilities and the missions of
/// the week, and what a press reports.</summary>
public sealed class AdventureLevelView : WindowView
{
    public Action<AdventureChange> Moved = static _ => { };
    public Func<int, bool> Claiming = static _ => false;
    public Func<uint, bool> ClaimingMission = static _ => false;
    public Func<uint, IDictionary<string, object>> AbilityTip = static _ => null;
    /// <summary>The older window has no missions.</summary>
    public bool HasMissions = true;

    public readonly RewardPath Path = new();
    public void SetPath(IEnumerable<PathReward> rewards, int level) { Path.Set(rewards); Path.Reach(level); Moved(AdventureChange.Path); }

    public int Level { get; private set; }
    /// <summary>How much of the way to the next level is done, 0 to 1.</summary>
    public double Part { get; private set; }
    /// <summary>The level as it is written beside the gauge: "Lv. 24", the global client "Rank 24".</summary>
    public string LevelLine { get; private set; } = "";
    public void SetLevel(int level, double part, string line)
    {
        if (level == Level && part == Part && line == LevelLine) return;
        (Level, Part, LevelLine) = (level, part, line);
        Moved(Path.Reach(level) ? AdventureChange.Level | AdventureChange.Path : AdventureChange.Level);
    }

    public IReadOnlyList<AdventureAbility> Abilities { get; private set; } = [];
    public void SetAbilities(IReadOnlyList<AdventureAbility> list) { Abilities = list; Moved(AdventureChange.Abilities); }
    public IReadOnlyList<AdventureMission> Missions { get; private set; } = [];
    public void SetMissions(IReadOnlyList<AdventureMission> list) { Missions = list; Moved(AdventureChange.Missions); }

    public bool CanTake(int reward) => Path.Ready(reward) && !Claiming(Path[reward].Id);
    public void PickReward(int reward)
    {
        if (!CanTake(reward)) return;
        Tell("onReceiveItem", (uint)Path[reward].Id);
        Moved(AdventureChange.Path);
    }
    public bool CanClaim(int mission) => (uint)mission < (uint)Missions.Count && Missions[mission] is { Ready: true, Taken: false } m && !ClaimingMission(m.Id);
    public void PickMission(int mission)
    {
        if (!CanClaim(mission)) return;
        Tell("onReceiveMissionReward", Missions[mission].Id);
        Moved(AdventureChange.Missions);
    }
    public void Again(AdventureChange what) => Moved(what);
}
