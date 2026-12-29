namespace Ms2.Ui.Touch;

/// <summary>A window with keys that several fingers hold at once, as an instrument has. Such a finger comes here and not to the mouse, which
/// is only one. The places are the stage's.</summary>
public interface IFingerKeys
{
    /// <summary>The window's keys take a mouse that stands for a finger too (a page for fingers has no mouse of its own).</summary>
    bool TakesMouse { get; }
    /// <summary>A finger came down: whether it is on a key, and is the window's until it goes.</summary>
    bool FingerDown(int finger, double x, double y);
    void FingerMove(int finger, double x, double y);
    void FingerUp(int finger);
}

/// <summary>Which keys are held, and by what: the mouse and each finger hold one at a time, and two may hold the same. A key goes down with the
/// first that comes to it and up with the last that leaves it.</summary>
public sealed class HeldKeys
{
    public const int Mouse = 0, Fingers = 11;
    readonly int[] on = new int[1 + Fingers];       // the key each of them holds, 0 for none

    public Action<int> Down = static _ => { }, Up = static _ => { };

    public static int Finger(int finger) => 1 + finger;

    public bool Holds(int key)
    {
        foreach (int k in on) if (k == key) return true;
        return false;
    }

    public bool Any { get { foreach (int k in on) if (k != 0) return true; return false; } }

    /// <summary>One of them is on another key now, or (0) on none.</summary>
    public void Set(int by, int key)
    {
        if ((uint)by >= (uint)on.Length) return;
        int before = on[by];
        if (before == key) return;
        on[by] = 0;
        if (before != 0 && !Holds(before)) Up(before);
        if (key == 0) return;
        bool first = !Holds(key);
        on[by] = key;
        if (first) Down(key);
    }

    public void LetGo() { for (int i = 0; i < on.Length; i++) Set(i, 0); }
}
