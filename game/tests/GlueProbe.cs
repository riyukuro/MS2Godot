// The census's glue line (tools/perfgate/census.sh): per measured window, the main thread's managed bytes and the whole
// process's per frame, the GC's pause time and collections, and, when the loaded GodotSharp is a diagnostic build with a
// Godot.GlueCounters class (none in the stock SDK), its counts per frame: wrappers registered with the SDK's tracker
// (GodotObjects and the others by type), their explicit disposes and finalizer runs, and the engine's calls into C#.
using System;
using System.Reflection;
using Godot;

namespace Ms2Godot.Tests;

sealed class GlueProbe
{
    static readonly Type Counters = typeof(GodotObject).Assembly.GetType("Godot.GlueCounters");
    static readonly FieldInfo[] Fields = Counters?.GetFields(BindingFlags.Public | BindingFlags.Static) ?? Array.Empty<FieldInfo>();
    readonly long[] last = new long[Fields.Length];
    long bytes, allBytes; TimeSpan pause; int g0, g1, g2;

    public GlueProbe()
    {
        foreach (var f in Fields)
            if (f.Name == "MainThreadId") f.SetValue(null, System.Environment.CurrentManagedThreadId);
        Counters?.GetMethod("ResetHist")?.Invoke(null, null);
        // MS2_CENSUS_SITES=1: the diagnostic build also keeps a stack per wrapper the main thread registers (slow: counts only)
        if (System.Environment.GetEnvironmentVariable("MS2_CENSUS_SITES") == "1") Counters?.GetMethod("ResetSites")?.Invoke(null, null);
        Mark();
    }

    /// <summary>The diagnostic build's engine-to-C# calls by type, method and argument count, hit or miss, per frame.</summary>
    public static string Hist(int frames, int top) => Counters?.GetMethod("DumpHist")?.Invoke(null, new object[] { frames, top }) as string ?? "none";

    /// <summary>With MS2_CENSUS_SITES=1, the main thread's wrapper registrations per frame by type and the first three
    /// callers outside the SDK and the BCL.</summary>
    public static string Sites(int frames, int top) => Counters?.GetMethod("DumpSites")?.Invoke(null, new object[] { frames, top }) as string ?? "none";

    void Mark()
    {
        bytes = GC.GetAllocatedBytesForCurrentThread(); allBytes = GC.GetTotalAllocatedBytes(); pause = GC.GetTotalPauseDuration();
        g0 = GC.CollectionCount(0); g1 = GC.CollectionCount(1); g2 = GC.CollectionCount(2);
        for (int i = 0; i < Fields.Length; i++) if (Fields[i].FieldType == typeof(long)) last[i] = (long)Fields[i].GetValue(null);
    }

    public string Line(int frames)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"main_bytes {(GC.GetAllocatedBytesForCurrentThread() - bytes) / frames} all_bytes {(GC.GetTotalAllocatedBytes() - allBytes) / frames} ");
        sb.Append($"gc_pause_ms {(GC.GetTotalPauseDuration() - pause).TotalMilliseconds / frames:F3} gen0 {GC.CollectionCount(0) - g0} gen1 {GC.CollectionCount(1) - g1} gen2 {GC.CollectionCount(2) - g2}");
        for (int i = 0; i < Fields.Length; i++)
            if (Fields[i].FieldType == typeof(long))
                sb.Append($" {Fields[i].Name} {((long)Fields[i].GetValue(null) - last[i]) / (double)frames:F2}");
        Mark();
        return sb.ToString();
    }
}
