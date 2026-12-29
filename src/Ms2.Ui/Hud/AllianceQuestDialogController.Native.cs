using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The officer's quests in the window drawn by the engine, and what holds in either window: one question at a time, and nothing is
/// asked of the server twice before it has answered.</summary>
public sealed partial class AllianceQuestDialogController
{
    public AllianceQuestDialogController()
    {
        asked.Gone = _ => stale = true;
        Unloaded += OnUnloaded;
    }

    /// <summary>The window drawn by the engine; null while the movie shows the quests.</summary>
    public AllianceQuestView Native { get; set; }

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is not { } n) { base.Layout(stageW, stageH); return; }
        n.Layout(this, base.Layout, stageW, stageH);
        n.SetStage(stageH);
    }

    void FillNative()
    {
        Native.Model = Model;
        binderField?.Clear();
        stale = false;
        minute = (Context?.ServerTime ?? 0) / 60;
        string require = RequirementText();
        var rows = new List<AllianceRow>();
        if (require.Length == 0)
        {
            string limit = LimitText();
            foreach (var q in ListQuests())
            {
                var r = RowOf(q, limit);
                rows.Add(new(r.Id, r.Name, r.Text, r.Grade, r.Reward, r.HasExp, SlotsOf(r.Items), r.Ticket ?? "", r.Cover ?? "", r.Enabled, r.Button, asked.Out(r.Id)));
            }
        }
        Native.SetRows(rows, require, CanAcceptAllQuests() && !asked.Out(TakeAll), CanCompleteAllQuests() && !asked.Out(EndAll));
    }

    List<ItemInfoSlot> SlotsOf(List<string> bindings)
    {
        var slots = new List<ItemInfoSlot>(bindings.Count);
        foreach (string b in bindings)
            if (Model.ItemSlots.TryGetValue(b, out var slot) && slot is ItemInfoSlot s) slots.Add(s);
        return slots;
    }

    // ---- the window in its other form

    bool keeps;
    /// <summary>The window is about to be made anew while it is open: a question that is open stays.</summary>
    public void Keep() => keeps = true;

    void OnUnloaded()
    {
        if (keeps) { keeps = false; return; }
        Question.Drop();
        asked.Clear();
    }

    // ---- one question, one request

    /// <summary>What <see cref="asked"/> knows beside the quests by their numbers: all of them taken, all handed in.</summary>
    const int TakeAll = -1, EndAll = -2;
    public readonly OneQuestion Question = new();
    readonly OnceEach asked = new();
    /// <summary>The clock of <see cref="asked"/> (tests).</summary>
    public Func<long> Clock { set => asked.Now = value; }

    bool Begin(int ask)
    {
        if (!asked.Begin(ask)) return false;
        stale = true;
        return true;
    }

    // ---- what changes while it is open

    bool stale;
    long minute;

    /// <summary>A quest was taken, went on or ended: ours, the original's list stays as it was until the window is opened again.</summary>
    /// <param name="id">0 when the whole book was sent anew.</param>
    public void OnQuestUpdated(int id)
    {
        if (id == 0) { stale = true; return; }
        if (Quests?.Quest(id)?.Type != CloseQuestType) return;
        asked.End(id);
        asked.End(TakeAll);
        asked.End(EndAll);
        stale = true;
    }

    /// <summary>The server refused a quest; it does not say which, so whatever was asked can be asked again.</summary>
    public void OnRefused()
    {
        if (!asked.Any) return;
        asked.Clear();
        stale = true;
    }

    /// <summary>Each frame of an open window: many quests that move on at once are shown once, and the time to the reset runs.</summary>
    public void Tick()
    {
        if (Host?.Entity == null || IsClosed) return;
        asked.Expire();
        if (Native != null && (stale || (Context?.ServerTime ?? 0) / 60 != minute)) FillNative();
    }
}
