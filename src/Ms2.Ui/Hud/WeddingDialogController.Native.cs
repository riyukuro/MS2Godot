using Ms2.Ui.Items;
using Ms2.Avm2;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>The couple's window drawn by the engine: the same couple, pages, questions and packets as the movie gets. What was asked
/// for is sent once until its answer, in either form.</summary>
public sealed partial class WeddingDialogController
{
    public WeddingDialogController() => Unloaded += OnUnloaded;

    /// <summary>The window drawn by the engine; null while the movie shows the couple.</summary>
    public WeddingView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.TabPicked = tab => { Tab = tab; FillNativePage(); };
            value.HistoryAsked = () => ToggleAffinityInfo?.Invoke();
            value.PictureAsked = () => ProfileUpload?.Invoke();
            value.DivorceAsked = OnDivorce;
            value.NoteAsked = AskMessage;
            value.GiftAsked = SendQuest;
            value.SkillAsked = ReceiveSkillItem;
            value.DivorceWaits = () => asked.Out(Key(Ask.Divorce));
            value.NoteWaits = () => asked.Out(Key(Ask.Note));
            value.GiftWaits = id => asked.Out(Key(Ask.Gift, id));
            value.SkillWaits = id => asked.Out(Key(Ask.Skill, id));
            value.ExpTip = id => MissionTooltip(["exp", (uint)id]);
            value.SkillTip = id => SkillTooltip([id]);
        }
    }
    WeddingView native;

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } view) view.Layout(this, base.Layout, stageW, stageH);
        else base.Layout(stageW, stageH);
    }

    // ---- what is asked for once

    enum Ask { Divorce, Note, Gift, Skill }
    static int Key(Ask what, int id = 0) => id * 4 + (int)what;

    readonly OnceEach asked = new();
    public Func<long> Clock { set => asked.Now = value; }
    readonly OneQuestion question = new();
    public Func<MessageBoxData, bool> QuestionStands { set => question.Stands = value; }

    /// <summary>Sends what a press or an answered box asks for, unless it is on its way already.</summary>
    void Once(int key, Action send)
    {
        if (!asked.Begin(key)) return;
        send();
        Native?.Moved(WeddingChange.Waits);
    }

    /// <summary>What is on its way stays so: opened again within the wait, the window does not send it a second time.</summary>
    void OnUnloaded()
    {
        binderField?.Clear();
        question.Drop();
        gifts.Clear();
    }

    /// <summary>The wedding manager took a packet: the couple as the server has it now, and the end of what the packet answers.</summary>
    public void OnAnswered(byte mode)
    {
        // the couple itself (0) answers a note and a divorce; a result (2) says no to whatever was asked for
        if (mode is 0 or 2 or 6) asked.Clear(static key => key % 4 is (int)Ask.Divorce or (int)Ask.Note);
        if (mode == 2) asked.Clear(static key => key % 4 == (int)Ask.Skill);
        // its question goes with the couple it was about, so that the next one can be asked
        if (divorceOf != null && question.Open && !SameCouple(divorceOf, ProxyOf())) question.Drop();
        if (IsClosed || Host?.Entity == null || Native == null) return;
        if (mode is 0 or 6 && Model.HasLocalPlayer) FillNative();
        Native.Moved(WeddingChange.Waits);
    }

    /// <summary>The clock of what is on its way, and the item of a skill that arrived.</summary>
    public void Tick()
    {
        if (!asked.Any) return;
        bool ended = asked.Expire();
        if (Wedding != null)
            foreach (var s in Wedding.Skills)
                if (s.Type == 1 && asked.Out(Key(Ask.Skill, s.Id)) && HasItem(s.ItemId)) ended |= asked.End(Key(Ask.Skill, s.Id));
        if (ended && !IsClosed) Native?.Moved(WeddingChange.Waits);
    }

    // ---- what the window shows

    void FillNative()
    {
        FillNativeHead();
        FillNativePage();
    }

    void FillNativeHead()
    {
        if (!Model.HasLocalPlayer || ProxyOf() is not { } p) return;
        var partner = WeddingManagerState.Self(p, CharacterId);
        long now = Now();
        var love = Affinity(p, now);
        object Of(string name) => love.Find(x => x.Item1 == name).Item2;
        Native.SetHead(new(Fmt("s_wedding_dialog_couple_name", ShownName(Pc.Name, true), ShownName(partner.Name, false)),
                Fmt("s_wedding_dialog_anniversary", YearMonthDayHour(p.N30)),
                Fmt("s_wedding_dialog_counter", WeddingTable.DayNumberDifference(p.N30, now)),
                ProfileOf(p), p.State is 3 or 4 && !WeddingManagerState.IsPartner(p, CharacterId)),
            new((double)Of("maxExp"), (double)Of("current"), (string)Of("exp"), (string)Of("grade")));
    }

    void FillNativePage()
    {
        switch (Native.Tab)
        {
            case WeddingPage.Message:
                var p = ProxyOf();
                bool groom = WeddingManagerState.IsGroom(p, CharacterId);
                Native.SetNotes(Message(p, !groom), Message(p, groom));
                break;
            case WeddingPage.Mission: FillNativeMissions(); break;
            case WeddingPage.Skill:
                Native.SetSkills([.. SkillRows(Grade()).Select(row =>
                {
                    object Of(string name) => row.Find(x => x.Item1 == name).Item2;
                    bool item = (int)Of("type") == 1;
                    return new WeddingSkill((int)Of("id"), item, (bool)Of("activate"), (string)Of("level"), (string)Of("name"),
                        item ? "" : "+" + ((double)Of("status")).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%", (string)Of("imgPath"));
                })]);
                break;
        }
    }

    // a mission's slots, kept while the window is open so that an unchanged row stays equal
    readonly Dictionary<int, (ItemInfoSlot, ItemInfoSlot)> gifts = new();

    void FillNativeMissions()
    {
        var rows = new List<WeddingMission>();
        foreach (var (rec, q) in WeddingQuests(Quests, State))
        {
            if (!gifts.TryGetValue(rec.Id, out var slots))
            {
                var r = q.Complete.ChoiceRewards;
                gifts[rec.Id] = slots = (GiftSlot(rec.Id, 0), GiftSlot(rec.Id, 1));
                ItemInfoSlot GiftSlot(int id, int i) => i < r.Count && Item.Create(Model.Tables.Items, r[i].ItemId, r[i].Rank) is { } item
                    ? new ItemInfoSlot($"UIWeddingPageMission_{id}_{i}", Counted(item, r[i].Count), 0, 0x11, 0x800) : null;
            }
            if (rec.IsRewarded) asked.End(Key(Ask.Gift, rec.Id));
            rows.Add(new(rec.Id, Quests.QuestSummary(rec.Id, 0, State) ?? "", rec.Complete || rec.IsRewarded, rec.IsRewarded, q.Complete.WeddingExp, slots.Item1, slots.Item2));
        }
        Native.SetMissions(rows);
    }

    static Item Counted(Item item, int count)
    {
        item.SetCountClamped(count);
        return item;
    }
}
