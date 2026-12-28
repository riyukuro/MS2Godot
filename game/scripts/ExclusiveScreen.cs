using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot;

/// <summary>
/// The exclusive full screen: the borderless window over the whole monitor (<see cref="ScreenMode"/>) with that monitor to itself,
/// in the resolution the desktop has. Only our engine on Windows with Vulkan can do it, so it is asked for by name: an engine without it
/// is one that cannot. The engine gives the monitor back when the game loses the focus, takes it again when that returns, and goes on
/// borderless when it is refused or lost, so nothing here has to follow the window.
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
        asked = on;
        if (Stand is { } s) s.Ask(on);
        else if (There) DisplayServer.Singleton.Call(Request, on);
    }
}
