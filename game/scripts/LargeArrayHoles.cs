using System;
using System.Runtime.InteropServices;

namespace Ms2Godot;

/// <summary>
/// Android: Mono never moves an array of 8000 bytes or more. After a collection the room of the dead ones between the living ones
/// stays in memory for the next array that fits: 77 MB of 214 in a town. The engine gives those pages back to the system
/// (godot_mono_release_free_chunks, engine/patches/0114); Mono gets clear pages in their place when it uses the room again.
/// The desktop's collectors do this by themselves.
/// </summary>
static class LargeArrayHoles
{
    [DllImport("godot_android", EntryPoint = "godot_mono_release_free_chunks")]
    static extern unsafe long Release(void* newest);

    // Fills the largest place there is (255 of 4096 bytes, less two heads), so it always lies in a section made for it: the newest,
    // where the list of the sections begins
    const int WholeSection = 1_044_000;

    /// <summary>After a full collection or a load, never in play: every thread of C# stands still for it. Returns the bytes given back.</summary>
    public static unsafe long GiveBack()
    {
        if (!OperatingSystem.IsAndroid()) return 0;
        try { fixed (byte* newest = GC.AllocateUninitializedArray<byte>(WholeSection)) return Release(newest); }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { return 0; }     // an engine without the patch
    }
}
