using Ms2.Net.Extended;

namespace Ms2.Ui.Extended;

/// <summary>
/// The channels the server has named for the players of the field (<see cref="GhostTagMessage"/>), by object id. A name tag asks for its
/// player's channel when it is made and is told when it changes. The book is emptied by a new field and by a player's leaving.
/// </summary>
public sealed class GhostTagBook
{
    /// <summary>More players than a field holds: a body naming one more is dropped, so the book's memory has a bound.</summary>
    public const int Most = 4096;

    readonly Dictionary<int, int> channels = new();

    /// <summary>A player's channel was set or dropped, by object id.</summary>
    public event Action<int> Changed;

    public int Count => channels.Count;

    /// <summary>The channel of a player; 0 when the server has named none.</summary>
    public int ChannelOf(int objectId) => channels.GetValueOrDefault(objectId);

    public void Apply(GhostTagMessage m)
    {
        if (channels.TryGetValue(m.ObjectId, out var was) ? was == m.Channel : channels.Count >= Most) return;
        channels[m.ObjectId] = m.Channel;
        Changed?.Invoke(m.ObjectId);
    }

    /// <summary>A player left the field.</summary>
    public void Forget(int objectId)
    {
        if (channels.Remove(objectId)) Changed?.Invoke(objectId);
    }

    /// <summary>A new field: nobody is named yet. The tags of the field before are gone with it.</summary>
    public void Clear() => channels.Clear();
}
