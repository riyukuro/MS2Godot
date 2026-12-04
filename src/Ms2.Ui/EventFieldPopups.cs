using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The GameEventEventFieldPopup events of the game event list (GameEventManagerCli, gameeventmanagercli.cpp) and the field
/// CUIService keeps for them (SetEventFieldPopup / GetEventFieldPopup). OnStart (@0x140ce2c50) keeps the event's field, closes
/// the enter dialog (0x4f00) when it is open, gives it the field and opens it; vfunc_6 (@0x140ce2cd0) keeps 0 and closes the
/// dialog. The host opens and closes the dialog from <see cref="Started"/> and <see cref="Ended"/>.
/// </summary>
public sealed class EventFieldPopups
{
    readonly HashSet<int> ids = new();

    /// <summary>CUIService's event field (GetEventFieldPopup): the last started event's field, 0 with none.</summary>
    public int FieldId { get; private set; }

    /// <summary>OnStart: the dialog is closed when open, given the field and opened.</summary>
    public event Action<int> Started;
    /// <summary>vfunc_6: the dialog is closed when open.</summary>
    public event Action Ended;

    /// <summary>GameEventManagerCli::Dispatch for one GameEvent message.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                // Add (@0x140ceb730, :211-220): an id already held is not added again; else OnStart
                foreach (var e in m.EventFieldPopupEvents)
                    if (ids.Add(e.Id)) Start(e.FieldId);
                break;
            case 2:
                // Packet2 (@0x140ceb2a0): a held id's Remove (:223-233), vfunc_6
                foreach (int id in m.RemovedIds)
                    if (ids.Remove(id)) End();
                break;
            case 3:
                // Update (@0x140ceba50, :236-242): the held event's vfunc_6, then OnStart
                foreach (var e in m.EventFieldPopupEvents)
                {
                    if (!ids.Add(e.Id)) End();
                    Start(e.FieldId);
                }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00, :98-107): every held event's vfunc_6.</summary>
    public void Clear()
    {
        bool any = ids.Count > 0;
        ids.Clear();
        if (any) End();
    }

    void Start(int fieldId)
    {
        FieldId = fieldId;
        Started?.Invoke(fieldId);
    }

    void End()
    {
        FieldId = 0;
        Ended?.Invoke();
    }
}
