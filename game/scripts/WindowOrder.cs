using System.Runtime.InteropServices;
using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot;

/// <summary>
/// The game window's place among the other programs' windows on Windows (<see cref="ScreenModes.Stack"/>). The engine's own
/// always-on-top flag is not used for it: setting or clearing it goes through SetWindowPos with the frame changed and without
/// SWP_NOACTIVATE (_update_window_style, display_server_windows.cpp), which puts the window before the program the player just
/// went to and asks for the focus back. The flag keeps saying what the screen mode wants (<see cref="WindowPlan.TopMost"/>);
/// here only the order changes, never the style, the size or the focus, so the engine's window state stays as it is.
/// </summary>
public static class WindowOrder
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtrW(IntPtr window, int index);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint which);
    [DllImport("user32.dll")] static extern int IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern int IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern int IsZoomed(IntPtr window);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern unsafe int GetClassNameW(IntPtr window, char* name, int length);
    [DllImport("user32.dll")] static extern int SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    const int GwlExStyle = -20, WsExTopMost = 8, SmXVirtualScreen = 76, SmYVirtualScreen = 77;
    const uint GaRootOwner = 3, SwpNoSize = 1, SwpNoMove = 2, SwpNoZOrder = 4, SwpNoActivate = 0x10, SwpNoOwnerZOrder = 0x200;
    static readonly IntPtr HwndTopMost = -1, HwndNoTopMost = -2;

    static IntPtr Handle => (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
    static bool IsTopMost(IntPtr window) => (GetWindowLongPtrW(window, GwlExStyle).ToInt64() & WsExTopMost) != 0;

    /// <summary>Whether the game's window is above all ordinary windows now, whatever the engine's flag says.</summary>
    public static bool TopMostNow => IsTopMost(Handle);

    /// <summary>Whether a window of the game has the focus; null while no window has it (between two programs, a locked screen).</summary>
    public static bool? Active => Owner(GetForegroundWindow());

    static bool? Owner(IntPtr front)
    {
        if (front == IntPtr.Zero) return null;
        GetWindowThreadProcessId(front, out uint process);
        return process == (uint)System.Environment.ProcessId;
    }

    /// <summary>Brings the window's place in line with the focus; nothing is called on it when it already is.</summary>
    /// <param name="restyled">The engine has just changed the window's style, which puts it before all ordinary windows.</param>
    public static void Follow(bool topMost, bool restyled = false)
    {
        var window = Handle;
        var front = GetForegroundWindow();
        var step = ScreenModes.Stack(topMost, Owner(front), IsTopMost(window), restyled, front != IntPtr.Zero && Ordinary(front));
        if (step == WindowStep.Stay) return;
        var after = step switch { WindowStep.TopMost => HwndTopMost, WindowStep.BehindActive => Lowest(front), _ => HwndNoTopMost };
        SetWindowPos(window, after, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
    }

    /// <summary>The program's window under its dialogs: right behind a dialog the game would lie between it and its program.</summary>
    static IntPtr Lowest(IntPtr front)
    {
        var owner = GetAncestor(front, GaRootOwner);
        return owner != IntPtr.Zero && IsWindowVisible(owner) != 0 && IsIconic(owner) == 0 ? owner : front;
    }

    /// <summary>Not an always-on-top window (the task bar, the Start menu, the Alt+Tab list) and not the desktop, which lies
    /// under every window: behind it the game could not be seen.</summary>
    static unsafe bool Ordinary(IntPtr front)
    {
        if (IsTopMost(front)) return false;
        char* name = stackalloc char[16];
        var cls = new ReadOnlySpan<char>(name, GetClassNameW(front, name, 16));
        return !cls.SequenceEqual("Progman") && !cls.SequenceEqual("WorkerW");
    }

    /// <summary>Moves and sizes the window without a style change, a change of order or the focus; <paramref name="rect"/> in the
    /// engine's screen coordinates, which start at the desktop's top left corner. False for a maximized or minimized window.</summary>
    public static bool Place(Rect2I rect)
    {
        var window = Handle;
        if (IsZoomed(window) != 0 || IsIconic(window) != 0) return false;
        return SetWindowPos(window, IntPtr.Zero, rect.Position.X + GetSystemMetrics(SmXVirtualScreen), rect.Position.Y + GetSystemMetrics(SmYVirtualScreen),
            rect.Size.X, rect.Size.Y, SwpNoZOrder | SwpNoActivate | SwpNoOwnerZOrder) != 0;
    }
}
