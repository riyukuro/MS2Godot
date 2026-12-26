using Ms2.Avm2;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>The level-up guide in the window drawn by the engine: the same quests, contents and packets as the movie gets.</summary>
public sealed partial class LevelUpGuideController
{
    /// <summary>The window drawn by the engine; null while the movie shows the guide.</summary>
    public LevelUpGuideView Native
    {
        get => native;
        set
        {
            native = value;
            claims.Gone = Unanswered;
            if (value == null) return;
            value.Claiming = claims.Out;
            value.ContentTip = id => GetTooltip(["contents", id]);
            value.ContentItems = id => Rows.TryGetValue(id, out var row) && row.Kind > 0 && GetTooltip(["contents", id]) != null ? NpcRewardPreview.Named(Model, row.Code, row.Kind == 2) : [];
        }
    }
    LevelUpGuideView native;

    /// <summary>The quests whose reward was asked for.</summary>
    internal readonly OnceEach claims = new();

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>Each frame: a request the server never answered is given up.</summary>
    public void Update() => claims.Expire();
    void Unanswered(int quest) => Native?.Again();

    /// <summary>The level whose contents show and whether the event's box is shut, kept while an open window changes its form.</summary>
    (ushort Level, bool Shut)? kept;
    public void Keep() { if (Native != null) { kept = (low, !Native.EventShown); KeepFilters(); } }
    void KeepFilters() { for (int i = 0; i < filters.Length; i++) filters[i] = Native.Shows(i); }

    void LoadNative()
    {
        Native.Model = Model;
        Native.SetKinds(filters);
        CollectLevelSteps(kept?.Level ?? (ushort)Pc.Level);
        FillGuideBar();
        UpdateContentsList();
        if (kept is { Shut: true }) Native.KeepShut();
        FillEventGuides();
        kept = null;
    }

    PathReward RewardRow(QuestData q)
    {
        var state = RowState(q.Id) switch { "active" => PathState.Ready, "inactive" => PathState.Taken, _ => PathState.Locked };
        var slot = RewardOf(q, TypeName);
        return new(q.Id, state, QuestLevel(q), LevelText(QuestLevel(q)), slot, slot == null ? "" : Model.Tables.ItemName(slot.Item.Data.Id));
    }
}
