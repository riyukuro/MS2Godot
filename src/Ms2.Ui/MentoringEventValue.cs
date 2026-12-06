using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameEventValueMentoring (the CGameEventValueManager slot at +0x448, commonfiles/gameeventvalue.cpp:836-880): the
/// MentoringContext of the running GameEventReturnUser. GameEventReturnUser::OnStart (@0x14041cda0, gameeventreturnuser.cpp:70)
/// sets it when the context's mentoring id is above 0; vfunc_6 (@0x14041ce30, :77) resets it under the same check. The manager runs
/// OnStart from Add (GameEventManagerCli::Add @0x140ceb730, only for an id not held yet), vfunc_6 from Remove (@0x140ceb880) and
/// Clear (@0x140ceac00), and Update (@0x140ceba50) runs GameEvent::vfunc_7 (@0x1402e2220, gameeventbase.cpp:203): vfunc_6 on the
/// event held before, then OnStart on the new one.
/// </summary>
public sealed class MentoringEventValue
{
    readonly Dictionary<int, MentoringEvent> held = new();
    MentoringEvent current;

    /// <summary>GetId (@0x140424de0): the mentoring id, 0 with no context.</summary>
    public int Id => current?.MentoringId ?? 0;
    /// <summary>GetBeginTime (@0x140424e60): 0 with no context.</summary>
    public long BeginTime => current?.Begin ?? 0;
    /// <summary>GetEndTime (@0x140424e20): 0 with no context.</summary>
    public long EndTime => current?.End ?? 0;
    /// <summary>GetIds (@0x140424ed0): the context's quest ids, empty with no context.</summary>
    public IReadOnlyList<uint> Ids => current?.QuestIds ?? Array.Empty<uint>();
    /// <summary>HasId (@0x140424f20).</summary>
    public bool HasId(uint id)
    {
        if (current == null) return false;
        foreach (uint q in current.QuestIds) if (q == id) return true;
        return false;
    }

    /// <summary>Raised after the slot was set or reset.</summary>
    public event Action Changed;

    void Start(MentoringEvent e) { if (e.MentoringId > 0) { current = e; Changed?.Invoke(); } }
    void Stop(MentoringEvent e) { if (e.MentoringId > 0) { current = null; Changed?.Invoke(); } }

    /// <summary>One GameEvent message: kinds 0 and 1 add, 2 removes, 3 updates (GameEventManagerCli::Packet0..3, gameeventmanagercli.cpp:131-236).</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                foreach (var e in m.MentoringEvents)
                    if (held.TryAdd(e.Id, e)) Start(e);
                break;
            case 2:
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id, out var gone)) Stop(gone);
                break;
            case 3:
                foreach (var e in m.MentoringEvents)
                {
                    if (held.TryGetValue(e.Id, out var prev)) Stop(prev);
                    held[e.Id] = e;
                    Start(e);
                }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00): vfunc_6 on every held event, then the list empties.</summary>
    public void Clear()
    {
        var gone = new List<MentoringEvent>(held.Values);
        held.Clear();
        foreach (var e in gone) Stop(e);
    }
}
