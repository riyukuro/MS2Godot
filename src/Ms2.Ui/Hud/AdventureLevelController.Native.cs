using Ms2.Quest;
using System.Globalization;
using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The adventure level in the window drawn by the engine: the same rewards, abilities, missions and packets as the movie gets.</summary>
public partial class AdventureLevelController
{
    /// <summary>The window drawn by the engine; null while the movie shows the adventure level.</summary>
    public AdventureLevelView Native
    {
        get => native;
        set
        {
            native = value;
            (claims.Gone, missionClaims.Gone) = (LevelUnanswered, MissionUnanswered);
            if (value == null) return;
            value.HasMissions = HasMissions;
            value.Claiming = claims.Out;
            value.ClaimingMission = id => missionClaims.Out((int)id);
            value.AbilityTip = id => GetTooltip([id]);
        }
    }
    AdventureLevelView native;

    /// <summary>The levels and the missions whose reward was asked for.</summary>
    internal readonly OnceEach claims = new(), missionClaims = new();

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>Each frame: a request the server never answered is given up.</summary>
    public void Update()
    {
        claims.Expire();
        missionClaims.Expire();
    }
    void LevelUnanswered(int level) => Native?.Again(AdventureChange.Path);
    void MissionUnanswered(int mission) => Native?.Again(AdventureChange.Missions);

    /// <summary>The server answered a claim, whatever it says: the packet names no level.</summary>
    public void ClaimAnswered() { if (!claims.Any) return; claims.Clear(); Native?.Again(AdventureChange.Path); }
    public void MissionsAnswered() { if (!missionClaims.Any) return; missionClaims.Clear(); Native?.Again(AdventureChange.Missions); }

    /// <summary>The item or the stat points of a level (FUN_140ba3f80, FUN_140ba4250); null for a level that gives neither.</summary>
    ItemInfoSlot LevelReward(uint level, string bind)
    {
        var r = Table.GetReward(level);
        if (ReferenceEquals(r, AdventureLevelTable.EmptyReward) || !Model.HasLocalPlayer) return null;
        if (r.Type == 2)
            return new ItemInfoSlot(bind, Model.Tables.CommonResource(StatPointIconKey), ClientFormat.Format(Model.Tables.Common("s_adventure_level_stat_reward") ?? "", r.Value), 1, 4,
                r.Value.ToString(CultureInfo.InvariantCulture));       // Unk_SocketFormat("{0}", value)
        if (r.Type != 1 || Item.Create(Model.Tables.Items, (int)r.Id, r.Rank) is not { } item) return null;     // FUN_14052b130(id, rank, 0)
        item.SetCountClamped(r.Value);
        return new ItemInfoSlot(bind, item, 0, 0x415, 0x800);
    }

    /// <summary>The state of a level's reward: stat points are had with the level, and nothing takes them (FUN_140ba4250).</summary>
    string RewardState(uint level)
    {
        string state = GuideState(Pc, level);
        if (Table.GetReward(level).Type != 2) return state;
        if (level <= Level) state = "inactive";
        return (ushort)Pc.Level < (ushort)Model.Tables.AdventureLevelStartLevel ? "lock" : state;
    }

    void FillNativePath()
    {
        if (!Model.HasLocalPlayer) return;
        Native.Model = Model;
        var list = new List<PathReward>();
        foreach (uint l in Table.Levels)
        {
            ushort level = (ushort)l;
            if (LevelReward(level, TypeName) is not { } slot) continue;
            var state = RewardState(level) switch { "active" => PathState.Ready, "inactive" => PathState.Taken, _ => PathState.Locked };
            list.Add(new(level, state, Math.Max((int)level, 1), LevelText(level), slot, slot.Item == null ? slot.Tip : Model.Tables.ItemName(slot.Item.Data.Id)));
        }
        Native.SetPath(list, (int)Level);
    }

    string LevelText(uint level) => ClientFormat.Format(Model.Tables.Common("s_adventure_level_level") ?? "", level);

    string LevelLine(uint level) => Model.Tables.Global ? LevelText(level) : "Lv. " + level.ToString(CultureInfo.InvariantCulture);

    void FillNativeAbilities() =>
        Native.SetAbilities([.. AbilityRows().Select(a => new AdventureAbility(a.Id, a.Icon, a.Locked, a.Percent, a.Level is { } l ? LevelText(l) : ""))]);

    void FillNativeMissions()
    {
        var list = new List<AdventureMission>();
        foreach (var (id, data) in Pc.AdventureMissions)
        {
            var m = Table.GetMission(id);
            if (ReferenceEquals(m, AdventureLevelTable.EmptyMission)) continue;
            var slot = MissionReward(m, TypeName);
            list.Add(new(id, MissionText(m), data.Progress >= m.Count, data.Complete, slot, slot == null ? "" : RankColored(Model.Tables.ItemName(slot.Item.Data.Id), slot.Item.Rarity)));
        }
        Native.SetMissions(list);
    }
}
