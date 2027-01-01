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

    /// <summary>Each frame: a request the server never answered is given up, and the items that were read show.</summary>
    public void Update()
    {
        claims.Expire();
        if (reading is { IsCompleted: true })
        {
            reading = null;
            read.UnionWith(asked);
            asked.Clear();
            Native?.Again();
        }
        if (reading != null || wanted.Count == 0) return;
        var (quests, items, job) = (wanted.ToArray(), Model.Tables.Items, Pc.JobGroup);
        foreach (var q in quests) asked.Add((q.Id, job));
        wanted.Clear();
        reading = Task.Run(() =>
        {
            foreach (var q in quests)
                try { Fitting(items, q, job, true, out _); } catch { }     // the row asks once more, then on the game's thread
        });
    }

    // ---- the item files of the rewards that show (KMS: some megabytes each), read on a worker

    readonly HashSet<QuestData> wanted = new();
    /// <summary>By quest and job: another job gets other items.</summary>
    readonly HashSet<(int Quest, int Job)> asked = new(), read = new();
    Task reading;

    /// <summary>Whether a quest's reward can be made at once; its files are asked for otherwise.</summary>
    bool ItemThere(QuestData q)
    {
        if (!Model.HasLocalPlayer || read.Contains((q.Id, Pc.JobGroup)) || Fitting(Model.Tables.Items, q, Pc.JobGroup, false, out _)) return true;
        if (!asked.Contains((q.Id, Pc.JobGroup))) wanted.Add(q);
        return false;
    }
    void Unanswered(int quest) => Native?.Again();

    /// <summary>The level whose contents show, the reward that was pressed for it and whether the event's box is shut, kept while an open
    /// window changes its form.</summary>
    (ushort Level, int Pressed, bool Shut)? kept;
    public override void Keep() { if (Native != null) { kept = (low, Native.Path.Pressed, !Native.EventShown); KeepFilters(); } }
    void KeepFilters() { for (int i = 0; i < filters.Length; i++) filters[i] = Native.Shows(i); }

    void LoadNative()
    {
        Native.Model = Model;
        Native.SetKinds(filters);
        Native.Path.KeepPressed(kept?.Pressed ?? 0);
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
        return new(q.Id, state, QuestLevel(q), LevelText(QuestLevel(q)), () => RewardOf(q, TypeName), () => ItemThere(q));
    }
}
