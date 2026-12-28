using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/stuck_keys.tscn, no game data) of the keys the engine still holds after the focus went and came
/// (<see cref="StuckKeys"/>), with a stand-in for the keyboard: a key and a mouse button whose release went to the other program are
/// let go, with their release events; one the player holds stays; nothing is let go without a change of the focus. Quits 0 when all hold, else 1.
/// On Windows with --watch it does nothing but say each change of the held keys, of the focus and of the window's place until so
/// many seconds after the start, for a look at the real keys; --slow makes each frame that many ms long, --as-before leaves the keys as the engine has them, --mode f, w or m is the screen mode.
/// </summary>
public partial class StuckKeysCheck : Node
{
    readonly HashSet<int> down = new();
    readonly List<string> released = new();
    int fails, slow;
    double watch;
    string last;

    void Check(bool ok, string what) { if (!ok) { fails++; GD.PrintErr("stuck keys: FAIL " + what); } }
    async Task Rest(int frames) { for (int i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    static void Press(Key key, KeyLocation side = KeyLocation.Unspecified)
        => Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Location = side, Pressed = true });

    void Focus(int what) => GetTree().Root.PropagateNotification(what);

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: false } k) released.Add($"{k.PhysicalKeycode} {k.Location}");
        if (e is InputEventMouseButton { Pressed: false } b) released.Add($"{b.ButtonIndex}");
    }

    public override async void _Ready()
    {
        var a = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < a.Length; i++)
        {
            if (a[i] == "--watch") watch = double.Parse(a[i + 1]);
            if (a[i] == "--slow") slow = int.Parse(a[i + 1]);
            if (a[i] == "--mode") ScreenMode.ApplyRequest(new Ms2.Formats.Options.WindowRequest(a[i + 1] == "f", a[i + 1] == "m", 1280, 720));
        }
        bool before = Array.IndexOf(a, "--as-before") >= 0;
        if (before) StuckKeys.Down = null;
        if (watch > 0) return;
        SetProcess(false);
        var real = StuckKeys.Down;
        try { await Run(before); }
        catch (Exception e) { Check(false, e.ToString()); }
        StuckKeys.Down = real;
        GD.Print(fails == 0 ? "stuck keys: PASS" : $"stuck keys: FAIL ({fails})");
        GetTree().Quit(fails == 0 ? 0 : 1);
    }

    async Task Run(bool before)
    {
        // off Windows the stand-in gets the scan codes, on Windows the virtual keys
        int d = OperatingSystem.IsWindows() ? 'D' : 0x20, alt = OperatingSystem.IsWindows() ? 0xa4 : 0x38;
        if (!before) StuckKeys.Down = down.Contains;
        await Rest(5);

        // the focus goes, and the Alt pressed in the same frame is read after it; D is really held, the right button went up elsewhere
        down.Add(d);
        Focus((int)NotificationApplicationFocusOut);
        Focus((int)NotificationApplicationFocusIn);
        Press(Key.Alt, KeyLocation.Left);
        Press(Key.D);
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true });
        Input.FlushBufferedEvents();
        Check(Input.IsPhysicalKeyPressed(Key.Alt) && Input.IsMouseButtonPressed(MouseButton.Right), "the stand-in presses did not arrive");
        await Rest(4);
        Check(!Input.IsPhysicalKeyPressed(Key.Alt), "Alt stayed pressed");
        Check(!Input.IsKeyPressed(Key.Alt), "Alt stayed pressed by its key code");
        Check(!Input.IsMouseButtonPressed(MouseButton.Right), "the right button stayed pressed");
        Check(Input.IsPhysicalKeyPressed(Key.D), "D was let go, and the player holds it");
        Check(string.Join(", ", released) == "Alt Left, Alt Right, Right", $"the release events were: {string.Join(", ", released)}");

        // D goes up while the focus is away
        down.Clear();
        Focus((int)NotificationWMWindowFocusIn);
        await Rest(4);
        Check(!Input.IsPhysicalKeyPressed(Key.D), "D stayed pressed");

        // back within one long frame: no message of the focus comes; the keys that lead away are let go all the same, unless they are held
        Press(Key.Alt, KeyLocation.Right);
        Press(Key.Meta, KeyLocation.Left);
        await Rest(3);
        Check(!Input.IsPhysicalKeyPressed(Key.Alt) && !Input.IsPhysicalKeyPressed(Key.Meta), "Alt or the Windows key stayed pressed without a message of the focus");
        down.Add(alt);
        Press(Key.Alt, KeyLocation.Left);
        await Rest(8);
        Check(Input.IsPhysicalKeyPressed(Key.Alt), "Alt was let go, and the player holds it");
        down.Clear();
        await Rest(3);
        Check(!Input.IsPhysicalKeyPressed(Key.Alt), "Alt stayed pressed after the player let go");

        // without a change of the focus nobody asks for the others: keys that come from elsewhere (the touch buttons, a check) stay
        Press(Key.F);
        await Rest(8);
        Check(Input.IsPhysicalKeyPressed(Key.F), "F was let go without a change of the focus");
    }

    int news;
    public override void _Notification(int what)
    {
        if (what is (int)NotificationApplicationFocusIn or (int)NotificationApplicationFocusOut or (int)NotificationWMWindowFocusIn or (int)NotificationWMWindowFocusOut) news++;
    }

    public override void _Process(double delta)
    {
        if (watch <= 0) return;
        if (slow > 0) OS.DelayMsec(slow);
        var held = new List<string>();
        foreach (var key in new[] { Key.Alt, Key.Tab, Key.Meta, Key.Shift, Key.Ctrl, Key.D, Key.S, Key.Escape }) if (Input.IsPhysicalKeyPressed(key)) held.Add(key.ToString());
        foreach (var b in new[] { MouseButton.Left, MouseButton.Right, MouseButton.Middle }) if (Input.IsMouseButtonPressed(b)) held.Add("mouse " + b);
        string now = $"held [{string.Join(' ', held)}] focus {DisplayServer.WindowIsFocused()} top-most {OperatingSystem.IsWindows() && WindowOrder.TopMostNow} {DisplayServer.WindowGetMode()} focus messages {news}";
        if (now != last) GD.Print($"stuck keys: {DateTime.Now:HH:mm:ss.fff} {last = now}");
        if (Time.GetTicksMsec() > watch * 1000) GetTree().Quit();      // not the frame steps: a long frame has a short one
    }
}
