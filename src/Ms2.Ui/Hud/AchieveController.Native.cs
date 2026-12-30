using Ms2.Net.Wire;
using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The trophies in the window drawn by the engine: the same rows, texts and packets as the movie gets.</summary>
public sealed partial class AchieveController
{
    /// <summary>The window drawn by the engine; null while the movie shows the trophies.</summary>
    public AchieveView Native
    {
        get => native;
        set
        {
            native = value;
            claims.Gone = id => Native?.RowChanged(id);
            if (value == null) return;
            value.Read = Row;
            value.KindOn = kind => !kinds.TryGetValue(kind, out int v) || v != 0;
            value.Claiming = claims.Out;
            value.Many = () => Many;
            value.GradeTip = (id, grade) => TooltipAchieve([(uint)id, (uint)grade]);
            value.ItemTip = id => GetTooltip([id]);
            value.ColorTip = c => c.Palette is IReadOnlyDictionary<string, object> p ? TooltipColor(Rt.ToUint32(p["paletteID"]), Rt.ToUint32(p["colorSN"])) : null;
            value.Follow = address => MailWindowHost.Follow(this, address);
        }
    }
    AchieveView native;

    /// <summary>The trophies whose reward was asked for.</summary>
    internal readonly OnceEach claims = new();

    /// <summary>A button over the list that takes many rewards at once; null: the window has none now.</summary>
    public AchieveMany Many
    {
        get => many is { } m && m.Shown() ? m : null;
        set { many = value; Native?.ManyChanged(); }
    }
    AchieveMany many;

    /// <summary>The trophies a reward waits for and no request is out for, up to <paramref name="most"/>, those of type <paramref name="except"/> left out.</summary>
    public int[] RewardsWaiting(int except, int most) => [.. Book.WaitingRewards(except, int.MaxValue).Where(id => !claims.Out(id)).Take(most)];

    /// <summary>Whether a reward waits that no request is out for.</summary>
    public bool AnyRewardWaiting(int except) => Book.AnyWaiting(except, claimOut ??= claims.Out);
    Func<int, bool> claimOut;

    /// <summary>One send for the rewards of <paramref name="ids"/>; each is out until its answer comes. False when nothing went (no player, a dead one).</summary>
    public bool TakeMany(int[] ids, IOutPacket packet)
    {
        if (ids.Length == 0 || !HasPlayer()) return false;
        if (LocalPlayerDead()) { SystemNotice?.Invoke(DeadNotice); return false; }
        foreach (int id in ids) claims.Begin(id);
        Send(packet);
        PlaySound?.Invoke(RewardSound);
        Native?.ManyChanged();
        return true;
    }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    bool NativeKey(bool escape, bool enter)
    {
        if (escape && !Native.StepBack()) Close();
        else if (enter && !escape) RequestSearch();
        return escape;
    }

    void BuildNativeTree()
    {
        Native.Global = Model.Tables.Global;
        var nodes = new List<AchieveNode>();
        foreach (var t in Categories.GetTabs())
        {
            nodes.Add(new(t.Id, Texts.TableString(0x4a, t.Id), false));
            // the rows are the ones GetRows counts, which leaves out a child whose event is over
            foreach (var c in t.Children) if (c.IsOpen(Categories.EventEnabled)) nodes.Add(new(c.Id, Texts.TableString(0x4a, c.Id), true));
        }
        Native.SetTree(nodes);
        Native.SetTab(TabIndex);
        Fill();
        UpdateRewardCounts();
    }

    void FillNative(AchieveCategory cat)
    {
        if (cat.Tab == 1) { Summary(); return; }
        var o = cat.Tab == 2 ? new FilterOptions { Survival = true, Filter = AchieveView.NoFilter }
            : new FilterOptions { CategoryTag = cat.CategoryTag, ContentsTag = cat.ContentsTag, Filter = Native.Chosen };
        var list = Listed(GetSearchText(), o, out bool none);
        Native.ShowList([.. list], expanded.Where(e => e.Value != 0).Select(e => e.Key), cat.Tab == 0, !none);
    }

    List<AchieveClear> LastClears()
    {
        var clears = new List<AchieveClear>();
        foreach (var (_, id, grade) in ClearRecords(Book, AchieveView.MostClears))
        {
            if (Book.Find(id) is not { Data: not null } a) continue;
            clears.Add(new(a.Id, grade, a.Data.IconPath, AchieveTexts.RecordedDate(a, grade), Texts.Name(a.Id), Formats.World.ReservedWords.StripTags(DescOf(a, grade))));
        }
        return clears;
    }

    // ---- the open window in another form

    bool shownAgain;
    (string Search, int Filter) kept;

    /// <summary>The open window is about to be shown in another form (the option was switched, the screen turned): its page, search and
    /// filter go on in it, and nothing is asked of the server.</summary>
    public void ShowAgain() => (shownAgain, kept) = (true, (GetSearchText(), Native?.Chosen ?? GetFilterIndex()));

    void ShowNativeAgain()
    {
        shownAgain = false;
        SetSearchText(kept.Search);
        SetFilterIndex(kept.Filter == AchieveView.NoFilter ? 0 : kept.Filter);
        BuildTree();
        if (Native == null) Refresh();
    }
}
