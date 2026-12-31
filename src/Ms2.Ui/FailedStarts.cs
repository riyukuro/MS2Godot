using System;
using System.Globalization;
using System.IO;

namespace Ms2.Ui;

/// <summary>
/// The starts of the Android app that died before the first page, for the log and the bug report text. The engine leaves the code
/// compiled ahead of time out after such a start, so the player may see nothing but a slower one: the start that goes without it writes
/// this text into <see cref="FileName"/> in the app's own folder, over the one before, and it stays there through later starts and
/// updates. Nothing is sent anywhere; the player copies the text.
/// </summary>
public static class FailedStarts
{
    public const string FileName = "failed-starts.txt";

    /// <param name="failed">How many starts in a row died with the compiled libraries.</param>
    /// <param name="build">The version of the app, which is that of the failed starts too: the count begins anew with an update.</param>
    public static string Text(int failed, string build, string device, string system, DateTime now) =>
        string.Create(CultureInfo.InvariantCulture, $"{failed} in a row with the compiled libraries, so the start at {now:yyyy-MM-dd HH:mm:ss} UTC ran without them; app {build}, {device}, {system}");

    /// <summary>Keeps the text for the bug report, over the one before.</summary>
    public static void Keep(string dir, string text)
    {
        try { File.WriteAllText(Path.Combine(dir, FileName), text + "\n"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The kept text, null when no start failed.</summary>
    public static string Kept(string dir) => LastRunEnd.Read(Path.Combine(dir, FileName)) is { Length: > 0 } s ? s : null;
}
