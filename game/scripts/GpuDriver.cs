using System;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot;

/// <summary>
/// The graphics driver's name and version, asked of the engine once per process. The question can take long: on Linux the engine
/// starts lspci and modinfo and waits for them (0.1 to 0.3 s), on Windows it asks the system's management service when the
/// registry does not know the card by its name (0.9 s here, and its own limit is 5 s). So a worker asks, and the start does
/// not stand still for it. The engine has no answer on Android, so the graphics driver itself is asked there
/// (<see cref="AndroidGpuDriver"/>), on the render thread: the engine gives its Vulkan device to no other.
/// </summary>
public static class GpuDriver
{
    static readonly Lazy<Task<string>> read = new(() => System.OperatingSystem.IsAndroid() ? OnRenderThread() : Task.Run(Ask));

    /// <summary>Starts the question, or gives the one under way. The first call is the main thread's.</summary>
    public static Task Read() => read.Value;

    /// <summary>The answer, "" when there is none; waits for it.</summary>
    public static string Text => read.Value.Result;

    static Task<string> OnRenderThread()
    {
        // the answer goes on outside the render thread, which does not run what waits for it
        var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        RenderingServer.CallOnRenderThread(Callable.From(() => answer.TrySetResult(Ask())));
        return answer.Task;
    }

    static string Ask()
    {
        if (!EngineCalls.Enter()) return "";
        try { return System.OperatingSystem.IsAndroid() ? AndroidGpuDriver.Describe() : string.Join(" ", OS.GetVideoAdapterDriverInfo()); }
        catch (Exception e) { EngineCalls.Warn("graphics driver: " + e.Message); return ""; }     // the setup goes on without its name
        finally { EngineCalls.Leave(); }
    }
}
