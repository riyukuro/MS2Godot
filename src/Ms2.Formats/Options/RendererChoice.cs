using System;
using System.Globalization;
using System.IO;

namespace Ms2.Formats.Options;

/// <summary>
/// Which of the engine's two renderers a phone runs with ([render] renderer; ours, the client has none). Forward+ draws everything
/// the game has, and every phone that can run it does. Mobile draws nearly the same (docs/android.md has the list) with smaller shaders: it is
/// for the drivers whose shader compiler gives up on Forward+'s, and for a device on which Forward+'s first pipelines ended the game.
/// Auto takes it there and nowhere else. The choice is made at the start and applies from the next one on.
/// </summary>
public static class RendererChoice
{
    public const string Key = "renderer";
    public const int Auto = 0, ForwardPlus = 1, Mobile = 2;

    /// <summary>The choices in the list's order.</summary>
    public static readonly int[] Values = { Auto, ForwardPlus, Mobile };
    public static readonly string[] Labels = { "Auto", "Forward+", "Mobile" };

    /// <summary>The engine's names of its rendering methods.</summary>
    public const string ForwardPlusMethod = "forward_plus", MobileMethod = "mobile";

    /// <summary>The value a setting's text names; an unknown text gives Auto with <paramref name="known"/> false.</summary>
    public static int Parse(string text, out bool known)
    {
        known = true;
        switch (text?.Trim().ToLowerInvariant())
        {
            case null or "" or "auto": return Auto;
            case ForwardPlusMethod: return ForwardPlus;
            case MobileMethod: return Mobile;
        }
        known = false;
        return Auto;
    }

    public static string ConfigName(int value) => value switch { ForwardPlus => ForwardPlusMethod, Mobile => MobileMethod, _ => "auto" };

    /// <summary>The shader compiler that refuses Forward+'s larger pipelines ("PSEUDOIMUL32 must not be seen here", seen on an
    /// Adreno 640), as Qualcomm's driver names it in its description. The engine goes by the same text in its workaround for
    /// ubershaders.</summary>
    const string FaultyCompiler = "EV031.32.02.";

    public static bool Faulty(string driver) => driver != null && driver.Contains(FaultyCompiler, StringComparison.Ordinal);

    /// <summary>The rendering method for this start and what the log says about it. <paramref name="driver"/> is the driver's own
    /// description, <paramref name="failed"/> when Forward+ ended the game here (<see cref="FailedSince"/>), null when it did not.</summary>
    public static (string Method, string Why) Decide(int wanted, string driver, string failed) =>
        wanted == ForwardPlus ? (ForwardPlusMethod, "chosen in the options")
        : wanted == Mobile ? (MobileMethod, "chosen in the options")
        : Faulty(driver) ? (MobileMethod, "this driver's shader compiler refuses Forward+'s pipelines")
        : failed != null ? (MobileMethod, "Forward+ ended the game in setup on this device (found " + failed + ")")
        : (ForwardPlusMethod, "the usual one");

    /// <summary>Whether the game starts again with <paramref name="method"/>: not when it runs with it, and not when this start was
    /// made for it already (<paramref name="asked"/>, null for a start by the player) and the engine took another.</summary>
    public static bool StartsAgain(string method, string running, string asked) => method != running && method != asked;

    // ---- what an earlier start found, kept in user://

    public const string FileName = "renderer-failed.txt";

    /// <summary>Forward+ ended the game on <paramref name="device"/> (GPU, driver, engine): Auto takes Mobile there from now on. A new
    /// driver or a new engine is another device to this and tries Forward+ again.</summary>
    public static bool Failed(string dir, string device, DateTime now)
    {
        string path = Path.Combine(dir, FileName);
        try
        {
            File.WriteAllText(path + ".tmp", device.Trim() + "\n" + now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC\n");
            File.Move(path + ".tmp", path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>When a start found that Forward+ had ended the game on <paramref name="device"/>, null when none did.</summary>
    public static string FailedSince(string dir, string device)
    {
        try
        {
            string path = Path.Combine(dir, FileName);
            var lines = File.Exists(path) ? File.ReadAllText(path).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : Array.Empty<string>();
            return lines.Length > 1 && lines[0] == device.Trim() ? lines[1] : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
