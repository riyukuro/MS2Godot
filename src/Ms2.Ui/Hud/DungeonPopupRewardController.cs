using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIDungeonPopupRewardDialog (UI id 0x4f85, uidungeonpopuprewarddialog.cpp, movie uidungeonpopuprewarddialog, GetTypeName
/// "DungeonPopupRewardDialog"): the detail popup of the finder's weekly reward component (UIDungeonControlCenter::OnPopupDetail
/// toggles it). It shows the united weekly reward panel (<see cref="DungeonUnitedReward"/> on "m_unitedReward") and refreshes it when
/// the RoomDungeon packet's command 0x17 (the united reward reset) arrives, with a system chat line of kind 0x14.
/// </summary>
public sealed class DungeonPopupRewardController : PlainController<PopupRewardModel>
{
    public const int UiId = 0x4f85;
    /// <summary>The chat line kind of FUN_1412751b0(s_dungeonSearch_success_united_reward_reset, 0x14).</summary>
    public const int ResetChatKind = 0x14;

    public override string Movie => "uidungeonpopuprewarddialog";
    protected override string EntityMethod => "alignment";
    public override string TypeName => "DungeonPopupRewardDialog";
    protected override bool TweenEnabled => true;                     // the ctor's SetTweenEnabled(1)

    const string SlotName = "DungeonPopupRewardDialog.";
    readonly DungeonRewardEnv env;
    DungeonUnitedReward reward;

    public DungeonPopupRewardController(DungeonRewardEnv env) { this.env = env; }

    /// <summary>m_reward: the panel (null until the load and after the close, vfunc_26).</summary>
    public DungeonUnitedReward Reward => reward;

    /// <summary>
    /// OnLoadComplete (@0x140c0edb0): UIDialog's, the drag bar and BindCloseButton("m_closeButton"), the 0x1a handler, then the panel
    /// on "m_unitedReward" (the client throws SwfLoadError without it) and its Refresh.
    /// </summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        env.ResetChanged = ShowNative;
        if (Native != null)
        {
            reward = new DungeonUnitedReward(Host, Model, env);
            reward.InitNative();
            reward.Refresh();
            Native.AskReset = AskReset;
            ShowNative();
            return;
        }
        BindDragBar();   // BindDragBar("m_dragBar")
        BindCloseButton("m_closeButton");
        reward = new DungeonUnitedReward(Host, Model, env);
        if (!reward.Init(Host.Child("m_unitedReward")))
        {
            Host.RT.NoteMissing("dungeon popup reward: m_unitedReward");
            return;
        }
        reward.Refresh();
    }

    /// <summary>The reset button's press.</summary>
    public void AskReset() => reward?.ConfirmReset();

    /// <summary>What the panel holds, for the window the engine draws.</summary>
    void ShowNative()
    {
        if (Native == null || reward == null) return;
        changesAt = env.Records.NextChange();
        var rows = new PopupRewardStep[reward.Steps.Count];
        for (int i = 0; i < rows.Length; i++)
            if (reward.Steps[i] is var s) rows[i] = new(s.Count, s.Row.UiPosX, s.Row.UiShowBg, s.Reached, s.ItemId != 0 ? SlotName + i : null);
        Native.SetReset(reward.ResetVisible, !reward.ResetOut);
        Native.Set(reward.WeeklyText, reward.DailyText, reward.DailyVisible, reward.GaugeWidth, rows);
    }

    DungeonUnitedReward.Step StepOf(string binding) =>
        reward != null && binding != null && binding.StartsWith(SlotName, StringComparison.Ordinal)
        && int.TryParse(binding.AsSpan(SlotName.Length), out int i) && i >= 0 && i < reward.Steps.Count ? reward.Steps[i] : null;

    public override bool SlotMembers(string binding, List<(string Name, object Value)> members) => StepOf(binding) is { } s
        ? s.ItemId != 0 && ItemSlot.BuildById(members, s.ItemId, s.Rank, 0, Model, Model.ItemSlotSources)
        : base.SlotMembers(binding, members);

    public override IDictionary<string, object> GetSlotTooltip(string name) => StepOf(name) is { } s ? reward.Tooltip(s) : base.GetSlotTooltip(name);

    void BindCloseButton(string name)
    {
        if (Host.Child(name) is not { } b) { Host.RT.NoteMissing("dungeon popup reward: " + name); return; }
        Func<object[], object> f = _ => { Close(); return null; };
        Host.Invoke(b, "addEventListener", "buttonClick", f, false, 0, false);
    }

    /// <summary>vfunc_26 (@0x140c0f140): UIDialog's close, the 0x1a handler dropped, m_reward cleared.</summary>
    public override void Close()
    {
        reward?.DropBox();
        reward = null;
        base.Close();
    }

    /// <summary>The 0x1a handler (@0x140c0f210): the command 0x17 refreshes the panel, then the success line goes to the chat.</summary>
    public void OnRewardPacket(int command)
    {
        if (reward == null) return;
        if (Native != null && command is 6 or 20) Again();   // the client keeps the old counts after a clear
        if (command != 0x17) return;
        reward.ResetAnswered();
        reward.Refresh();
        ShowNative();
        env.ChatLine(Model.Tables.Common("s_dungeonSearch_success_united_reward_reset") ?? "", ResetChatKind);
    }

    /// <summary>The server refused the reset (its notice is shown by the record handler): the button takes a press again.</summary>
    public void OnResetRefused() => reward?.ResetAnswered();

    /// <summary>Each frame.</summary>
    public void Tick()
    {
        if (reward == null) return;
        reward.Tick();
        if (Native != null && changesAt != long.MaxValue && env.Now() >= changesAt) Again();
    }

    /// <summary>When a count of the drawn window runs out.</summary>
    long changesAt = long.MaxValue;

    void Again()
    {
        reward.Refresh();
        ShowNative();
    }
}
