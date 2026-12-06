using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The running game events of one kind that keep a context in the game rule (GameEventManagerCli holds events by id: kinds 0 and 1 start
/// one not held yet, 2 ends a held one, 3 ends the held one and starts the new one). <see cref="Current"/> is the context the game rule
/// answers (CGameRule::GetSnowman and the like): OnStart sets the rule's slot (SetGallery/SetSnowman, gameevent.cpp:4813/5053), so it is
/// the last one started that is still held (a kind 3 replacement counts as started), null without one.
/// </summary>
public sealed class HeldEventContexts<T> where T : class
{
    readonly Func<T, int> idOf;
    readonly List<T> held = new();

    public HeldEventContexts(Func<T, int> idOf) => this.idOf = idOf;

    public T Current => held.Count > 0 ? held[^1] : null;
    public int Count => held.Count;
    public IReadOnlyList<T> All => held;

    /// <summary>Raised after a context started or ended.</summary>
    public event Action Changed;
    /// <summary>The event's OnStart: a context started (kinds 0 and 1 for an id not held, kind 3's new one), raised once it is held.</summary>
    public event Action<T> Started;
    /// <summary>The event's vfunc_6: a held context ended (kind 2, kind 3's old one), raised once it is no longer held.</summary>
    public event Action<T> Ended;

    public void Clear()
    {
        if (held.Count == 0) return;
        held.Clear();
        Changed?.Invoke();
    }

    public void Apply(GameEventMessage m)
    {
        bool changed = false;
        switch (m.Kind)
        {
            case 0:
            case 1:
                foreach (var e in m.EventContexts.OfType<T>())
                    if (held.FindIndex(h => idOf(h) == idOf(e)) < 0) { held.Add(e); changed = true; Started?.Invoke(e); }
                break;
            case 2:
                foreach (int id in m.RemovedIds) changed |= End(id);
                break;
            case 3:
                foreach (var e in m.EventContexts.OfType<T>())
                {
                    End(idOf(e));
                    held.Add(e);
                    changed = true;
                    Started?.Invoke(e);
                }
                break;
        }
        if (changed) Changed?.Invoke();
    }

    bool End(int id)
    {
        int i = held.FindIndex(h => idOf(h) == id);
        if (i < 0) return false;
        var e = held[i];
        held.RemoveAt(i);
        Ended?.Invoke(e);
        return true;
    }
}
