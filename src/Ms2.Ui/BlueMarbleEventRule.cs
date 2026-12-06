using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameRule's blue marble event context (the game rule's SetBlueMarbleEvent / GetBlueMarbleEvent), set by the GameEventBlueMarble
/// event of the game event list (commonfiles/gameevent.cpp:2252, OnStart: SetBlueMarbleEvent(m_d0)) and cleared by its vfunc_6
/// (:2256, SetBlueMarbleEvent(0)). <see cref="Rewards"/> is BlueMarbleEventContext::m_rewards: a map keyed by round, which
/// UIBlueMarbleGameDialog walks in key order (uibluemarblegamedialog.cpp:360, :510).
/// </summary>
public sealed class BlueMarbleEventRule
{
    readonly Dictionary<int, BlueMarbleEvent> held = new();
    BlueMarbleEvent current;

    /// <summary>The event the game rule holds, null without one.</summary>
    public BlueMarbleEvent Current => current;

    /// <summary>m_rewards in key order (the CRBMap's iteration); empty without an event. A round given twice keeps the last one (SetAt).</summary>
    public IReadOnlyList<BlueMarbleReward> Rewards
    {
        get
        {
            if (current == null) return Array.Empty<BlueMarbleReward>();
            var map = new SortedDictionary<int, BlueMarbleReward>();
            foreach (var r in current.Rewards) map[r.Round] = r;
            return map.Values.ToList();
        }
    }

    /// <summary>GameEventManagerCli::Dispatch for one GameEvent message (add, remove, update as the other holders).</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                foreach (var e in m.BlueMarbleEvents)
                    if (held.TryAdd(e.Id, e)) current = e;
                break;
            case 2:
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id)) current = null;
                break;
            case 3:
                foreach (var e in m.BlueMarbleEvents)
                {
                    if (held.Remove(e.Id)) current = null;
                    held[e.Id] = e;
                    current = e;
                }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear: every event's vfunc_6.</summary>
    public void Clear()
    {
        held.Clear();
        current = null;
    }
}
