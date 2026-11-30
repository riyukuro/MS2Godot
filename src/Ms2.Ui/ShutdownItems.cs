using System.Collections.Generic;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameEventValueManager's ShutdownFunctionItem (CShutdownEventFunctionItem @0x1407d0bd0, shopeventmanager.cpp:368-400) and
/// ShutdownSkillItem (CShutdownEventKeyCountMapUInt, cshutdownevent.h) item ids, set by the GameEventShutdownFunctionItem and
/// GameEventShutdownSkillItem events of the game event list (GameEventManagerCli, gameeventmanagercli.cpp). An item id is shut
/// down while its count is not zero: OnStart adds one for each id of the event (gameevent.cpp:4402, :4437), vfunc_6 takes one off
/// (:4410, :4458). Function items refuse their use with notice 0x2f7 (unit_140d1ae30_itemfunctiondispatch.cpp:500-504); item skills
/// refuse the cast with 0x2f7 (MyPC::FUN_141525580, mypc.cpp:2499-2511).
/// STILL-OPEN: an update (kind 3) that gives a shutdown event's id to an event of another type runs the old event's vfunc_6 in the
/// client; the message keeps only these two types' entries, so the old counts stay here.
/// </summary>
public sealed class ShutdownItems
{
    readonly Dictionary<int, ShutdownItemEvent> held = new();
    readonly Dictionary<int, int> function = new(), skill = new();

    /// <summary>CShutdownEventFunctionItem::IsShutdown (:394): the item id has a count.</summary>
    public bool IsFunctionShutdown(int itemId) => function.ContainsKey(itemId);

    /// <summary>Unk_MyPCItemCools::IsItemOnCooldown (mypc.cpp:2420): the item id is in the skill item map.</summary>
    public bool IsSkillShutdown(int itemId) => skill.ContainsKey(itemId);

    /// <summary>GameEventManagerCli::Dispatch for one GameEvent message.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                // Add (@0x140ceb730, :211-220): an id already held is not added again, else OnStart
                foreach (var e in m.ShutdownItemEvents) Start(e);
                break;
            case 2:
                // Packet2 (@0x140ceb2a0): a held id's Remove (:223-233), vfunc_6
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id, out var e)) Stop(e);
                break;
            case 3:
                // Update (@0x140ceba50, :236-242): the held event's vfunc_6, then OnStart
                foreach (var e in m.ShutdownItemEvents)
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
        function.Clear();
        skill.Clear();
    }

    void Start(ShutdownItemEvent e)
    {
        if (!held.TryAdd(e.Id, e)) return;
        var map = e.Skill ? skill : function;
        foreach (int id in Distinct(e)) map[id] = map.GetValueOrDefault(id) + 1;   // m_d0 is a set: each id once
    }

    void Stop(ShutdownItemEvent e)
    {
        var map = e.Skill ? skill : function;
        foreach (int id in Distinct(e))
        {
            if (!map.TryGetValue(id, out int count)) continue;
            if (count < 2) map.Remove(id); else map[id] = count - 1;
        }
    }

    static IEnumerable<int> Distinct(ShutdownItemEvent e) => new SortedSet<int>(e.ItemIds);
}
