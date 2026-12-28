using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Ms2Godot;

/// <summary>The memory the C library keeps after it was freed. glibc gives every thread that allocates a heap of its own and
/// returns only what is free at a heap's end; the driver's compile threads and the load of a field leave about 0.7 GB so
/// after the setup's list of shader forms (docs/first-use-stutter.md).</summary>
internal static class NativeHeap
{
    const int AfterMs = 3000;   // the scene that was left is gone by then

    [DllImport("libc", EntryPoint = "malloc_trim")]
    static extern int MallocTrim(nint keep);

    /// <summary>Gives the free memory back to the system, on a worker, a little later. Takes under 0.1 s, in which an allocation of
    /// another thread may wait: for the login, not for play, so it is left out when a field is there or loads by then. Nothing
    /// where the C library is another.</summary>
    internal static void TrimLater()
    {
        if (!OperatingSystem.IsLinux()) return;
        Task.Run(static async () =>
        {
            await Task.Delay(AfterMs);
            if (Field.Underway) return;
            try { MallocTrim(0); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        });
    }
}
