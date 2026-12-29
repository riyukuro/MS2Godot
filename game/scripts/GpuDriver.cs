using System;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot;

/// <summary>
/// The graphics driver's name and version, asked of the engine once per process. The question can take long: on Linux the engine
/// starts lspci and modinfo and waits for them (0.1 to 0.3 s), on Windows it asks the system's management service when the
/// registry does not know the card by its name (0.9 s here, and its own limit is 5 s). So a worker asks, and the start does
/// not stand still for it. On a phone the caller asks, as nothing is started there.
/// </summary>
public static class GpuDriver
{
    static readonly Lazy<Task<string>> read = new(() => OS.HasFeature("mobile") ? Task.FromResult(Ask()) : Task.Run(Ask));

    /// <summary>Starts the question, or gives the one under way. The first call is the main thread's.</summary>
    public static Task Read() => read.Value;

    /// <summary>The answer, "" when there is none; waits for it.</summary>
    public static string Text => read.Value.Result;

    static string Ask()
    {
        if (!EngineCalls.Enter()) return "";
        try { return string.Join(" ", OS.GetVideoAdapterDriverInfo()); }
        catch (Exception e) { EngineCalls.Warn("graphics driver: " + e.Message); return ""; }     // the setup goes on without its name
        finally { EngineCalls.Leave(); }
    }
}
