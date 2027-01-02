using System.Globalization;
using System.Text;

namespace Ms2.Net.Packets;

/// <summary>Text a server wrote that this client shows as it is.</summary>
public static class SeenText {
    /// <summary>Only characters that are seen: none that hide, break the line or turn the writing direction.</summary>
    public static bool Shows(string text) => !text.EnumerateRunes().Any(r => r.Value == 0xFFFD || Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned);

    /// <summary>A text of at most <paramref name="most"/> characters: a longer one ends at a whole word, with three dots.</summary>
    public static string Cut(string text, int most) {
        if (text.Length <= most) return text;
        int room = most - 3, end = text.LastIndexOf(' ', room);
        if (end < room / 2) end = char.IsLowSurrogate(text[room]) ? room - 1 : room;       // a text without words
        return text[..end].TrimEnd(' ', '.', ',', ';', ':', '-') + "...";
    }
}
