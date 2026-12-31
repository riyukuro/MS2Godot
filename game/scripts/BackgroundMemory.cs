using System;
using System.Runtime.InteropServices;
using System.Threading;
using Godot;
using Ms2.Ui;

namespace Ms2Godot;

/// <summary>
/// Gives memory back while a phone's game is not in front, and when Android says that memory is short. A phone with 6 GB otherwise ends
/// the player's other apps, those of the home screen too, and the game last. Only what comes again without a load goes: what is kept for
/// a window that is opened again, models and textures nothing shows any more, the pixels read ahead, the garbage of the managed
/// heap and the C library's free pages. What the field and the HUD show stays, so the picture is right with the first frame.
/// It begins <see cref="Delay"/> after the pause: a look at a message costs nothing. The engine's main thread takes calls while it is
/// paused (its frames stand still), so this runs there.
/// </summary>
public static class BackgroundMemory
{
    /// <summary>How long the game is away before it gives memory back.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(3);
    /// <summary>The least time between two answers to Android's low-memory calls in front: the phone may say it every few seconds.</summary>
    const double AgainInFrontSec = 60;

    static bool away, gave;
    static int pauses;
    static double inFrontAt = double.NegativeInfinity;

    /// <summary>Runs a call on the engine's main thread after a time, with no frame needed; a check puts its own queue here.</summary>
    internal static Action<TimeSpan, Action> Later = AndroidFiles.OnMainThreadLater;

    /// <summary>The app was paused. Main thread.</summary>
    public static void Paused()
    {
        (away, gave) = (true, false);
        int mine = ++pauses;
        Later(Delay, () => { if (away && mine == pauses && !gave) Begin("in the background"); });
    }

    /// <summary>The app is in front again. Main thread.</summary>
    public static void Resumed()
    {
        away = false;
        if (gave) World.FieldContents.UiOrNull?.ReadAhead();
        gave = false;
    }

    /// <summary>Android's onTrimMemory: a level up to RUNNING_CRITICAL (15) means the game is in front and memory is short (Android 13 and
    /// older), from BACKGROUND (40) on that it is among the apps to be ended. UI_HIDDEN (20) says nothing about memory. Main thread.</summary>
    public static void Asked(int level)
    {
        if (away) { if (level >= 40 && !gave) Begin($"in the background, Android asks (level {level})"); return; }
        double now = Time.GetTicksMsec() / 1000.0;
        if (level is < 10 or >= 20 || now - inFrontAt < AgainInFrontSec) return;
        inFrontAt = now;
        LetGoCaches();
        GD.Print($"memory: Android is short of it (level {level}): the caches were let go");
    }

    static void LetGoCaches()
    {
        Ms2.Formats.Text.TableXml.LetGoSpares();
        NifCache.LetGoUnused();
        Movement.TombModels.LetGoOthers();
        if (World.FieldContents.UiOrNull is { } ui) ui.LetGoRecent();
    }

    // What is given back, one part to a call: the player's return waits for the part that runs and not for all of them. A collection cannot be
    // stopped, so each is a part of its own.
    static readonly Action[] parts =
    [
        () => { LetGoCaches(); World.FieldContents.UiOrNull?.LetGoReadAhead(); },     // read again once in front (Resumed)
        Collect,
        () => { GC.WaitForPendingFinalizers(); Collect(); },      // the engine's side of what was dropped: textures, meshes, sounds
        Purge,
    ];

    static void Collect()
    {
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        LargeArrayHoles.GiveBack();
    }

    /// <summary>Lets everything go that comes again without a load, part by part, and prints what that gave. A return ends it.</summary>
    static void Begin(string why)
    {
        gave = true;
        int mine = pauses;
        double all = 0, longest = 0;
        long managed = GC.GetTotalMemory(false), resident = System.Environment.WorkingSet;
        Part(0);

        void Part(int i)
        {
            if (!away || mine != pauses) { GD.Print($"memory: the player is back after {i} of {parts.Length} parts of giving back"); return; }
            var from = System.Diagnostics.Stopwatch.GetTimestamp();
            parts[i]();
            double ms = System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            all += ms;
            longest = Math.Max(longest, ms);
            if (i + 1 < parts.Length) { Later(TimeSpan.Zero, () => Part(i + 1)); return; }
            GD.Print($"memory: given back {why} in {all:0} ms, the longest part {longest:0} ms: "
                + $"managed {managed >> 20} -> {GC.GetTotalMemory(false) >> 20} MB, rss {resident >> 20} -> {System.Environment.WorkingSet >> 20} MB");
        }
    }

    // bionic's mallopt: the C library keeps freed pages for the next allocation until it is told not to
    [DllImport("libc", EntryPoint = "mallopt")]
    static extern int MallOpt(int option, int value);
    const int PurgeAll = -104, PurgeSome = -101;

    static void Purge()
    {
        if (!OperatingSystem.IsAndroid()) return;
        if (MallOpt(PurgeAll, 0) == 0) MallOpt(PurgeSome, 0);     // Android 14's, and the one before it
    }
}
