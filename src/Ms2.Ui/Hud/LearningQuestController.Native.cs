using Ms2.Avm2;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The learning quests in the window drawn by the engine: the same tree, rewards and packets as the movie gets.</summary>
public sealed partial class LearningQuestController
{
    /// <summary>The window drawn by the engine; null while the movie shows the dialog.</summary>
    public LearningQuestView Native
    {
        get => native;
        set
        {
            native = value;
            claims.Gone = Unanswered;
            if (value != null) value.Waits = Waits;
        }
    }
    LearningQuestView native;

    /// <summary>The learning quests that were asked to begin.</summary>
    internal readonly OnceEach claims = new();
    bool Waits() => claims.Out(learningId);
    /// <summary>The lesson that is chosen.</summary>
    public int Chosen => learningId;
    void Unanswered(int learning) => Native?.Again();

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>The chapters that are open or new, kept while an open window changes its form.</summary>
    Dictionary<int, (bool Open, bool IsNew)> kept;
    public override void Keep() { if (Native != null) kept = Native.Chapters.ToDictionary(c => c.Guide, c => (c.Open, c.IsNew)); }

    /// <summary>A quest moved on: the answer to what was asked for.</summary>
    public void OnQuestUpdated(int id)
    {
        bool any = false;
        foreach (var r in Rows.Values)
            if (claims.Out(r.Id) && (r.ReqQuest == id || Table?.Quest(r.ReqQuest) is { } q && Table.Quest(id)?.Chapter == q.Chapter)) any |= claims.End(r.Id);
        if (any && !IsClosed) Native?.SetStart(CanBegin);
    }

    void SetNativeData(bool pick)
    {
        Native.Model = Model;
        // plain loops here and below: a query over our own value types has no precompiled code, and this runs in a level up's frame
        ItemInfoSlot[] Bind(IReadOnlyList<QuestRewardItem> of, int count)
        {
            var slots = new List<ItemInfoSlot>();
            for (int i = 0; i < count && i < of.Count; i++)
                if (Model.ItemSlots.TryGetValue(binder.BindNewItem(of[i].ItemId, of[i].Rank, of[i].Count), out var slot) && slot is ItemInfoSlot item) slots.Add(item);
            return slots.ToArray();
        }
        if (Table?.Quest(questId) is { } quest)
        {
            var (exp, meso) = MoneyOf(quest.Complete);
            Native.SetRewards(Bind(quest.AcceptRewards, quest.AcceptForEveryone ?? quest.AcceptRewards.Count),
                Bind(quest.Complete.ChoiceRewards, quest.Complete.ForEveryone ?? quest.Complete.ChoiceRewards.Count), exp ?? "", meso ?? "");
        }
        if (pick) SetNativeTree();
        Native.SetVideo(movie.Length == 0 ? "" : $"Common/{movie}.usm");
        shownVideo = movie;
        Native.SetTitle(TitleText());
        Native.SetStart(CanBegin);
    }
    bool CanBegin => Rows.TryGetValue(learningId, out var lq) && CanTake(lq, false);

    void SetNativeTree()
    {
        var list = new List<LearningChapter>();
        foreach (var (first, name, open, fresh, quests) in Chapters())
        {
            var was = kept != null && kept.TryGetValue(first, out var k) ? k : (Open: open, IsNew: fresh);
            var nodes = new List<LearningNode>(quests.Count);
            foreach (int q in quests) nodes.Add(new(q, Table.QuestName(q) ?? ""));
            list.Add(new(first, name, was.IsNew || fresh, nodes) { Open = was.Open || open });
        }
        kept = null;
        Native.SetTree(list, questId);
    }
}
