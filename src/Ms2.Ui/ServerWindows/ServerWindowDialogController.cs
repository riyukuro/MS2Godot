using System.Diagnostics;
using Ms2.Avm2;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The window a server described (type name "ServerWindowDialog"). It is not one of the original client's and has no movie: only the
/// engine draws it, in the pieces of another window. <see cref="State"/> says what is open and takes the presses; this holds the window
/// for it, shows the question before a press that has one, and makes the slots of the items.
/// </summary>
public sealed class ServerWindowDialogController : UiController
{
    public const string Name = "ServerWindowDialog", MovieName = "uiitemgetoptiondialog";
    public const string CostKey = "$s_ms2godot_server_window_cost", TimesKey = "$s_ms2godot_server_window_cost_times", MesosKey = "$s_ms2godot_say_n0_mesos",
        MeretsKey = "$s_ms2godot_server_window_merets", ItemsKey = "$s_ms2godot_server_window_items";
    /// <summary>The colour of the client's own line on a question, which a server cannot write in.</summary>
    public const string FromColor = "#8fc8ff";
    /// <summary>The most item slots a window makes: more cells than this show no item.</summary>
    const int MostSlots = 400;
    public override string Movie => MovieName;
    public override string TypeName => Name;
    protected override string EntityMethod => null;
    protected override bool TweenEnabled => true;

    public ServerWindowState State;
    public IServerWindowNames Names;
    /// <summary>The state's clock, in seconds.</summary>
    public Func<double> Clock = static () => Stopwatch.GetTimestamp() / (double) Stopwatch.Frequency;
    /// <summary>Shows a message box.</summary>
    public Action<MessageBoxData> ShowBox = MessageBoxQueue.Show;
    /// <summary>Reads the data of items on a worker, which never fails.</summary>
    public Func<IReadOnlyList<int>, Task> Prefetch;

    /// <summary>The field's npcs, for their portraits.</summary>
    public Ms2.Formats.World.NpcTable Npcs;

    /// <summary>The window the engine draws.</summary>
    public ServerWindowView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Words = Localize;
            value.Clock = () => Clock();
            value.Pressed = (part, row, button) => State?.Press(part, row, button);
            value.SlotOf = SlotOf;
            value.PictureOf = PictureOf;
        }
    }
    ServerWindowView native;

    string Localize(string key) => (key.StartsWith('$') ? Host?.Player?.Translate?.Invoke(key) : Model?.Tables?.Common(key)) ?? key;

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override AsObject FindEntity()
    {
        if (Native is not { } v) return base.FindEntity();
        // what it shows gives its height, by which it is placed
        v.Model = Model;
        if (State?.Shown is { } held) v.Show(held, Names);
        return v.Open(Host);
    }
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH);
        else base.Layout(stageW, stageH);
    }

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        keeps = false;
        if (Native is not { } v) return;
        v.Model = Model;
        stood = v.CentredSize.Height;
        Tick();
    }

    double stood;

    /// <summary>A window that was whole on the stage stays so when a change makes it higher.</summary>
    void Stands(ServerWindowView v)
    {
        var (before, now) = (stood, v.CentredSize.Height);
        if (now == before) return;
        stood = now;
        double stageW = Host.Player.StageW > 0 ? Host.Player.StageW : Host.ClientStageW, stageH = Host.Player.StageH > 0 ? Host.Player.StageH : Host.ClientStageH;
        double fit = v.Fit, y = Position().Y;
        v.FitTo(stageW, stageH);
        if (v.CoversStage || now < before || y + before * fit > stageH + 1) return;
        if (y + now * v.Fit > stageH) Host.Set(Host.Entity, "y", Math.Max(0, stageH - now * v.Fit));
    }

    /// <summary>Each frame: what the server changed, the clocks, and the question a press waits for.</summary>
    public void Tick()
    {
        if (IsClosed || CloseRuns || Native is not { } v || Host?.Entity == null || State is not { } state) return;
        if (state.Shown is not { } held)
        {
            Close();
            return;
        }
        if (reading is { IsCompleted: true })
        {
            reading = null;
            v.Again();
        }
        if (held != v.Held)
        {
            question.Drop();
            asked = null;
            FreeSlots();
            v.Show(held, Names);
        }
        else v.Tick();
        Stands(v);
        Question(held);
    }

    // ---- the question before a press

    readonly OneQuestion question = new();
    ServerQuestion asked;
    /// <summary>Whether the box of a question is still there (tests).</summary>
    public Func<MessageBoxData, bool> QuestionStands { set => question.Stands = value; }

    void Question(HeldWindow held)
    {
        if (asked != held.Question)
        {
            question.Drop();
            asked = held.Question;
            if (asked != null) question.Ask(MessageBoxQueue.CreateWithCallback(QuestionText(asked), 1, OnAnswer), ShowBox);
        }
        // a box that went without an answer is a no
        else if (asked != null && !question.Open) Answer(false);
    }

    bool OnAnswer(int button, MessageBoxData data)
    {
        if (question.Answered(data)) Answer(button == 0);
        return true;
    }

    void Answer(bool yes)
    {
        asked = null;
        State.Answer(yes);
    }

    /// <summary>The question's text: whose it is in the client's own words and colour, the server's question, and what the press costs.</summary>
    public string QuestionText(ServerQuestion q)
    {
        string text = $"<font color='{FromColor}'>{Localize(ServerWindowView.FromKey)}</font>\n" + PlayerText.Escape(q.Button.Ask?.In(Names) ?? q.Button.Text.Line(Names, WindowLimits.ShortText));
        if (q.Button.Cost is not { } cost) return text;
        string price = q.Amount == 0 ? ClientFormat.Format(Localize(CostKey), Price(cost, cost.Each))
            : ClientFormat.Format(Localize(TimesKey), Names.Number(q.Amount), Price(cost, cost.Each), Price(cost, q.Total));
        return text + "\n" + price;
    }

    string Price(ServerCost cost, decimal amount)
    {
        string n = amount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        return cost.Kind switch
        {
            ServerCostKind.Mesos => ClientFormat.Format(Localize(MesosKey), n),
            ServerCostKind.Merets => ClientFormat.Format(Localize(MeretsKey), n),
            _ => ClientFormat.Format(Localize(ItemsKey), PlayerText.Escape(Names.Item(cost.Item) ?? cost.Item.ToString()), n),
        };
    }

    // ---- the items

    readonly Dictionary<ServerItem, ItemInfoSlot> slots = new();
    Task reading;
    readonly HashSet<int> read = new();

    /// <summary>Whether an item's data can be asked for. Its file is read beside the frame; its cell is empty until then.</summary>
    bool Ready(GameTables tables, int id)
    {
        if (Prefetch == null || tables.Items.HasLoaded(id)) return true;
        if (reading != null) return false;
        // what was read and is not there does not exist: asked once
        if (read.Contains(id)) return true;
        reading = Prefetch(Missing(tables));
        return false;
    }

    /// <summary>Where the pictures a server pack brings lie among the data's pictures.</summary>
    public const string PackFolder = "Resource/Image/server/";

    string PictureOf(ServerPicture p)
    {
        if (p.Sign == ServerSign.Star) return Model?.Tables?.CommonResource(ServerSigns.StarKey);
        if (p.Sign != ServerSign.None) return ServerSigns.Of(p.Sign);
        if (p.Pack is { Length: > 0 } name) return PackFolder + name;
        if (p.Npc > 0) return Npcs?.Find(p.Npc)?.Portrait;
        if (Model?.Tables is not { } tables) return null;
        return p.Item > 0 && Ready(tables, p.Item) ? tables.Items.Get(p.Item)?.IconPath : null;
    }

    ItemInfoSlot SlotOf(ServerItem item)
    {
        if (slots.TryGetValue(item, out var slot)) return slot;
        if (Model?.Tables is not { } tables || slots.Count >= MostSlots || !Ready(tables, item.Id)) return null;
        if (Item.Create(tables.Items, item.Id, Math.Max(1, item.Rank)) is { } made)
        {
            made.SetCountClamped(item.Count);
            string name = $"{Name}_{slots.Count}";
            slot = new ItemInfoSlot(name, made, slots.Count, BossRewardPreviewDialogController.IconType, BossRewardPreviewDialogController.Flags);
            Model.ItemSlots[name] = slot;
        }
        return slots[item] = slot;
    }

    /// <summary>Every item of the window whose data is not there: one read for all of them.</summary>
    int[] Missing(GameTables tables)
    {
        var ids = new HashSet<int>();
        void Add(IReadOnlyList<ServerItem> items) { foreach (var i in items) if (!tables.Items.HasLoaded(i.Id)) ids.Add(i.Id); }
        foreach (var part in Native.Held.Now.All)
            if (part is ServerPart.Items items) Add(items.Cells);
            else if (part is ServerPart.Image { Picture.Item: > 0 and var one }) { if (!tables.Items.HasLoaded(one)) ids.Add(one); }
            else if (part is ServerPart.List list)
                foreach (var row in list.Rows)
                {
                    Add(row.Items);
                    if (row.Picture is { Item: > 0 and var its } && !tables.Items.HasLoaded(its)) ids.Add(its);
                }
        read.UnionWith(ids);
        return ids.ToArray();
    }

    void FreeSlots()
    {
        foreach (var slot in slots.Values)
            if (slot != null) Model?.UnregisterItemSlot(slot.Name);
        slots.Clear();
        read.Clear();
        reading = null;
    }

    // ---- closing

    /// <summary>The window is made anew while it is open: the server is not told of a closing.</summary>
    public void Keep() => keeps = true;
    bool keeps;

    public override void Close()
    {
        Leave();
        base.Close();
    }

    void Leave()
    {
        question.Drop();
        asked = null;
        // only the window this one shows: another may already be in its place
        if (!keeps && Native?.Held is { } held && State?.Shown == held) State.Close();
    }

    protected internal override void OnUnload()
    {
        Leave();
        FreeSlots();
        base.OnUnload();
    }
}
