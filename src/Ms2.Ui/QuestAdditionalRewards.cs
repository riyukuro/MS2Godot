using System.Collections.Generic;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameRule's quest additional reward map (m_d00: (quest type, subtype) to QuestAdditionalRewardContext, gamerule.cpp:2624-2670), set
/// by the GameEventQuestAdditionalReward events of the game event list (GameEventManagerCli, gameeventmanagercli.cpp). OnStart (gameevent.cpp:3152)
/// replaces the key's context, vfunc_6 (:3156) erases the key whichever event set it. <see cref="Rate"/> is GetQuestAdditionalRewardRate
/// (@0x14047ea00; index 0 to 7, else 0), <see cref="ItemRate"/> is GetQuestAdditionalRewardItemRate (@0x14047eb30). The rates are
/// what <see cref="QuestNotices.AdditionalRate"/> and <see cref="QuestNotices.AdditionalItemRate"/> read for the reward toasts.
/// STILL-OPEN: an update (kind 3) that gives this event's id to an event of another type runs the old event's vfunc_6 in the client; the
/// message keeps only this type's entries, so the old key stays here.
/// </summary>
public sealed class QuestAdditionalRewards
{
    readonly Dictionary<int, QuestAdditionalRewardEvent> held = new();
    readonly Dictionary<(int Type, int Subtype), QuestAdditionalRewardEvent> map = new();

    /// <summary>CGameRule::GetQuestAdditionalRewardRate: the rate of kind <paramref name="index"/> (1/10000), 0 without an event.</summary>
    public uint Rate(int type, int subtype, int index) =>
        index >= 0 && index < 8 && map.TryGetValue((type, subtype), out var e) && index < e.Rates.Count ? e.Rates[index] : 0;

    /// <summary>CGameRule::GetQuestAdditionalRewardItemRate: the item's rate, 0 without an event or a row for the item.</summary>
    public uint ItemRate(int type, int subtype, int itemId)
    {
        if (!map.TryGetValue((type, subtype), out var e)) return 0;
        uint rate = 0;
        foreach (var (id, r) in e.ItemRates)
            if (id == (uint)itemId) rate = r;      // the context's map: a repeated id keeps the last row (SetAt)
        return rate;
    }

    /// <summary>GameEventManagerCli::Dispatch for one GameEvent message.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                // Add (@0x140ceb730, :211-220): an id already held is not added again, else OnStart
                foreach (var e in m.QuestAdditionalRewardEvents) Start(e);
                break;
            case 2:
                // Packet2 (@0x140ceb2a0): a held id's Remove (:223-233), vfunc_6
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id, out var e)) Stop(e);
                break;
            case 3:
                // Update (@0x140ceba50, :236-242): the held event's vfunc_6, then OnStart
                foreach (var e in m.QuestAdditionalRewardEvents)
                {
                    if (held.Remove(e.Id, out var old)) Stop(old);
                    Start(e);
                }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00, :98-107): every event's vfunc_6.</summary>
    public void Clear()
    {
        held.Clear();
        map.Clear();
    }

    void Start(QuestAdditionalRewardEvent e)
    {
        if (!held.TryAdd(e.Id, e)) return;
        map[(e.Type, e.Subtype)] = e;
    }

    void Stop(QuestAdditionalRewardEvent e) => map.Remove((e.Type, e.Subtype));
}
