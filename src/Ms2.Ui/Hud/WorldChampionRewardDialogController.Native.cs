using System.Globalization;
using Ms2.Avm2;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The world champion's rewards in the window drawn by the engine.</summary>
public sealed partial class WorldChampionRewardDialogController
{
    const int RewardIconType = 0x411;
    readonly List<string> iconKeys = new();
    WorldChampionView native;
    bool keeps;

    /// <summary>What the engine draws; null while the movie shows the rewards.</summary>
    public WorldChampionView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Leave = Close;
            value.Pick = n => OnStepClick((byte)n);
            value.PageBack = OnPrevPageClick;
            value.PageOn = OnNextPageClick;
            value.Go = OnMoveFieldClick;
            value.GuideAsked = () => OpenWebGuide();
        }
    }

    public override AsObject FindEntity()
    {
        if (Native == null) return base.FindEntity();
        Native.Model = Host.Model;
        return Native.Open(Host);
    }

    public override void Layout(double stageW, double stageH)
    {
        if (Native != null) Native.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }

    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>The window is only drawn another way next: the season stays.</summary>
    public void Keep() => keeps = IsLoaded;

    void ShowSteps()
    {
        var labels = new string[StepsPerPage];
        string words = Common("s_world_champion_step_button");
        for (int i = 0; i < labels.Length; i++) labels[i] = ClientFormat.Format(words, Page * StepsPerPage + i + 1);
        Native.ShowSteps(labels, Page, MaxPage, MaxStep, Step, Selected);
    }

    /// <summary>What <see cref="RefreshReward"/> shows. For a reward the table lacks the client leaves the items of the step before; here
    /// none show.</summary>
    void ShowReward()
    {
        if (LocalLevel() is not { } level) return;
        DropIcons();
        int index = Selected - 1;
        if (index < 0 || index >= rewards.Count) { Native.ShowReward(Common("s_world_champion_clear_title"), true, []); return; }
        var slots = new List<ItemInfoSlot>();
        var result = new QuestRewards.RewardResult();
        if (Host.Model is { Tables: { RewardContents: { } table } tables } model && table.GetReward(rewards[index], level, result))
            foreach (var it in result.Items)
            {
                if (Item.CreatePlain(tables.Items, (int)it.ItemId, it.Rank) is not { } item) continue;
                item.SetCountClamped((int)it.Count);
                string key = TypeName + "_" + slots.Count.ToString(CultureInfo.InvariantCulture);
                var slot = new ItemInfoSlot(key, item, 0, RewardIconType, 0);
                // the window names the whole reward, also where it is more than one stack
                if (item.Count != it.Count) slot.CountText = it.Count.ToString(CultureInfo.InvariantCulture);
                model.ItemSlots[key] = slot;
                iconKeys.Add(key);
                slots.Add(slot);
            }
        Native.ShowReward(ClientFormat.Format(Common("s_world_champion_reward_title"), Selected), false, slots);
    }

    void DropIcons()
    {
        foreach (string key in iconKeys) Host?.Model?.UnregisterItemSlot(key);
        iconKeys.Clear();
    }
}
