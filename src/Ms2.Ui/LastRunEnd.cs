using System;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Ms2.Ui;

/// <summary>
/// How the last run that ended without a quit ended, for the bug report text of a phone, which has no log file to look into: what Android
/// wrote down of the end, and what the game was doing. For the second part each step of a start and of a field load writes one short
/// line into <see cref="StepName"/> in the app's own folder, over the one before, with the memory that was free. The next start puts both
/// into <see cref="EndName"/>. Nothing is sent anywhere; the player copies the text.
/// </summary>
public static class LastRunEnd
{
    public const string StepName = "last-step.txt", EndName = "last-end.txt";

    /// <summary>What Android's ApplicationExitInfo tells of a run's end. The sizes are in KB as it gives them, 0 when it has none.</summary>
    public readonly record struct Exit(int Reason, int Status, int Importance, long PssKb, long RssKb, DateTime Time, string Description, bool? TellsMemoryKills);

    /// <summary>A step the game was in: the run, when it began, and its line.</summary>
    public readonly record struct Step(int Pid, DateTime Time, string Text);

    /// <summary>One line of a fixed length, so that a write replaces the one before whole.</summary>
    public const int StepBytes = 200;

    /// <summary>Writes the steps of this run. Main thread.</summary>
    public sealed class Writer : IDisposable
    {
        readonly SafeFileHandle file;
        readonly string pid, path;
        readonly byte[] line = new byte[StepBytes];

        public Writer(string dir, int pid)
        {
            this.pid = pid.ToString(CultureInfo.InvariantCulture);
            path = Path.Combine(dir, StepName);
            file = File.OpenHandle(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        }

        public void Set(string text, DateTime now)
        {
            string s = pid + "\t" + now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "\t" + text.Replace('\n', ' ');
            line.AsSpan().Fill((byte)' ');
            Encoding.UTF8.GetEncoder().Convert(s, line.AsSpan(0, StepBytes - 1), true, out _, out _, out _);
            line[^1] = (byte)'\n';
            try { RandomAccess.Write(file, line, 0); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // a full disk: the report has the step before
        }

        public void Dispose() => file.Dispose();

        /// <summary>The run ends in order: its step goes, so that the next start has no end to tell of. The system's record cannot
        /// say it, since the engine ends its process with signal 9 there, as a memory kill does.</summary>
        public void Finish()
        {
            Dispose();
            try { File.Delete(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The step in <paramref name="dir"/>, null when there is none.</summary>
    public static Step? ReadStep(string dir)
    {
        var p = Read(Path.Combine(dir, StepName))?.Split('\t', 3);
        if (p is not { Length: 3 } || !int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out int pid)
            || !DateTime.TryParseExact(p[1], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t)) return null;
        return new Step(pid, t, p[2].Trim());
    }

    /// <summary>Keeps the text of an end for the bug report, over the one before.</summary>
    public static void Keep(string dir, string text)
    {
        try { File.WriteAllText(Path.Combine(dir, EndName), text + "\n"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The kept text, null when no run ended that way.</summary>
    public static string Kept(string dir) => Read(Path.Combine(dir, EndName)) is { Length: > 0 } s ? s : null;

    internal static string Read(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>One line on the end of a run: the reason, the memory it had, and the step.</summary>
    public static string Text(Exit? exit, Step? step, DateTime found)
    {
        var sb = new StringBuilder(200);
        if (exit is { } e)
        {
            sb.Append(Time(e.Time)).Append(": ").Append(Reason(e.Reason)).Append(" (").Append(Num(e.Reason)).Append('/').Append(Num(e.Status)).Append(')');
            if (e.Reason == 2 && e.Status == 9 && e.TellsMemoryKills != true) sb.Append(", maybe for want of memory (this device does not tell)");
            sb.Append(", importance ").Append(Num(e.Importance));
            if (e.PssKb > 0) sb.Append(", PSS ").Append(Num(e.PssKb / 1024)).Append(" MB");
            if (e.RssKb > 0) sb.Append(", RSS ").Append(Num(e.RssKb / 1024)).Append(" MB");
            if (!string.IsNullOrWhiteSpace(e.Description)) sb.Append(", \"").Append(e.Description.Length > 120 ? e.Description[..120] + "..." : e.Description).Append('"');
        }
        else sb.Append("found ").Append(Time(found)).Append(": the system tells no reason");
        if (step is { } s)
        {
            sb.Append("; in step: ").Append(s.Text);
            if (exit is { } x && x.Time >= s.Time) sb.Append(", for ").Append(((x.Time - s.Time).TotalSeconds).ToString("0", CultureInfo.InvariantCulture)).Append(" s");
        }
        return sb.ToString();
    }

    /// <summary>The words for ApplicationExitInfo's reasons.</summary>
    public static string Reason(int reason) => reason switch
    {
        1 => "ended itself",
        2 => "killed by a signal",
        3 => "low memory",
        4 => "crash",
        5 => "crash in native code",
        6 => "not responding",
        7 => "failed to start",
        8 => "a permission changed",
        9 => "used too much",
        10 => "closed by the user",
        11 => "stopped by the user",
        12 => "something it needs died",
        13 => "ended by the system",
        14 => "frozen",
        15 => "changed in the settings",
        16 => "updated",
        _ => "unknown reason",
    };

    static string Time(DateTime t) => t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
    static string Num(long v) => v.ToString(CultureInfo.InvariantCulture);
}
