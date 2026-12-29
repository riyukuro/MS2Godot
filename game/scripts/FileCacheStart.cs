using System.Collections.Generic;
using System.IO;
using Godot;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;

namespace Ms2Godot;

/// <summary>
/// The start's read of the small files the game's thread still reads from in play (<see cref="FileCacheWarmer"/>): the tables' archive (an
/// npc's emotions, a reward's row, an effect's description), the UI's layouts (a window's first open reads its own) and the characters'
/// archive (the clip of a first attack). In a session of ten minutes such a read met a sleeping disk about a dozen times, 5.6 to
/// 15 ms each, and one layout took 51 ms. The large archives (models, textures, images: 0.6 to 3 GB each) are not among them: what play
/// needs of those is made ready by the preloads. <c>MS2_FILE_CACHE=0</c> turns it off.
/// </summary>
static class FileCacheStart
{
    static bool started;

    /// <summary>Once, when the setup step has ended (every layout file is there). Main thread; the reading is a thread's of its own, which
    /// makes no engine call but its log line.</summary>
    public static void Begin(string dataDir)
    {
        if (started || string.IsNullOrEmpty(dataDir) || System.Environment.GetEnvironmentVariable("MS2_FILE_CACHE") == "0") return;
        started = true;
        long room = FileCacheWarmer.Room(UiCode.AvailableMemory());
        if (room <= 0) return;
        var ui = Path.GetDirectoryName(UiCode.DllPath(dataDir));
        new System.Threading.Thread(() =>
        {
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var files = FileCacheWarmer.Choose(Groups(dataDir, ui), room);
                long read = FileCacheWarmer.Read(files);
                EngineCalls.Print($"file cache: {files.Count} files, {read >> 20} MB read ahead in {clock.ElapsedMilliseconds} ms (room {room >> 20} MB)");
            }
            catch (System.Exception e) { EngineCalls.Warn("file cache: " + e.Message); }
        }) { IsBackground = true, Priority = System.Threading.ThreadPriority.Lowest, Name = "file cache" }.Start();
    }

    /// <summary>The files, the most wanted first.</summary>
    internal static IEnumerable<IReadOnlyList<string>> Groups(string dataDir, string uiFolder)
    {
        yield return new[] { PackSet.ResolveFile(dataDir, "Xml.m2d") };
        yield return Directory.Exists(uiFolder) ? Directory.GetFiles(uiFolder, "layout-*") : System.Array.Empty<string>();
        yield return new[] { PackSet.ResolveFile(dataDir, "Resource/Model/Character.m2d") };
    }
}
