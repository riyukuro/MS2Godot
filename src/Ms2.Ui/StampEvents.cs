using System;
using System.Collections.Generic;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameRule's stamp events (m_b68, gamerule.cpp:2152-2191), set by the GameEventStampEvent and GameEventStampEventChar events of the
/// game event list (GameEventManagerCli): OnStart adds the context under its attend table key (AddStampEvent @0x14047c8e0, a repeated key
/// replaces), vfunc_6 takes its key off (RemoveStampEvent @0x14047c990). GetStampEvent (@0x14047ca40) picks the one the stamp event
/// dialog and the event missions use: key 10001 or 10002 when the attend table's flag of that kind is set, else key 0, else the first
/// context whose key is 0 or whose flag is set.
/// </summary>
public sealed class StampEvents
{
    readonly Dictionary<int, StampEventEvent> held = new();
    readonly Dictionary<int, StampEventEvent> byKey = new();
    /// <summary>The held keys in the order they went in (a replaced key keeps its place): m_b68's walk order comes from it.</summary>
    readonly List<int> order = new();

    /// <summary>GameEventManagerCli::Dispatch for one GameEvent message: kinds 0 and 1 add (an id already held is skipped), 2 removes
    /// a held id, 3 runs the held event's vfunc_6 and then OnStart.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                foreach (var e in m.StampEvents) Start(e);
                break;
            case 2:
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id, out var e)) Stop(e);
                break;
            case 3:
                foreach (var e in m.StampEvents)
                {
                    if (held.Remove(e.Id, out var old)) Stop(old);
                    Start(e);
                }
                break;
        }
    }

    void Start(StampEventEvent e)
    {
        if (held.ContainsKey(e.Id)) return;
        held[e.Id] = e;
        if (!byKey.ContainsKey(e.Key)) order.Add(e.Key);
        byKey[e.Key] = e;
    }

    void Stop(StampEventEvent e)
    {
        if (byKey.Remove(e.Key)) order.Remove(e.Key);
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00): every event's vfunc_6.</summary>
    public void Clear()
    {
        held.Clear();
        byKey.Clear();
        order.Clear();
    }

    /// <summary>CGameRule::GetStampEvent: <paramref name="flag"/> is the attend table's FUN_140482280(key, false), the event user value
    /// flag of a key. Null when no event qualifies. The last walk goes in m_b68's CAtlMap order (GetStartPosition / GetNext:
    /// bins of key % 17 in order, each newest first), not by key.</summary>
    public StampEventEvent Get(Func<int, bool> flag)
    {
        if (byKey.TryGetValue(10001, out var e) && flag(10001)) return e;
        if (byKey.TryGetValue(10002, out e) && flag(10002)) return e;
        if (byKey.TryGetValue(0, out e)) return e;
        if (order.Count == 0) return null;
        foreach (int key in Ms2.Quest.FieldMeta.AtlMapOrder(order))
        {
            if (key != 0 && !flag(key)) continue;
            return byKey[key];
        }
        return null;
    }

    /// <summary>StampEventContext::HasStamp (@0x1403fd660, gameeventcontext.cpp:698): whether a stamp of the event is the quest's.</summary>
    public static bool HasStamp(StampEventEvent e, int questId)
    {
        foreach (var s in e.Stamps)
            if (s.Quest == questId) return true;
        return false;
    }

    /// <summary>StampEventContext::GetStampFlag (@0x1403fd5a0): 1 or 0 for the special flag of the quest's stamp, -1 when it has none.</summary>
    public static int GetStampFlag(StampEventEvent e, int questId)
    {
        foreach (var s in e.Stamps)
            if (s.Quest == questId) return s.Special ? 1 : 0;
        return -1;
    }
}
