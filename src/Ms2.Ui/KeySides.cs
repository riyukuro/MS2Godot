namespace Ms2.Ui;

/// <summary>
/// The held state of the keys the client tells apart by side: Left and Right Ctrl, Shift, Alt and Windows
/// (<see cref="KeyboardKeys.OtherSideOf"/>). NiInputKeyboard::KeyIsDown reads each id on its own, so a binding on one side is
/// not held while only the other side is down; the engine's held query knows only the physical key, which both sides share.
/// The key events carry the side, so the sides are kept here from them: one flag per keyboard id, no allocation after
/// construction.
/// </summary>
public sealed class KeySides
{
    readonly bool[] down = new bool[KeyboardKeys.Count];

    /// <summary>A key event that names its side: <paramref name="id"/> is that side's id. An id that is no side of a pair is
    /// left alone (its held state is the engine's).</summary>
    public void Set(int id, bool pressed)
    {
        if (KeyboardKeys.OtherSideOf(id) != 0) down[id] = pressed;
    }

    /// <summary>The window lost the focus or the reader left: the releases may go elsewhere, so no side stays held.</summary>
    public void Clear() => System.Array.Clear(down);

    /// <summary>The side's own flag only: pressed by an event that named this side and not released since.</summary>
    public bool Pressed(int id) => (uint)id < (uint)down.Length && down[id];

    /// <summary>
    /// Key <paramref name="id"/> is held, given the engine's held state of its physical key. A key that is no side of a pair reads
    /// that state as it is. A side reads its own flag once an event of either side named one. With no side seen (a platform that
    /// names none, a key held from before the window had the focus) it reads the physical state, as both sides did before.
    /// </summary>
    public bool IsDown(int id, bool physicalDown)
    {
        int other = KeyboardKeys.OtherSideOf(id);
        if (other == 0) return physicalDown;
        return down[id] || down[other] ? down[id] : physicalDown;
    }
}
