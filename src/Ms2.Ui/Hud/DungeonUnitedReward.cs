using System.Globalization;
using Ms2.Net.Wire;
using Ms2.Formats.World;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// What the united weekly reward panel asks the rest of the client (the record manager, the local player, the send and the message
/// boxes). One instance serves the detail popup (UIDungeonPopupRewardDialog) and the search dialog (UIDungeonSearchDialog), as the
/// client's one <c>UIDungeonSearchUnitedReward</c> class serves both.
/// </summary>
public sealed class DungeonRewardEnv
{
    /// <summary>GetMyCharacter()->GetRecord() (the weekly record 0x3ee, the boost state, the server clock).</summary>
    public DungeonRecordBook Records = new();
    /// <summary>The local player's level (the reward table's level argument); null without a local player.</summary>
    public Func<ushort?> LocalLevel = () => null;
    /// <summary>The server clock; the record book's without one.</summary>
    public Func<long> ServerTime;
    /// <summary>FUN_140710590: the packet send.</summary>
    public Action<IOutPacket> Send = _ => { };
    /// <summary>The message boxes (ShowMessageBox).</summary>
    public Action<MessageBoxData> ShowBox = MessageBoxQueue.Show;
    /// <summary>FUN_1412751b0(text, kind): a system chat line.</summary>
    public Action<string, int> ChatLine = (_, _) => { };
    /// <summary>Whether a box is shown or waits to be, and a box taken back when its window closes.</summary>
    public Func<MessageBoxData, bool> BoxShown = MessageBoxQueue.Contains;
    public Action<MessageBoxData> CloseBox = MessageBoxQueue.Withdraw;

    /// <summary>The reset's question and whether its request is out. They are kept here, because a window that changes its form while
    /// it is open makes a new panel.</summary>
    internal MessageBoxData ResetBox;
    public readonly OnceEach Waiting = new();
    internal const int WaitReset = 1;
    internal bool ResetSent => Waiting.Out(WaitReset);
    internal Action ResetChanged;

    public long Now() => ServerTime != null ? ServerTime() : Records.ServerTime();
}

/// <summary>
/// UIDungeonSearchUnitedReward (uidungeonhelper.cpp): the united weekly reward panel of the dungeon finder. Init (@0x140e12e40) builds
/// one "UIDungeonSearchUnitedRewardItem" clip per united weekly step of the room table (a slot for the step's first reward item, the
/// count button, the reached marks), binds the gauge, the daily and weekly texts and the reset button; Refresh (@0x140e13c00) fills
/// them from the weekly record (room 0x3ee).
/// </summary>
public sealed class DungeonUnitedReward
{
    /// <summary>The weekly record's room id (GetRecord(0x3ee)).</summary>
    public const uint WeeklyRecordRoom = DungeonControlCenterController.WeeklyRecordRoom;
    /// <summary>The feature the reset button and the boost rates need.</summary>
    public const int ResetFeature = 0xb9;

    readonly UiHost host;
    readonly UiModel model;
    readonly DungeonRewardEnv env;
    readonly List<Step> steps = new();
    object gauge, daily, weekly, resetButton;
    bool bound;

    /// <summary>One step: the room table's row, its clip, its slot and what the slot shows (ASWeeklyRewardItemSlot).</summary>
    public sealed class Step
    {
        public DungeonUnitedWeeklyReward Row;
        public object Clip, Slot, Point, Check;
        public int ItemId, Rank;
        public long Meso, Exp;
        /// <summary>The count the step needs as its text, and whether the week's count reached it.</summary>
        public string Count;
        public bool Reached;
    }

    public DungeonUnitedReward(UiHost host, UiModel model, DungeonRewardEnv env)
    {
        this.host = host; this.model = model; this.env = env;
    }

    /// <summary>The steps built by <see cref="Init"/>.</summary>
    public IReadOnlyList<Step> Steps => steps;
    /// <summary>The daily and weekly texts, the gauge width and the reset button state the last <see cref="Refresh"/> left.</summary>
    public string WeeklyText { get; private set; }
    public string DailyText { get; private set; }
    public bool DailyVisible { get; private set; }
    /// <summary>The weekly count text (m_rewardWeekly), for checks.</summary>
    internal object WeeklyField => weekly;
    public double GaugeWidth { get; private set; }
    public bool ResetVisible { get; private set; }

    string Common(string key) => model.Tables.Common(key) ?? "";
    bool Feature(int id) => model.IsFeatureEnabled(id);

    /// <summary>
    /// Init (@0x140e12e40) on the movie's "m_unitedReward" clip. False when a member is missing (the client throws SwfLoadError,
    /// uidungeonhelper.cpp:0x73-0x76, and the dialog's load ends).
    /// </summary>
    public bool Init(object root)
    {
        if (root == null) return false;
        var rooms = model.Tables.DungeonRooms;
        var cls = host.RT.GetClass("UIDungeonSearchUnitedRewardItem");
        for (int i = 0; i < rooms.UnitedWeeklyRewardCount; i++)
        {
            if (rooms.GetUnitedWeeklyReward(i) is not { } row) continue;
            if (cls == null) { host.RT.NoteMissing("dungeon united reward: UIDungeonSearchUnitedRewardItem"); break; }
            var clip = host.RT.Construct(cls, Array.Empty<object>());
            host.Set(clip, "x", row.UiPosX + 0x58);
            host.Set(clip, "y", 0x66);
            var slot = host.Child("m_slot", clip);
            if (slot == null) { host.RT.NoteMissing("dungeon united reward: m_slot"); return false; }     // ASWeeklyRewardItemSlot: null ends Init
            var step = new Step { Row = row, Clip = clip, Slot = slot, Count = CountText(row) };
            step.Check = host.Child("m_check", clip);
            step.Point = host.Child("m_point", clip);
            if (step.Check is AsDisplayObject check) check.HitTestDisabled = true;                       // SetChildHitTestDisable
            if (host.Child("m_bg", clip) is { } bg) host.SetVisible(bg, row.UiShowBg);
            if (host.Child("m_rewardCount", clip) is { } count)
                host.Set(count, "label", step.Count);
            host.Invoke(root, "addChild", clip);
            HookSlot(step);
            steps.Add(step);
        }
        gauge = host.Child("m_gauge", root);
        weekly = host.Child("m_rewardWeekly", root);
        daily = host.Child("m_rewardDaily", root);
        resetButton = host.Child("m_unitedRewardResetButton", root);
        if (gauge == null || weekly == null || daily == null || resetButton == null)
        {
            host.RT.NoteMissing("dungeon united reward: m_gauge, m_rewardWeekly, m_rewardDaily or m_unitedRewardResetButton");
            return false;
        }
        // SetTextAutoSize(weekly, 2) and, for the optional title, the same then FUN_140d01340(title, 2, 2) (uidungeonhelper.cpp:209-213)
        host.SetTextAutoSizeShrink(weekly);
        if (host.Child("rewardWeeklyTitle", root) is { } title) { host.SetTextAutoSizeShrink(title); host.SetTextVerticalAlign(title, 2); }
        ApplyFeatureLayout();
        bound = true;
        return true;
    }

    string CountText(DungeonUnitedWeeklyReward row) => ClientFormat.Format(Common("s_dungeonSearch_united_reward_count"), row.RewardCount);

    /// <summary>Init for a window the engine draws: the same steps and the same reset button, without a movie's clips.</summary>
    public void InitNative()
    {
        var rooms = model.Tables.DungeonRooms;
        for (int i = 0; i < rooms.UnitedWeeklyRewardCount; i++)
            if (rooms.GetUnitedWeeklyReward(i) is { } row) steps.Add(new Step { Row = row, Count = CountText(row) });
        ResetVisible = Feature(ResetFeature);
        bound = true;
    }

    /// <summary>
    /// FUN_140e142f0: with feature 0xb9 the daily and weekly texts move up 22 and the reset button shows, its click asking the
    /// confirm box <see cref="ConfirmReset"/>. Without it the button stays as the movie has it (hidden).
    /// </summary>
    void ApplyFeatureLayout()
    {
        if (!Feature(ResetFeature)) return;
        host.Set(daily, "y", Num(daily, "y") - 22);
        host.Set(weekly, "y", Num(weekly, "y") - 22);
        host.SetVisible(resetButton, true);
        ResetVisible = true;
        Func<object[], object> click = _ => { host.RT.Guard("dungeon united reward reset", ConfirmReset); return null; };
        host.Invoke(resetButton, "addEventListener", "buttonClick", click, false, 0, false);
    }

    double Num(object target, string member) => host.Get(target, member) is { } v ? Rt.ToNumber(v) : 0;

    /// <summary>Whether a reset was sent and not answered yet.</summary>
    public bool ResetOut => env.ResetSent;

    /// <summary>FUN_140e14400 (:285-291): the confirm box; its yes (button 0) sends RoomDungeon 0x15. The client asks once per press;
    /// here one question is open at a time and one request is out until its answer.</summary>
    public void ConfirmReset()
    {
        if (env.ResetSent || env.ResetBox is { } open && env.BoxShown(open)) return;
        env.ShowBox(env.ResetBox = MessageBoxQueue.CreateWithCallback(Common("s_dungeonSearch_confirm_united_reward_reset"), 1, (button, _) =>
        {
            if (button != 0 || !env.Waiting.Begin(DungeonRewardEnv.WaitReset)) return true;
            env.Send(new RoomDungeonUnitedRewardResetRequest());
            env.ResetChanged?.Invoke();
            return true;
        }));
    }

    /// <summary>The server's answer to the reset, a yes (command 0x17) or a refusal (the errors 0x1F to 0x21).</summary>
    public void ResetAnswered()
    {
        if (env.Waiting.End(DungeonRewardEnv.WaitReset)) env.ResetChanged?.Invoke();
    }

    /// <summary>Each frame: a reset the server never answered is given up.</summary>
    public void Tick()
    {
        if (!env.ResetSent) return;
        env.Waiting.Expire();
        if (!env.ResetSent) env.ResetChanged?.Invoke();
    }

    /// <summary>The window closes: a question that is still open goes with it.</summary>
    public void DropBox()
    {
        if (env.ResetBox is { } box && env.BoxShown(box)) env.CloseBox(box);
        env.ResetBox = null;
    }

    /// <summary>The ASItemSlot ctor's tooltip hook on the step's slot (SetTooltipFunction, the tooltip manager's registerMouseEvent).</summary>
    void HookSlot(Step s)
    {
        host.Invoke(s.Slot, "setTooltipFunction", new AsPlainFunction(host.RT, new NativeMethod("getTooltip", (_, _) => host.ToAs(Tooltip(s)))));
        if (host.RT.GetClass("scaleform.ms2.manager.TooltipManager") is { } tm) host.Invoke(tm, "registerMouseEvent", s.Slot);
    }

    /// <summary>
    /// ASWeeklyRewardItemSlot vfunc_25: nothing for item id 0; the item's tooltip (local player, 0x20) with the "itemDamage" text the
    /// reward adds: the united reward line, then the meso and exp lines when they are above 0.
    /// </summary>
    /// <summary>The panel's values in the model of a window the engine draws; a step's item is named by the window's slot name and its number.</summary>
    public void ShowIn(PopupRewardModel to, string slotName)
    {
        var rows = new PopupRewardStep[Steps.Count];
        for (int i = 0; i < rows.Length; i++)
            if (Steps[i] is var s) rows[i] = new(s.Count, s.Row.UiPosX, s.Row.UiShowBg, s.Reached, s.ItemId != 0 ? slotName + i : null);
        to.SetReset(ResetVisible, !ResetOut);
        to.Set(WeeklyText, DailyText, DailyVisible, GaugeWidth, rows);
    }

    /// <summary>The step a slot of <see cref="ShowIn"/> belongs to.</summary>
    public Step StepOf(string binding, string slotName) =>
        binding != null && binding.StartsWith(slotName, StringComparison.Ordinal)
        && int.TryParse(binding.AsSpan(slotName.Length), out int i) && i >= 0 && i < Steps.Count ? Steps[i] : null;

    internal AsTooltip Tooltip(Step s)
    {
        if (s.ItemId == 0) return null;
        if (Item.Create(model.Tables.Items, s.ItemId, s.Rank) is not { } item) return null;
        var tip = new ItemTooltip(model, 0x20) { Localize = k => host?.Player?.Translate?.Invoke(k) ?? k };
        if (!tip.Fill(item)) return null;
        if (s.Meso > 0 || s.Exp > 0) tip.Data["itemDamage"] = RewardLine(s);
        return tip.Data;
    }

    internal string RewardLine(Step s)
    {
        var text = new System.Text.StringBuilder(Common("s_dungeonSearch_united_reward_tooltip"));
        if (s.Meso > 0)
            text.Append('\n').Append(ClientFormat.Format(Common("s_dungeonSearch_united_reward_tooltip_meso"), Amount(s.Meso)));
        if (s.Exp > 0)
            text.Append('\n').Append(ClientFormat.Format(Common("s_dungeonSearch_united_reward_tooltip_exp"), Amount(s.Exp)));
        return text.ToString();
    }

    static string Amount(long n) => NumberText.Group(n.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Refresh (@0x140e13c00): the local player is needed. The weekly record (room 0x3ee) gives the weekly count and its maximum; the
    /// daily line shows while the weekly count is below the maximum; each step's slot shows the first reward item and the meso and
    /// exp (ASWeeklyRewardItemSlot::SetReward, the boost rates on top with feature 0xb9); a step the weekly count reached shows its
    /// point and check marks and moves the gauge to its position (width at least 1).
    /// </summary>
    public void Refresh()
    {
        if (!bound || env.LocalLevel() is not { } level) return;
        var rooms = model.Tables.DungeonRooms;
        var record = env.Records.GetRecord(WeeklyRecordRoom);
        int weeklyCount = env.Records.BonusRewardCountNow(record);
        int weeklyMax = env.Records.MaxCount(record);
        WeeklyText = ClientFormat.Format(Common("s_dungeonSearch_reward_weekly"), (uint)weeklyCount, (uint)weeklyMax);
        if (weekly != null) host.Set(weekly, "text", WeeklyText);
        if (weeklyCount >= weeklyMax)
        {
            DailyVisible = false;
        }
        else
        {
            int dailyCount = DungeonRecordBook.ClearCount(record, env.Now());
            uint dailyMax = rooms.GetRoom(WeeklyRecordRoom)?.SubRewardCount ?? 0;
            DailyText = ClientFormat.Format(Common("s_dungeonSearch_reward_daily"), (uint)dailyCount, dailyMax);
            if (daily != null) host.Set(daily, "text", DailyText);
            DailyVisible = true;
        }
        if (daily != null) host.SetVisible(daily, DailyVisible);
        int gaugeX = 0;
        foreach (var s in steps)
        {
            var result = new QuestRewards.RewardResult();
            model.Tables.RewardContents.GetReward(s.Row.RewardId, level, result);
            if (result.Items.Count > 0)
            {
                s.ItemId = (int)result.Items[0].ItemId;
                s.Rank = result.Items[0].Rank;
                SetSlotItem(s);
            }
            // SetReward then ApplyBoostRates (uidungeonhelper.cpp:128, :156): the rates, not the boost's end time or owner
            (s.Meso, s.Exp) = env.Records.ApplyBoostRates(Feature(ResetFeature), result.Meso, result.Exp);
            bool reached = s.Reached = (uint)weeklyCount >= s.Row.RewardCount;
            if (reached) gaugeX = s.Row.UiPosX;
            if (s.Point != null) host.SetVisible(s.Point, reached);
            if (s.Check != null) host.SetVisible(s.Check, reached);
        }
        GaugeWidth = Math.Max(1, gaugeX);
        if (gauge != null) host.Set(gauge, "width", GaugeWidth);
    }

    /// <summary>ASItemSlot::SetItem then UpdateSlotData: the slot data of the item id at the rank (no count), "setSlotData".</summary>
    void SetSlotItem(Step s)
    {
        if (s.Slot == null) return;
        var data = new List<(string, object)>();
        if (!ItemSlot.BuildById(data, s.ItemId, s.Rank, 0, model, model.ItemSlotSources))
        {
            if (s.ItemId != 0) return;
            data.Add(("itemID", 0u));
        }
        host.Invoke(s.Slot, "setSlotData", host.Obj(data.ToArray()));
    }
}
