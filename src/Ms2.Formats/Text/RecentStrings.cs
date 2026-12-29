using System.Text;

namespace Ms2.Formats.Text;

/// <summary>
/// The short texts a thread read last, so a value that comes again and again ("script", "1", an effect's path in a thousand rows) is one
/// string and not a new one for each row that keeps it. A table of fixed size: a new text takes the place of the one its hash fell on
/// before, so the most it holds is some hundred KB a thread, and a text that was pushed out is simply made again.
/// </summary>
public static class RecentStrings
{
    const int Places = 1024 - 8, Longest = 64;     // the array stays under the size either runtime keeps apart
    [ThreadStatic] static string[] recent;

    /// <summary>The bytes as UTF-8 text, as Encoding.UTF8.GetString gives it.</summary>
    public static string Of(ReadOnlySpan<byte> utf8)
    {
        if (utf8.Length > Longest) return Encoding.UTF8.GetString(utf8);
        Span<char> text = stackalloc char[Longest];
        return Of(text[..Encoding.UTF8.GetChars(utf8, text)]);
    }

    public static string Of(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty) return "";
        if (text.Length > Longest) return new string(text);
        ref string place = ref (recent ??= new string[Places])[(uint)string.GetHashCode(text) % Places];
        return place is { } s && text.SequenceEqual(s) ? s : place = new string(text);
    }

    /// <summary>A text already made, for a reader that only gives strings: what is kept is the one that came first.</summary>
    public static string Of(string text)
    {
        if (text == null || text.Length > Longest) return text;
        if (text.Length == 0) return "";
        ref string place = ref (recent ??= new string[Places])[(uint)text.GetHashCode() % Places];
        return place == text ? place : place = text;
    }
}
