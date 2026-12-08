using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameEventValueStarShop (commonfiles/gameeventvalue.cpp:1189-1200): the star shop npc of the running GameEventStarShop. The event's
/// OnStart (gameevent.cpp:5005) sets the slot to its npc and its end (vfunc_6, :5009) sets 0. The manager's Add starts a new id only,
/// Remove ends it, Update ends the old event and starts the new one (GameEvent::vfunc_7, gameeventbase.cpp:203) and Clear ends every
/// held event (GameEventManagerCli, gameeventmanagercli.cpp:98-250).
/// </summary>
public sealed class StarShopEventValue
{
    readonly Dictionary<int, StarShopEvent> held = new();

    /// <summary>GetValue (@0x140427050): the npc id, 0 with no event running.</summary>
    public int Value { get; private set; }

    /// <summary>FindNpcData of the value.</summary>
    public Func<int, bool> NpcKnown = _ => false;

    /// <summary>IsStarPointEventActive (meratmarketbasketinfo.cpp:2574): the slot names an npc the data has.</summary>
    public bool Active => Value != 0 && NpcKnown(Value);

    /// <summary>Raised after the slot was set.</summary>
    public event Action Changed;

    void Set(int value) { Value = value; Changed?.Invoke(); }

    /// <summary>One GameEvent message: kinds 0 and 1 add, 2 removes, 3 updates.</summary>
    public void Apply(GameEventMessage m)
    {
        if (m == null) return;
        switch (m.Kind)
        {
            case 0:
            case 1:
                foreach (var c in m.EventContexts)
                    if (c is StarShopEvent e && held.TryAdd(e.Id, e)) Set(e.NpcId);
                break;
            case 2:
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id)) Set(0);
                break;
            case 3:
                foreach (var c in m.EventContexts)
                    if (c is StarShopEvent e)
                    {
                        if (held.ContainsKey(e.Id)) Set(0);
                        held[e.Id] = e;
                        Set(e.NpcId);
                    }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear (gameeventmanagercli.cpp:98): every held event ended.</summary>
    public void Clear()
    {
        int n = held.Count;
        held.Clear();
        if (n > 0) Set(0);
    }
}
