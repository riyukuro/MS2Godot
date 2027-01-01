namespace Ms2.Ui;

/// <summary>
/// The keys whose press an own combination took (Ctrl+Z as the undo while building): the key itself may be bound to something
/// that reads it held each frame (moving, jumping, talking), and none of that is meant. Such a key reads as up until it is let
/// go, in whatever order the fingers leave the keys. One flag per keyboard id, no allocation after construction.
/// </summary>
public sealed class TakenKeys
{
    readonly bool[] taken = new bool[KeyboardKeys.Count];

    /// <summary>The press of key <paramref name="id"/> was used up. An id that is no keyboard key is left alone.</summary>
    public void Take(int id)
    {
        if ((uint)id < (uint)taken.Length) taken[id] = true;
    }

    /// <summary>A new press or the release of the key: from here on it reads as it is.</summary>
    public void Release(int id)
    {
        if ((uint)id < (uint)taken.Length) taken[id] = false;
    }

    /// <summary>The window lost the focus or the reader left: the releases may go elsewhere.</summary>
    public void Clear() => System.Array.Clear(taken);

    public bool IsTaken(int id) => (uint)id < (uint)taken.Length && taken[id];
}
