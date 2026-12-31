namespace Ms2.Ui.Touch;

/// <summary>One action that keys and fingers hold together: it goes down with the first of them and up with the last.</summary>
public sealed class KeyHold
{
    public const int Fingers = 16;
    uint by;

    public Action<bool> Changed = static _ => { };
    public bool Held => by != 0;

    /// <summary>What holds it: a finger, or one of the keys the action has.</summary>
    public static int Finger(int finger) => finger;
    public static int Key(int index) => Fingers + index;

    public void Set(int who, bool down)
    {
        if ((uint)who >= 32) return;
        bool was = Held;
        by = down ? by | 1u << who : by & ~(1u << who);
        if (was != Held) Changed(Held);
    }

    public void LetGo()
    {
        if (!Held) return;
        by = 0;
        Changed(false);
    }
}

/// <summary>Which keys went down and came up since the last frame, for a window that asks once a frame.</summary>
public sealed class KeyEdges(int keys)
{
    readonly bool[] pressed = new bool[keys], released = new bool[keys];
    bool any;

    public bool Pressed(int key) => (uint)key < (uint)pressed.Length && pressed[key];
    public bool Released(int key) => (uint)key < (uint)released.Length && released[key];

    public void Down(int key)
    {
        if ((uint)key >= (uint)pressed.Length) return;
        // let go and struck again within one frame: it is held at the frame's end
        (pressed[key], released[key], any) = (true, false, true);
    }

    public void Up(int key)
    {
        if ((uint)key < (uint)released.Length) released[key] = any = true;
    }

    public void Clear()
    {
        if (!any) return;
        Array.Clear(pressed);
        Array.Clear(released);
        any = false;
    }
}
