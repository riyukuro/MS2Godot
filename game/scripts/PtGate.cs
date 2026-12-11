using System;

namespace Ms2Godot;

/// <summary>
/// Whether the engine's path tracer may run, apart from Godot: the engine switch, a GPU with a ray tracing pipeline and
/// ray queries, and an NVIDIA GPU. The engine fork's tracer is tested on NVIDIA GPUs only (an RTX 3060 is the least one);
/// another vendor's GPU with the features stays rasterized.
/// </summary>
public static class PtGate
{
    /// <summary>Why the field stays rasterized, or null when it may trace. The device and its vendor are asked only when
    /// the engine switch is on, and the vendor only when the device has the features.</summary>
    public static string Refusal(bool engineOn, Func<bool> deviceOk, Func<string> vendor)
    {
        if (!engineOn) return "on in the settings, takes effect at the next start";
        if (!deviceOk()) return "this GPU has no ray tracing pipeline, the field stays rasterized";
        string v = vendor() ?? "";
        if (!v.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
            return $"tested on NVIDIA GPUs only, this one is {(v.Length > 0 ? v : "of an unknown vendor")}: the field stays rasterized";
        return null;
    }
}
