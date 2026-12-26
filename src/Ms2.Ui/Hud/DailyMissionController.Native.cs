using Ms2.Avm2;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>The daily missions in the window drawn by the engine: the same missions, texts and packets as the movie gets.</summary>
public sealed partial class DailyMissionController
{
    /// <summary>The window drawn by the engine; null while the movie shows the missions.</summary>
    public DailyMissionView Native
    {
        get => native;
        set
        {
            native = value;
            claims.Gone = Unanswered;
            if (value == null) return;
            value.Claiming = claims.Out;
            value.GainTip = (id, type) => GetTooltip([type, (uint)id]);
        }
    }
    DailyMissionView native;

    /// <summary>The missions whose reward was asked for.</summary>
    internal readonly OnceEach claims = new();

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>The server never answered: the button can be pressed again.</summary>
    void Unanswered(int quest) => Native?.Moved(DailyChange.Rows | DailyChange.Guide);

    void FillNativeGroups()
    {
        Native.Model = Model;
        Native.SetGroups([.. Enumerable.Range(0, GroupKeys.Length).Select(g => new DailyGroup(GroupName(g), GroupHasQuest(Table, Walk, g)))], Group);
        FillNativeCounts();
    }

    void FillNativeCounts()
    {
        for (int g = 0; g < GroupKeys.Length; g++) Native.SetCounts(g, RewardedCount(Table, Walk, g), SatisfiedCount(Table, Walk, g));
        Native.SetPoints(MissionPoints(Table, Walk), MaxMissionPoint(Table, Walk));
    }

    // the list keeps its row for each mission also without a local player, as the movie's does; there is nothing on it then
    void FillNativeList() => Native.SetRows(RecommendedRows(Table, Walk, Group).Select(x => NativeRow(x.Record, x.Data)));

    DailyRow NativeRow(QuestRecord rec, QuestData q)
    {
        var slot = RewardOf(q, TypeName);
        return new(q.Id, q.GuideIcon ?? "", TextOf(q), rec.Complete, rec.IsRewarded, q.Complete.MissionPoint, Exp(q), slot, slot == null ? "" : Model.Tables.ItemName(slot.Item.Data.Id));
    }

    void FillNativeGuides()
    {
        if (!Model.HasLocalPlayer) return;
        var guides = new List<PathReward>();
        foreach (var q in Table?.CollectType3QuestsByGuideType(5) ?? new List<QuestData>())
        {
            if (q.Conditions.Count == 0 || State?.Get(q.Id) is not { } rec || rec.State == 3) continue;
            var slot = RewardOf(q, TypeName);
            guides.Add(new(q.Id, rec.Complete ? PathState.Ready : rec.IsRewarded ? PathState.Taken : PathState.Locked, Goal(q),
                ClientFormat.Format(Model.Tables.Common("s_daily_mission_mission_point") ?? "", Goal(q)), slot, slot == null ? "" : Model.Tables.ItemName(slot.Item.Data.Id)));
        }
        Native.SetPath(guides);
        Native.SetPoints(MissionPoints(Table, Walk), MaxMissionPoint(Table, Walk));
    }
}
