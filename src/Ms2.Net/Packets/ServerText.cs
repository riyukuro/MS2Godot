using System.Globalization;
using System.Text;

namespace Ms2.Net.Packets;

/// <summary>Text a server wrote that this client shows as it is.</summary>
public static class ServerText {
    /// <summary>Only characters that are seen: none that hide, break the line or turn the writing direction.</summary>
    public static bool Shows(string text) => !text.EnumerateRunes().Any(r => r.Value == 0xFFFD || Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned);
}
