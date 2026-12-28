using System;
using System.Globalization;
using System.IO;

namespace Ms2.Ui;

/// <summary>
/// Port extension: remembers on disk that the game is taking or giving back the monitor for the exclusive full screen
/// (<c>exclusive-screen-&lt;pid&gt;.marker</c>). The mark goes when the game has drawn on for a while after it, and at a normal end. One that is
/// left behind is a run that did not get through: it hung, or the player saw no picture and ended it. The next start then goes borderless.
/// Several copies of the game each have their own mark.
/// </summary>
public sealed class ExclusiveScreenMark
{
    public const string Prefix = "exclusive-screen-", Extension = ".marker";

    /// <summary>How long the game has to draw on: after the monitor was given back, after it was taken, and at a start or after the
    /// player chose it (a player who sees nothing waits before ending the game, and the question whether to keep the display has 15 seconds).</summary>
    public static readonly TimeSpan GivenBack = TimeSpan.FromSeconds(1), Taken = TimeSpan.FromSeconds(5), Chosen = TimeSpan.FromSeconds(20);

    /// <summary>And how many frames, so that one long load is not taken for drawing on.</summary>
    public const int Frames = 30;

    /// <summary>A run that still lives has its mark for a good reason for this long. After it the run hangs, and the player starts the game
    /// again beside it.</summary>
    public static readonly TimeSpan HangsAfter = TimeSpan.FromSeconds(30);

    readonly string dir, own;
    readonly long startTicks;
    DateTime until;
    int frames;

    public ExclusiveScreenMark(string dir, int pid, long startTicks)
    {
        this.dir = dir;
        this.startTicks = startTicks;
        own = Path.Combine(dir, Prefix + pid.ToString(CultureInfo.InvariantCulture) + Extension);
    }

    /// <summary>The mark is there.</summary>
    public bool Set { get; private set; }

    /// <summary>Whether an earlier run left its mark behind. Such marks are removed, so it is told once.</summary>
    public bool LeftBehind(DateTime now, Func<int, long, bool> alive)
    {
        bool left = false;
        if (!Directory.Exists(dir)) return false;
        foreach (string file in Directory.GetFiles(dir, Prefix + "*" + Extension))
        {
            if (Set && file == own) continue;
            if (Read(file, out int pid, out long start, out DateTime at) && alive(pid, start) && now - at < HangsAfter) continue;
            left = true;
            Delete(file);
        }
        return left;
    }

    /// <summary>The monitor is about to be taken or given back: the mark is on the disk when this returns, also for a PC that is switched off
    /// because its screen stays black. It stays for at least <paramref name="hold"/>.</summary>
    public void Put(DateTime now, TimeSpan hold)
    {
        if (now + hold > until) until = now + hold;
        frames = 0;
        if (Set) return;
        Directory.CreateDirectory(dir);
        using var f = new FileStream(own, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        f.Write(System.Text.Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{startTicks} {now.Ticks}")));
        f.Flush(flushToDisk: true);
        Set = true;
    }

    /// <summary>A frame was drawn. True when the mark went with it.</summary>
    public bool Drawn(DateTime now)
    {
        if (!Set || ++frames < Frames || now < until) return false;
        Clear();
        return true;
    }

    /// <summary>A normal end, or nothing to wait for.</summary>
    public void Clear()
    {
        if (!Set) return;
        Set = false;
        until = default;
        Delete(own);
    }

    static bool Read(string file, out int pid, out long start, out DateTime at)
    {
        (pid, start, at) = (0, 0, default);
        try
        {
            string name = Path.GetFileNameWithoutExtension(file);
            string[] parts = File.ReadAllText(file).Split(' ');
            if (parts.Length != 2 || !int.TryParse(name.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out pid)
                || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out start)
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) || ticks > DateTime.MaxValue.Ticks) return false;
            at = new DateTime(ticks, DateTimeKind.Utc);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static void Delete(string file)
    {
        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
