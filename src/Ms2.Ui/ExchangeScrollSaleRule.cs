using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameEventValueExchangeScrollSale (gameeventvalue.cpp:1578-1601), the exchange scroll sale rates by row id, as
/// GameEventManagerCli (gameeventmanagercli.cpp) fills them from GameEventExchangeScrollSale (gameevent.cpp:6313-6358): OnStart
/// sets the event's rate on each of its ids (Set @0x140428bf0, SetAt: the last set wins), vfunc_6 removes each id (Remove
/// @0x140428c60), and <see cref="Rate"/> is Get (@0x140428cb0): the id's rate, 0 with none.
/// <para>The manager keys its events by id across every type; this holder only sees this type, so an id it shares with another
/// type's event is not skipped or replaced as in the client.</para>
/// </summary>
public sealed class ExchangeScrollSaleRule
{
    readonly Dictionary<int, IReadOnlyList<int>> events = new();
    readonly Dictionary<int, int> rates = new();

    /// <summary>Get: the sale rate (per 10000) of an exchange scroll row id, 0 with none.</summary>
    public int Rate(int id) => rates.TryGetValue(id, out int r) ? r : 0;

    /// <summary>GameEventManagerCli::Dispatch (:77-95) for one GameEvent message.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                // Add (@0x140ceb730, :211-220): an id already held is not added again; else OnStart
                foreach (var e in m.ExchangeScrollSaleEvents)
                    if (events.TryAdd(e.Id, e.Ids)) Start(e);
                break;
            case 2:
                // Remove (@0x140ceb2a0, :223-233): a held id's vfunc_6
                foreach (int id in m.RemovedIds)
                    if (events.Remove(id, out var ids)) Stop(ids);
                break;
            case 3:
                // Update (@0x140ceba50, :236-242): the held event's vfunc_6, then OnStart
                foreach (var e in m.ExchangeScrollSaleEvents)
                {
                    if (events.Remove(e.Id, out var old)) Stop(old);
                    events[e.Id] = e.Ids;
                    Start(e);
                }
                break;
        }
    }

    void Start(ExchangeScrollSaleEvent e)
    {
        foreach (int id in e.Ids) rates[id] = e.Rate;
    }

    void Stop(IReadOnlyList<int> ids)
    {
        foreach (int id in ids) rates.Remove(id);
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00, :98-107): every event's vfunc_6.</summary>
    public void Clear()
    {
        events.Clear();
        rates.Clear();
    }
}
