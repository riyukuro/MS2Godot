using System;

namespace Ms2Godot;

/// <summary>
/// What the game is doing now: the steps of a start and of a field load, for the bug report after a run that died
/// (<see cref="Ms2.Ui.LastRunEnd"/>; Android, where no log file is written) and for the stall recorder's rows. A step costs one small
/// write and one read of the system's memory counters, a few hundredths of a millisecond, and comes some thirty times in a start and a load.
/// </summary>
public static class LoadStep
{
    static Ms2.Ui.LastRunEnd.Writer writer;

    /// <summary>The steps of this run go into <paramref name="dir"/> from here on (<see cref="CrashReport"/>, after it read the last run's).</summary>
    internal static void Begin(string dir, int pid)
    {
        writer?.Dispose();
        writer = null;
        try { writer = new Ms2.Ui.LastRunEnd.Writer(dir, pid); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { return; }
        Set("start");
    }

    /// <summary>The run ends in order (<see cref="CrashReport.CleanExit"/>).</summary>
    internal static void End()
    {
        writer?.Finish();
        writer = null;
    }

    /// <summary>The step that begins now. No names of players, servers or files. Main thread.</summary>
    public static void Set(string step)
    {
        StallRecorder.Step = step;
        Ms2.Formats.Cache.LoadTrace.Mark(step);
        if (writer == null) return;
        long free = 0, own = 0;
        try
        {
            free = Ms2.Ui.LoadMemory.FreeRam(0, System.IO.File.ReadAllText("/proc/meminfo"));
            own = System.Environment.WorkingSet;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
        writer.Set(free > 0 ? $"{step}, {free >> 20} MB free, {own >> 20} MB ours" : step, DateTime.UtcNow);
    }
}
