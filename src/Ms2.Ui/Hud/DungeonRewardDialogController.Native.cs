using System;
using System.Collections.Generic;
using Ms2.Ui.Items;
using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The controller's side of the reward window the engine draws.</summary>
public sealed partial class DungeonRewardDialogController
{
    /// <summary>The window the engine draws in the movie's place, null while the movie shows. The host sets it before it loads.</summary>
    public DungeonResultView Native { get; set; }

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Fit(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    /// <summary>The movie cannot be dragged and has no saved place.</summary>
    protected override bool HasDragBar => Native == null && base.HasDragBar;

    /// <summary>The native window's two buttons; the movie's are bound to their clips.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (Native == null) return base.OnCallback(name, args);
        if (name.Equals("onCloseButton", StringComparison.OrdinalIgnoreCase)) OnCloseButton();
        else if (name.Equals("onPartyLeaveButton", StringComparison.OrdinalIgnoreCase)) OnPartyLeaveButton();
        else return base.OnCallback(name, args);
        return true;
    }

    /// <summary>What the mark beside the bonus line explains, null without a line.</summary>
    public AsTooltip MarkTooltip() => GetTooltip(["m_bonusDetail"]) as AsTooltip;

    void ShowWindow()
    {
        Native.Page = Type switch { 1 => ResultPage.Dungeon, 2 => Native.Page, _ => ResultPage.Minigame };
        Native.Model = Model;
        (Native.Avatar, Native.Asked) = (Avatar != null, asked);
        if (Room != null && Room.IsLeaveAfterCloseReward) Native.CloseWord = "$s_dungeonReward_leave";
        Native.Changed();
    }

    void ShowCharacter()
    {
        (Native.Name, Native.Job) = (ShownName(Pc.Name, true), Pc.SubJob);
        Native.Changed();
    }

    void ShowItems()
    {
        var items = new List<ItemInfoSlot>(bagSlots.Count);
        foreach (var name in bagSlots)
            if (Model.ItemSlots.TryGetValue(name, out var slot)) items.Add(slot);
        Native.SetItems(items);
    }

    /// <summary>The filled part of the gauge, in its pixels.</summary>
    static int GaugeOf(int score, int max) => (int)(GaugeWidth * Math.Clamp((float)score / max, 0f, 1f));

    ResultRank RankOf(RoomStageDungeonCli stage)
    {
        var missions = new (string, string)[stage.Missions.Count];
        for (int i = 0; i < missions.Length; i++)
            missions[i] = (Tables.DungeonMissionName(stage.Missions[i].Id), stage.Missions[i].Score + "/" + stage.Missions[i].MaxScore);
        return new(stage.Rank, GaugeOf(stage.Score, stage.MaxScore), stage.Score + "/" + stage.MaxScore, missions, BestScore < RunScore);
    }
}
