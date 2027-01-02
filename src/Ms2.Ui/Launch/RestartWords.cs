using System.Globalization;

namespace Ms2.Ui.Launch;

/// <summary>The words of an announced restart in the game.</summary>
public static class RestartWords
{
    public static string Fill(Func<string, string> text, string key, params object[] with) => string.Format(CultureInfo.InvariantCulture, text(key), with);

    /// <summary>A time of day as the player's own clock has it.</summary>
    public static string TimeOfDay(long at) => DateTimeOffset.FromUnixTimeMilliseconds(at).ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>9:58, and from an hour on 1:09:58.</summary>
    public static string Clock(int seconds) => seconds < 3600
        ? string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}")
        : string.Create(CultureInfo.InvariantCulture, $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}");

    /// <summary>The line of the chat, which reads markup: the owner's reason stands in it as it was typed.</summary>
    public static string Of(RestartSay what, RestartCount count, Func<string, string> text, Func<long, string> timeOfDay)
    {
        int minutes = (count.Left + 30) / 60;
        return what switch
        {
            RestartSay.Ended => text(LaunchText.RestartOff),
            RestartSay.Moved => Fill(text, LaunchText.RestartMoved, timeOfDay(count.DueAt), Math.Max(1, minutes)),
            RestartSay.Soon => Fill(text, LaunchText.RestartSoon, Math.Max(1, minutes)),
            // an owner who gave no reason leaves the sentence without its end
            _ => Fill(text, LaunchText.RestartSaid, timeOfDay(count.DueAt), Math.Max(1, minutes), PlayerText.Escape(count.Reason)).TrimEnd(' ', ':', '\uFF1A'),
        };
    }
}
