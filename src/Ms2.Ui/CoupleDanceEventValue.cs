using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameEventValueCoupleDance (commonfiles/gameeventvalue.cpp, the CGameEventValueManager slot GetCoupleDance returns): the
/// CoupleDanceContext of the running GameEventCoupleDance. Get hands out the context (MS2Ptr, null with no event running); the banner
/// listener, the couple dance start packet (maxRound stages) and the event dialog read it. The list follows the manager's Add,
/// Remove, Update and Clear (GameEventManagerCli::Packet0..3, gameeventmanagercli.cpp:131-236).
/// STILL-OPEN: the event's OnStart / vfunc_6 bodies were not read; the slot is set on add and reset on remove.
/// </summary>
public sealed class CoupleDanceEventValue
{
    readonly Dictionary<int, CoupleDanceEvent> held = new();
    CoupleDanceEvent current;

    /// <summary>Get: the running context, null with none.</summary>
    public CoupleDanceEvent Get() => current;

    /// <summary>Raised after the slot was set or reset.</summary>
    public event Action Changed;

    void Start(CoupleDanceEvent e) { current = e; Changed?.Invoke(); }
    void Stop(CoupleDanceEvent e) { if (ReferenceEquals(current, e)) { current = null; Changed?.Invoke(); } }

    /// <summary>One GameEvent message: kinds 0 and 1 add, 2 removes, 3 updates.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                foreach (var e in m.CoupleDanceEvents)
                    if (held.TryAdd(e.Id, e)) Start(e);
                break;
            case 2:
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id, out var gone)) Stop(gone);
                break;
            case 3:
                foreach (var e in m.CoupleDanceEvents)
                {
                    if (held.TryGetValue(e.Id, out var prev)) Stop(prev);
                    held[e.Id] = e;
                    Start(e);
                }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear: every held event stopped, the list emptied.</summary>
    public void Clear()
    {
        var gone = new List<CoupleDanceEvent>(held.Values);
        held.Clear();
        foreach (var e in gone) Stop(e);
    }
}
