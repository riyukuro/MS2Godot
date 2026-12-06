using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameEventValueItemBox (commonfiles/gameeventvalue.h:156): the running GameEventItemBox events by the field they run in
/// (<c>ItemBox()->Get(fieldId)</c>, uiitemeventopenboxdialog.cpp:158). One GameEvent message adds (kinds 0 and 1: an id already held is
/// not added again), removes (2) or replaces (3).
/// </summary>
public sealed class ItemBoxEvents
{
    readonly Dictionary<int, ItemBoxEvent> byId = new();

    public int Count => byId.Count;

    /// <summary>The event that runs in the field (the one added first when two do), or null.</summary>
    public ItemBoxEvent Get(int fieldId)
    {
        foreach (var e in byId.Values)
            if (e.FieldId == fieldId) return e;
        return null;
    }

    /// <summary>Raised when an event started in a message (UIItemEventOpenBoxDialog listens for the field's own).</summary>
    public event Action<ItemBoxEvent> Started;

    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                foreach (var e in m.ItemBoxEvents)
                    if (byId.TryAdd(e.Id, e)) Started?.Invoke(e);
                break;
            case 2:
                foreach (int id in m.RemovedIds) byId.Remove(id);
                break;
            case 3:
                foreach (var e in m.ItemBoxEvents)
                {
                    byId[e.Id] = e;
                    Started?.Invoke(e);
                }
                break;
        }
    }

    public void Clear() => byId.Clear();
}
