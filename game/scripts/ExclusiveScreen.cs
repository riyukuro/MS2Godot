using System;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot;

/// <summary>
/// The exclusive full screen: the borderless window over the whole monitor (<see cref="ScreenMode"/>) with that monitor to itself,
/// in the resolution the desktop has. Only our engine on Windows with Vulkan can do it, so it is asked for by name: an engine without it
/// is one that cannot. The engine gives the monitor back when the game loses the focus, takes it again when that returns, and goes on
/// borderless when it is refused or lost, so nothing here has to follow the window. A driver can also hang or leave the screen black: each
/// time the monitor changes hands a mark on the disk says so until the game has drawn on (<see cref="ExclusiveScreenMark"/>), and a start
/// that finds one left behind goes borderless (<see cref="GiveUp"/>).
/// </summary>
public static class ExclusiveScreen
{
    static readonly StringName Supported = "window_is_exclusive_output_supported", Request = "window_request_exclusive_output",
        InUse = "window_is_exclusive_output_active";
    static bool? there;
    static bool asked;

    /// <summary>What stands in for the engine in a scene; null: the engine.</summary>
    internal static (System.Func<bool> Can, System.Action<bool> Ask, System.Func<bool> Active)? Stand;

    static bool There => there ??= OperatingSystem.IsWindows() && !Engine.IsEmbeddedInEditor() && DisplayServer.GetName() != "headless"
        && DisplayServer.Singleton is { } d && d.HasMethod(Request) && d.HasMethod(Supported) && d.HasMethod(InUse);

    /// <summary>The full screen (0); the full window (2) is one of the desktop's windows.</summary>
    public static bool Wanted(WindowRequest r) => r is { Fullscreen: true, Maximize: false };

    /// <summary>The graphics driver can on the monitor the game is on, so it is a choice.</summary>
    public static bool Offered => Stand?.Can() ?? (There && DisplayServer.Singleton.Call(Supported).AsBool());

    /// <summary>The game has the monitor to itself now.</summary>
    public static bool Active => Stand?.Active() ?? (There && DisplayServer.Singleton.Call(InUse).AsBool());

    /// <summary>Wants the monitor from now on, or no longer.</summary>
    public static void Ask(bool on)
    {
        if (!on && !asked) return;
        if (on || Active) Mark(on ? ExclusiveScreenMark.Taken : ExclusiveScreenMark.GivenBack);
        asked = on;
        if (Stand is { } s) s.Ask(on);
        else if (There) DisplayServer.Singleton.Call(Request, on);
    }

    // ---- a start or a change that did not get through ----

    public const string GivenUpText = "The exclusive full screen did not start properly last time. The game is borderless now.", BoxTag = "exclusiveScreen";
    static ExclusiveScreenMark mark;
    static bool tell;

    static ExclusiveScreenMark Marks => mark ??= new ExclusiveScreenMark(ProjectSettings.GlobalizePath("user://"), OS.GetProcessId(), CrashMarker.OwnStartTicks());

    /// <summary>The monitor is about to change hands.</summary>
    static void Mark(TimeSpan hold)
    {
        if (Stand == null && !There) return;
        try { Marks.Put(DateTime.UtcNow, hold); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { GD.PushWarning($"exclusive full screen: cannot mark the change ({e.Message})"); }
    }

    /// <summary>The game starts with it, or the player chose it and is asked whether to keep the display.</summary>
    public static void Chosen()
    {
        if (asked) Mark(ExclusiveScreenMark.Chosen);
    }

    /// <summary>The focus comes or goes, before the engine hears of it; or a setting changes the engine makes its picture anew for.</summary>
    public static void Changes(bool taken)
    {
        if (asked && (taken || Active)) Mark(taken ? ExclusiveScreenMark.Taken : ExclusiveScreenMark.GivenBack);
    }

    /// <summary>Every frame. A minimised window draws none, but the game going on is all there is to see of it.</summary>
    public static void Drawn()
    {
        if (mark is not { Set: true }) return;
        if (!mark.Drawn(DateTime.UtcNow)) return;
        GD.Print($"exclusive full screen: {(Active ? "active" : asked ? "wanted, not active" : "given back")}, the picture goes on");
    }

    /// <summary>A normal end of the game.</summary>
    public static void End() => mark?.Clear();

    /// <summary>At the start, before the window is made: true once when the last start or change with the exclusive full screen did not get
    /// through and it is still the stored mode. The game then goes borderless and says so (<see cref="TellIfGivenUp"/>).</summary>
    public static bool GiveUp(int storedMode)
    {
        if (Stand == null && !There) return false;
        bool left;
        try { left = Marks.LeftBehind(DateTime.UtcNow, CrashMarker.ProcessAlive); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { return false; }
        if (!left || storedMode != 0) return false;
        GD.Print("exclusive full screen: the last start or change with it did not get through, going borderless");
        return tell = true;
    }

    /// <summary>One line, once.</summary>
    public static MessageBoxData TellIfGivenUp()
    {
        if (!tell) return null;
        tell = false;
        var box = MessageBoxQueue.Create(0, OwnWords.Of(GivenUpText), null, BoxTag);   // OK alone
        box.Callback = (_, _) => true;
        MessageBoxQueue.Show(box);
        return box;
    }
}
