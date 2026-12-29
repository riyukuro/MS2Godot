using System.Globalization;
using Ms2.Avm2;
using Ms2.Formats.World;
using Ms2.Net.Extended;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2.Ui.Extended;

/// <summary>
/// The wanted board (type name "WantedBoardDialog", movie uiwantedboarddialog), which only the data of an extended server has: the notices
/// of <see cref="WantedBoardBook"/> as posters, each with its quest's name, objective and reward. The server opens it when the character
/// talks to the board and closes it; a press on a poster's button asks to take the notice or for its reward.
/// </summary>
public sealed class WantedBoardDialogController : UiController
{
    public const string Name = "WantedBoardDialog", MovieName = "uiwantedboarddialog";
    /// <summary>The dialog's UI id, for the guide and the game menu.</summary>
    public const int UiId = 0x4FB5;
    /// <summary>The item the quests' "lu" stands for, the condition that names a monster, and how many items a poster and the board show.</summary>
    const int LuItem = 90000013, Monster = 12, MostItems = 18;
    public const int ItemsOnCard = 2;
    /// <summary>The stamp on a notice the player asked for and was given, as the movie has it.</summary>
    public const string TakenSound = "BattleField_Kill";
    public override string Movie => MovieName;
    public override string TypeName => Name;
    protected override string EntityMethod => "setBoard";
    protected override bool TweenEnabled => true;

    public WantedBoardBook Book;
    public WantedBoardTable Posters;
    public QuestTable Quests;
    public NpcTable Npcs;

    bool refused;       // the movie's button was pressed and nothing was sent: it is switched on again once its click is over
    readonly HashSet<int> asked = new();        // notices the player asked for since the board was opened
    readonly List<string> slots = new();
    readonly List<WantedCard> cards = new();
    WantedBoardBook watched;
    public IReadOnlyList<WantedCard> Cards => cards;
    public IReadOnlyList<string> Slots => slots;

    // ---- the window drawn by the engine

    /// <summary>The window drawn by the engine; null while the movie shows the board.</summary>
    public WantedBoardView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Waits = id => Book?.Waits(id) == true;
            value.Busy = () => Book?.Busy == true;
            value.NextSeconds = () => Book?.NextSeconds ?? 0;
            value.SpawnSeconds = n => Book?.SpawnSeconds(n) ?? 0;
            value.Words = (key, values) => values.Length == 0 ? Localize(key) : ClientFormat.Format(Localize(key), values);
        }
    }
    WantedBoardView native;
    string Localize(string key) => Host?.Player?.Translate?.Invoke(key) ?? key;

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    // ---- the board

    /// <summary>The items of the notices, whose data whoever opens the window can have read first.</summary>
    public IEnumerable<int> ItemIds(UiModel model) => Book.Notices.Where(static n => n.State != WantedState.Claimed)
        .SelectMany(n => Quests?.Quest(n.QuestId) is { } q ? Rewards(q, model).Select(static r => r.ItemId) : []).Distinct();

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        Watch(Book);
        Fill(true);
    }

    /// <summary>The HUD goes with its windows still open (no unload runs then): the session's book no longer calls this controller.</summary>
    public void Unwatch() => Watch(null);

    void Watch(WantedBoardBook book)
    {
        if (watched != null) watched.Changed -= OnChanged;
        watched = book;
        if (watched != null) watched.Changed += OnChanged;
    }

    void OnChanged(WantedChange what)
    {
        switch (what)
        {
            case WantedChange.Opened: asked.Clear(); Fill(true); break;
            case WantedChange.Updated: Fill(false); Taken(); break;
            // the movie's own buttons wait for the next board by themselves, which it is given again when no answer came
            case WantedChange.Waiting: if (Native != null) Native.Moved(WantedMarks.Waiting); else if (!Book.Busy) Fill(false); break;
            case WantedChange.Closed: if (!IsClosed) Close(); break;
        }
    }

    /// <summary>The player closed the window: the server is told. A board the server closed has nothing left to leave.</summary>
    public override void Close()
    {
        Watch(null);
        Book?.Leave();
        base.Close();
    }

    /// <summary>The movie sounds its stamp by itself.</summary>
    void Taken()
    {
        bool any = false;
        foreach (var c in cards) if (c.State == WantedState.InProgress && asked.Remove(c.Quest)) any = true;
        if (any && Native != null) UiSound.Play(TakenSound);
    }

    void Fill(bool anew)
    {
        if (Host?.Entity == null || Book == null) return;
        ClearSlots();
        cards.Clear();
        var items = new List<Item>();
        foreach (var n in Book.Notices) cards.Add(CardOf(n, items));
        int most = Posters?.MostHeld ?? 0;
        if (Native != null)
        {
            Native.Model = Model;
            Native.Set(cards, Book.Held, most, anew);
            return;
        }
        for (int i = items.Count; i < MostItems; i++) AddSlot(null);
        Host.Set(Host.Entity, "rewardId", Name);
        int start = 0;
        var rows = new List<object>();
        foreach (var c in cards)
        {
            rows.Add(MovieCard(c, start));
            start += c.Items.Count;
        }
        Host.Invoke(Host.Entity, "setBoard", Row(("nextBatchSeconds", Book.NextSeconds), ("maxHeld", most), ("reset", anew)), rows);
    }

    Dictionary<string, object> MovieCard(WantedCard c, int start) => Row(("questId", c.Quest), ("kind", (int)c.Poster.Kind), ("danger", c.Poster.Danger), ("icon", c.Poster.Icon),
        ("state", (int)c.State), ("progress", c.Notice.Progress), ("goal", c.Notice.Goal), ("name", c.Name), ("objective", c.Objective), ("tagline", c.Line), ("portrait", c.Picture),
        ("bossSpawnSeconds", c.Poster.Kind == WantedKind.FieldBoss ? Book.SpawnSeconds(c.Notice) : -1), ("bossMapName", c.BossMap), ("meso", (double)c.Meso), ("exp", (double)c.Exp), ("slotStart", start), ("slotCount", c.Items.Count),
        ("count0", CountOf(c, 0)), ("count1", CountOf(c, 1)));
    static int CountOf(WantedCard c, int i) => i < c.Items.Count ? (int)(c.Items[i].Item?.Count ?? 0) : 0;
    static Dictionary<string, object> Row(params (string Key, object Value)[] members) => members.ToDictionary(static m => m.Key, static m => m.Value);

    WantedCard CardOf(WantedNotice n, List<Item> items)
    {
        var poster = Posters?.Find(n.QuestId) ?? default;
        var q = Quests?.Quest(n.QuestId);
        var context = new QuestRewards.Context(Model.HasLocalPlayer ? Pc.Level : 1, 0);
        bool given = n.State == WantedState.Claimed || q == null;      // nothing is left to be had
        var mine = new List<ItemInfoSlot>();
        if (!given)
            foreach (var r in Rewards(q, Model))
            {
                if (mine.Count == ItemsOnCard || items.Count == MostItems) break;
                if (Item.Create(Model.Tables.Items, r.ItemId, r.Rank) is not { } item) continue;
                item.SetCountClamped(r.Count);
                items.Add(item);
                mine.Add(AddSlot(item));
            }
        int target = q == null || poster.Icon > 0 ? 0 : TargetOf(q);
        return new(n, poster, Quests?.Description(n.QuestId)?.Name ?? "", Quests?.ConditionText(n.QuestId, 0, null) ?? "", Posters?.Line(n.QuestId) ?? "",
            target > 0 ? Npcs?.Find(target)?.Portrait ?? "" : "", poster.Kind == WantedKind.FieldBoss && n.BossMapId > 0 ? Model.Tables.MapName(n.BossMapId) ?? "" : "",
            given ? 0 : Quests.Rewards.Meso(q, context), given ? 0 : Quests.Rewards.Exp(q, context), mine);
    }

    /// <summary>The first monster the quest names, 0 for none.</summary>
    static int TargetOf(QuestData q)
    {
        foreach (var c in q.Conditions)
            if (c.Type == Monster)
                foreach (var id in c.Code.Ids) return (int)id;
        return 0;
    }

    static IEnumerable<QuestRewardItem> Rewards(QuestData q, UiModel model)
    {
        var all = q.Complete.Given(id => !model.HasLocalPlayer || model.Tables.Items.Reward(id) is { } d && d.IsJobRecommended(model.Player.JobGroup));
        return q.Complete.Lu > 0 ? all.Prepend(new QuestRewardItem(LuItem, 0, q.Complete.Lu)) : all;
    }

    ItemInfoSlot AddSlot(Item item)
    {
        string name = string.Create(CultureInfo.InvariantCulture, $"{Name}.{slots.Count}");
        var slot = new ItemInfoSlot(name, item, slots.Count, BossRewardPreviewDialogController.IconType, BossRewardPreviewDialogController.Flags);
        Model.ItemSlots[name] = slot;
        slots.Add(name);
        return slot;
    }

    void ClearSlots()
    {
        foreach (string s in slots) Model?.UnregisterItemSlot(s);
        slots.Clear();
    }

    public override IEnumerable<string> GetBagSlotBindings(string bag) => bag == Name ? slots : [];

    /// <summary>Each frame.</summary>
    public void Tick()
    {
        Book?.Tick();
        if (IsClosed) return;
        if (refused && Native == null && Book?.Busy != true) Fill(false);
        refused = false;
        Native?.Tick();
    }

    public override bool OnCallback(string name, object[] args)
    {
        switch (name)
        {
            case "OnTake" or "OnClaim":
                if (Book == null || args is not [int or uint or double, ..]) return true;
                int quest = Rt.ToInt32(args[0]);
                if (name == "OnClaim") refused = !Book.Claim(quest);
                else if (Book.Held + Book.Notices.Count(n => n.State == WantedState.Open && Book.Waits(n.QuestId)) < (Posters?.MostHeld ?? 0) && Book.Take(quest)) asked.Add(quest);
                else refused = true;
                return true;
            case "OnBoardError": return true;      // the movie's own complaint about what it was given
            default: return base.OnCallback(name, args);
        }
    }

    protected internal override void OnUnload()
    {
        Watch(null);
        ClearSlots();
        base.OnUnload();
    }
}
