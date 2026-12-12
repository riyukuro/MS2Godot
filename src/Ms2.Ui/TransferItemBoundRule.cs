using System.Collections.Generic;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameRule::m_transferItemBound (+0xa9c, commonfiles/gamerule.h:495, false at construction, gamerule.cpp:393) as
/// GameEventManagerCli sets it from GameEventTransferItemBound (commonfiles/gameevent.cpp:3788-3836): OnStart writes the
/// event's m_d0, vfunc_6 writes !m_d0, so the last write wins. Its reader is Unk_InventoryAccount::FUN_140a6a0d0
/// (@0x140a6a0d0, inventory.cpp:1899), the account-wide skin rule of Unk_Inventory::FUN_140a66200 (inventory.cpp:1673) and the
/// store slot (storeslot.cpp:441).
/// <para>The manager keys its events by id across every type; this holder only sees this type.</para>
/// </summary>
public sealed class TransferItemBoundRule
{
    readonly Dictionary<int, bool> events = new();
    readonly List<int> order = new();

    /// <summary>FUN_140a6a0d0: the game rule's flag.</summary>
    public bool Bound { get; private set; }

    /// <summary>GameEventManagerCli::Dispatch for one GameEvent message.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                // Add (@0x140ceb730): an id already held is not added again; else OnStart
                foreach (var e in m.TransferItemBoundEvents)
                {
                    if (!events.TryAdd(e.Id, e.Bound)) continue;
                    order.Add(e.Id);
                    Bound = e.Bound;
                }
                break;
            case 2:
                // Remove (@0x140ceb880): a held id's vfunc_6
                foreach (int id in m.RemovedIds)
                {
                    if (!events.Remove(id, out bool held)) continue;
                    order.Remove(id);
                    Bound = !held;
                }
                break;
            case 3:
                // Update (@0x140ceba50): GameEvent::vfunc_7 (0x1402e2220), the held event's vfunc_6, then the new one's OnStart
                foreach (var e in m.TransferItemBoundEvents)
                {
                    if (events.ContainsKey(e.Id)) Bound = !events[e.Id];
                    else order.Add(e.Id);
                    events[e.Id] = e.Bound;
                    Bound = e.Bound;
                }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00): every held event's vfunc_6. STILL-OPEN: the client walks its
    /// CAtlMap's order; with more than one event held the last write here is the newest event's.</summary>
    public void Clear()
    {
        foreach (int id in order) Bound = !events[id];
        events.Clear();
        order.Clear();
    }
}
