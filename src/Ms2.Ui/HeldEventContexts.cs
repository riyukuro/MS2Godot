using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The running game events of one kind that keep a context in the game rule (GameEventManagerCli holds events by id: kinds 0 and 1 start
/// one not held yet, 2 ends a held one, 3 ends the held one and starts the new one). <see cref="Current"/> is the context the game rule
/// answers (CGameRule::GetSnowman and the like): the first one started that is still held, null without one.
/// </summary>
public sealed class HeldEventContexts<T> where T : class
{
    readonly Func<T, int> idOf;
    readonly List<T> held = new();

    public HeldEventContexts(Func<T, int> idOf) => this.idOf = idOf;

    public T Current => held.Count > 0 ? held[0] : null;
    public int Count => held.Count;
    public IReadOnlyList<T> All => held;

    /// <summary>Raised after a context started or ended.</summary>
    public event Action Changed;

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
                    if (held.FindIndex(h => idOf(h) == idOf(e)) < 0) { held.Add(e); changed = true; }
                break;
            case 2:
                foreach (int id in m.RemovedIds) changed |= held.RemoveAll(h => idOf(h) == id) > 0;
                break;
            case 3:
                foreach (var e in m.EventContexts.OfType<T>())
                {
                    held.RemoveAll(h => idOf(h) == idOf(e));
                    held.Add(e);
                    changed = true;
                }
                break;
        }
        if (changed) Changed?.Invoke();
    }
}
