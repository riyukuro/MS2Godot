using System;
using System.Linq;
using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot;

/// <summary>
/// Starts a phone's game with the renderer <see cref="RendererChoice"/> picks. The engine takes its renderer before any of the game's
/// code runs and the driver can only be asked once it stands, so where the choice is not the one it started with, the setup's
/// first screen starts the game again with the method on the command line. That costs those phones one more engine start; all
/// others none. Android only: a desktop has the command line itself.
/// </summary>
public static class RendererStart
{
    const string Argument = "--renderer=";

    static string why;

    /// <summary>For a bug report: why this renderer runs, "" where no choice was made.</summary>
    internal static string ReportText => why == null ? "" : " (" + why + ")";

    /// <summary>Asked once, by the setup's screen: true when the game is on its way to start again.</summary>
    internal static bool StartsAgain()
    {
        if (!OperatingSystem.IsAndroid() || RenderingServer.GetRenderingDevice() == null) return false;
        string running = RenderingServer.GetCurrentRenderingMethod();
        string asked = OS.GetCmdlineUserArgs().LastOrDefault(a => a.StartsWith(Argument, StringComparison.Ordinal))?[Argument.Length..];
        var (method, reason) = RendererChoice.Decide(Settings.Renderer, GpuDriver.Text,
            RendererChoice.FailedSince(ProjectSettings.GlobalizePath("user://"), PipelineWarmup.Device));
        why = method == running ? reason : $"{method} did not start: {reason}";
        if (!RendererChoice.StartsAgain(method, running, asked))
        {
            GD.Print($"renderer choice: {running}{ReportText}; driver {GpuDriver.Text}");
            return false;
        }
        GD.Print($"renderer choice: {method} ({reason}); the game starts again with it");
        int started = -1;
        void Start() => Ms2.Ui.RuntimeStderr.ForChild(() => started = OS.CreateInstance(new[] { "--rendering-method", method, "--", Argument + method }));
        if (CrashReport.StartAgain(() => { Start(); return started >= 0; })) return true;
        GD.PushWarning("renderer choice: the game could not start again, it goes on with " + running);
        return false;
    }
}
