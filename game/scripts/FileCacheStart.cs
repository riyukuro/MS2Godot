using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Godot;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;

namespace Ms2Godot;

/// <summary>
/// The read of the small files the game's thread still reads from in play (<see cref="FileCacheWarmer"/>), at the start and at each
/// field's load: the tables' archive (an npc's emotions, a reward's row, an effect's description), the UI's layouts (a window's first open
/// reads its own) and the characters' archive (the clip of a first attack). In a session of ten minutes such a read met a sleeping disk
/// about a dozen times, 5.6 to 15 ms each, and one layout took 51 ms. The large archives (models, textures, images: 0.6 to 3 GB each) are
/// not among them: what play needs of those is made ready by the preloads. It is a help and no promise: the system may take the files out
/// of its memory again at any time. <c>MS2_FILE_CACHE=0</c> turns it off (docs/first-use-stutter.md).
/// </summary>
static class FileCacheStart
{
    static string dataDir;
    static int reading;
    static volatile bool loads, slowDrive;

    /// <summary>Whether a read runs. For the checks.</summary>
    internal static bool Reading => Volatile.Read(ref reading) != 0;

    /// <summary>The player turned the reading ahead off.</summary>
    static bool Off => System.Environment.GetEnvironmentVariable("MS2_FILE_CACHE") == "0";

    /// <summary>The bytes that files may be read ahead for now, their data not kept (<see cref="FileCacheWarmer.Room"/>); 0 when it is
    /// turned off. For the readers of parts of files too. Main thread.</summary>
    internal static long Room => Off ? 0 : FileCacheWarmer.Room(UiCode.AvailableMemory());

    /// <summary>The last read found the drive slow or busy.</summary>
    internal static bool SlowDrive => slowDrive;

    /// <summary>Once, when the setup step has ended (every layout file is there): the run keeps its data folder from here on. Main thread;
    /// the reading is a thread's of its own, which makes no engine call but its log line.</summary>
    public static void Begin(string dir)
    {
        if (dataDir != null || string.IsNullOrEmpty(dir)) return;
        if (Off) { GD.Print("file cache: nothing is read ahead (MS2_FILE_CACHE=0)"); return; }
        dataDir = dir;
        Start();
    }

    /// <summary>At the begin of a field's load, the same files once more: the system takes the pages of a file that was read a single time
    /// back first, also with much memory free (seen after half a minute and after two), and a read of what it still has is a copy in
    /// memory. A slow drive is left to the load, and read from after it. Main thread.</summary>
    public static void Again()
    {
        loads = true;
        if (dataDir != null) Start();
    }

    static void Start()
    {
        if (Interlocked.Exchange(ref reading, 1) != 0) return;
        try
        {
            string dir = dataDir;
            long room = Room;
            var pace = new FileCacheWarmer.Pace();
            // the priority is the processor's, and the system's to follow (Linux does not); the drive is spared by the reader itself
            new Thread(() =>
            {
                try { EngineCalls.Print("file cache: " + FileCacheWarmer.Run(Groups(dir), room, new(Stop: static () => EngineCalls.Closed, Hold: static () => loads && !Field.LoadComplete), pace)); }
                catch (Exception e) { EngineCalls.Warn("file cache: " + e.Message); }
                finally { slowDrive = pace.Slow; Volatile.Write(ref reading, 0); }
            }) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "file cache" }.Start();
        }
        catch (Exception e)     // no thread to be had: play reads its files itself
        {
            Volatile.Write(ref reading, 0);
            GD.PushWarning("file cache: " + e.Message);
        }
    }

    /// <summary>The files, the most wanted first. A folder that cannot be asked costs its own group only.</summary>
    internal static IEnumerable<IReadOnlyList<string>> Groups(string dataDir)
    {
        yield return new[] { PackSet.ResolveFile(dataDir, "Xml.m2d") };
        yield return Layouts(dataDir);
        yield return new[] { PackSet.ResolveFile(dataDir, "Resource/Model/Character.m2d") };
    }

    static IReadOnlyList<string> Layouts(string dataDir)
    {
        try { return Directory.GetFiles(Path.GetDirectoryName(UiCode.DllPath(dataDir)), "layout-*"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }
}
