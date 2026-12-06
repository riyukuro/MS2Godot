using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameEventValueItemBox (commonfiles/gameeventvalue.h:156): the running GameEventItemBox events by the field they run in
/// (<c>ItemBox()->Get(fieldId)</c>, uiitemeventopenboxdialog.cpp:158). The table is a map by field id: Add refuses a field it already
/// holds and Remove erases the field's entry (Get/Add/Remove @0x140424580/0x1404246b0/0x1404247e0, gameeventvalue.cpp:706-737).
/// GameEventManagerCli holds the events by id: kinds 0 and 1 start one not held yet, 2 ends a held one, 3 ends the held one and
/// starts the new one. GameEventItemBox's start adds itself and remembers whether that worked; its end removes only then
/// (OnStart @0x1403caad0 / vfunc_6 @0x1403cab70, gameevent.cpp:4237-4251).
/// </summary>
public sealed class ItemBoxEvents
{
    readonly Dictionary<int, (ItemBoxEvent E, bool Added)> held = new();
    readonly Dictionary<int, ItemBoxEvent> byField = new();

    public int Count => byField.Count;

    /// <summary>The event that runs in the field (the first started one when two share it), or null.</summary>
    public ItemBoxEvent Get(int fieldId) => byField.TryGetValue(fieldId, out var e) ? e : null;

    /// <summary>Raised when an event started in a message (OnStart then calls UIItemEventOpenBoxDialog's FUN_140e48050).</summary>
    public event Action<ItemBoxEvent> Started;

    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                foreach (var e in m.ItemBoxEvents)
                    if (!held.ContainsKey(e.Id)) Start(e);
                break;
            case 2:
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id, out var h)) Stop(h);
                break;
            case 3:
                foreach (var e in m.ItemBoxEvents)
                {
                    if (held.Remove(e.Id, out var old)) Stop(old);
                    Start(e);
                }
                break;
        }
    }

    void Start(ItemBoxEvent e)
    {
        bool added = byField.TryAdd(e.FieldId, e);
        held[e.Id] = (e, added);
        Started?.Invoke(e);
    }

    void Stop((ItemBoxEvent E, bool Added) h)
    {
        if (h.Added) byField.Remove(h.E.FieldId);
    }

    public void Clear()
    {
        held.Clear();
        byField.Clear();
    }
}
