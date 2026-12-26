using System.Globalization;
using System.Text.RegularExpressions;

namespace Ms2.Formats.World;

/// <summary>
/// Our own texts that stand in the code in English (the option pages, notices and questions of ours), in the language of the game: each is a
/// text of the English file (<see cref="OwnTexts"/>), word for word, under a key that starts with <see cref="Sentence"/> or
/// <see cref="Option"/>. What the player reads is the row of the language's table for that key, so a translation file (ms2godot.xml) can
/// replace it like every other text of ours.
/// </summary>
public static class OwnWords
{
    /// <summary>The text of a key in the language of the game, as the host's tables have it; null: English.</summary>
    public static Func<string, string> Tables;

    /// <summary>What the key of a sentence in the code starts with: one of the option pages, or any other.</summary>
    public const string Option = "$s_ms2godot_opt_", Sentence = "$s_ms2godot_say_";

    static readonly Dictionary<string, string> keyOf = Keys();

    static Dictionary<string, string> Keys()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        // a key of the sentence's own before the same words elsewhere
        foreach (bool own in new[] { true, false })
            foreach (var (key, english) in OwnTexts.English)
                if ((key.StartsWith(Option, StringComparison.Ordinal) || key.StartsWith(Sentence, StringComparison.Ordinal)) == own) map.TryAdd(english, key);
        return map;
    }

    /// <summary>One table of the parts of a large one, in their order.</summary>
    internal static Dictionary<string, string> Joined(params Dictionary<string, string>[] parts)
    {
        var all = new Dictionary<string, string>(parts.Sum(p => p.Count));
        foreach (var part in parts)
            foreach (var (key, text) in part) all[key] = text;
        return all;
    }

    /// <summary>Whether the text is one of ours with a row (for the tests).</summary>
    public static bool Has(string english) => english != null && keyOf.ContainsKey(english);

    /// <summary>The key of one of our texts (its English), null when it is none.</summary>
    public static string Key(string english) => english != null && keyOf.TryGetValue(english, out string key) ? key : null;

    /// <summary>The text in the language of the game; what is no text of ours comes back as it is. A number in it ("Slot 3") can stand in
    /// the row as {0}.</summary>
    public static string Of(string english)
    {
        if (Tables == null || string.IsNullOrEmpty(english)) return english;
        if (Look(english) is { } text) return text;
        if (OneNumber.Match(english) is not { Success: true } m) return english;
        string form = english[..m.Index] + "{0}" + english[(m.Index + m.Length)..];
        return Look(form) is { } with ? with.Replace("{0}", m.Value, StringComparison.Ordinal) : english;
    }

    /// <summary>The game's word in place of a line of ours. It gives way to ours where the data has none, and where it is only our English word:
    /// the tables of a language keep some rows in English, and a language without tables of its own reads the English ones.</summary>
    /// <param name="ownKey">The key of our line.</param><param name="own">Our line in the language of the game.</param>
    public static string GameWord(string game, string ownKey, string own) =>
        string.IsNullOrEmpty(game) || GameStrings.OwnFlashText.TryGetValue(ownKey, out string english) && game == english ? own : game;

    /// <summary>The same with values in it: {0}, {1} and so on. A text of a player's translation file that asks for others gives way to the
    /// English.</summary>
    public static string Of(string english, params object[] values)
    {
        string text = Of(english);
        try { return string.Format(CultureInfo.InvariantCulture, text, values); }
        catch (FormatException) when (text != english) { return string.Format(CultureInfo.InvariantCulture, english, values); }
    }

    /// <summary>A tooltip of ours: what it does, and in yellow below that its default. Each of the two is a row.</summary>
    public static string Tip(string english)
    {
        if (Tables == null || string.IsNullOrEmpty(english)) return english;
        int at = english.IndexOf(TipBreak, StringComparison.Ordinal);
        if (at < 0 || !english.EndsWith(TipEnd, StringComparison.Ordinal)) return Of(english);
        int from = at + TipBreak.Length;
        return Of(english[..at]) + TipBreak + Of(english[from..^TipEnd.Length]) + TipEnd;
    }

    public const string TipBreak = "\n\n<FONT color='#FFD200' >", TipEnd = "</FONT>";

    static string Look(string english) => keyOf.TryGetValue(english, out string key) && Tables(key) is { Length: > 0 } text && text != key ? text : null;

    static readonly Regex OneNumber = new(@"(?<![\d.,])\d+(?![\d.,]*\d)", RegexOptions.CultureInvariant);
}
