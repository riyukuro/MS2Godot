namespace Ms2.Avm2.Flash;

/// <summary>
/// Where a line may break between two characters, as the paragraph formatter asks it: ParagraphFormatter::CheckWordWrap
/// (sfr_render_03b.cpp:2007) takes WordWrapHelper::IsLineBreakOpportunityAt(WWT_All, previous, current) for its word wrap
/// point. WWT_All holds WWT_NoHangulWrap, so Hangul wraps by words; other CJK characters (kana, kanji, full-width forms) break
/// on either side, unless the prohibition table says the next one may not start a line or the previous one may not end it.
/// </summary>
public static class WordWrapRules
{
    /// <summary>WordWrapHelper::IsLineBreakOpportunityAt with WWT_All (text_wwhelper.h; @0x14267fce0's table).</summary>
    public static bool IsBreakOpportunity(char previous, char current)
    {
        if (previous == 0) return false;
        return (IsWhiteSpace(previous) || IsAsian(current) || IsAsian(previous) || previous == '-')
            && !Has(current, NonStarting) && !Has(previous, NonTerminating);
    }

    /// <summary>WordWrapHelper::IsAsianChar with WWT_NoHangulWrap (@0x142614650, @0x14264e220): Hangul jamo, compatibility jamo
    /// and syllables are not.</summary>
    public static bool IsAsian(char c)
    {
        if ((c >= 0x1100 && c <= 0x11FF) || (c >= 0x3130 && c <= 0x318F) || (c >= 0xAC00 && c <= 0xD7A3)) return false;
        return (c >= 0x3000 && c <= 0xD7AF) || (c >= 0xF900 && c <= 0xFAFF) || (c >= 0xFF00 && c <= 0xFFDC);
    }

    /// <summary>WordWrapHelper::IsWhiteSpaceChar.</summary>
    public static bool IsWhiteSpace(char c) => c is '\t' or '\r' or ' ' or (char)0x3000;

    /// <summary>The parts of <paramref name="text"/> no line may break inside: cut at every break opportunity, without
    /// the white space each part ends in.</summary>
    public static IEnumerable<string> Unbreakable(string text)
    {
        int start = 0;
        for (int i = 1; i <= text.Length; i++)
        {
            if (i < text.Length && !IsBreakOpportunity(text[i - 1], text[i])) continue;
            int end = i;
            while (end > start && IsWhiteSpace(text[end - 1])) end--;
            while (start < end && IsWhiteSpace(text[start])) start++;
            if (end > start) yield return text[start..end];
            start = i;
        }
    }

    const byte NonStarting = 1, NonTerminating = 2;   // CBI_NonStartingChar, CBI_NonTerminatingChar

    // WordWrapHelper::FindCharWithFlags: the binary search of the exe's table, which keeps U+2122 out of order (so it is
    // not found, as in the client)
    static bool Has(char c, byte flags)
    {
        int left = 0, right = 111;
        while (left <= right)
        {
            int middle = (right - left) / 2 + left;
            var (ch, f) = Table[Math.Min(middle, Table.Length - 1)];
            if (c == ch) return (f & flags) != 0;
            if (c < ch) right = middle - 1;
            else left = middle + 1;
        }
        return false;
    }

    // the prohibition table (exe 0x143a2f490 and 0x143a2f780, 111 entries; the search's right end is 111, one past the
    // last entry, read as the last one here: no char above U+FFE6 is looked up past it)
    const byte S = NonStarting, T = NonTerminating;
    static readonly (int Char, byte Flags)[] Table =
    {
        (0x058A, S), (0x2010, S), (0x2012, S), (0x2013, S), (0x2014, S), (0x2018, T), (0x2019, S), (0x201C, T),
        (0x201D, S), (0x2024, S), (0x2025, S), (0x2026, S), (0x2027, S), (0x2032, S), (0x2033, S), (0x2035, T),
        (0x20A7, T), (0x2103, S), (0x2109, S), (0x2116, T), (0x2212, T), (0x2213, T), (0x2122, S), (0x2574, S),
        (0x266F, T), (0x3001, S), (0x3002, S), (0x3005, S), (0x3008, T), (0x3009, S), (0x300A, T), (0x300B, S),
        (0x300C, T), (0x300D, S), (0x300E, T), (0x300F, S), (0x3010, T), (0x3011, S), (0x3012, T), (0x3014, T),
        (0x3015, S), (0x301C, S), (0x301D, T), (0x301E, S), (0x301F, S), (0x3041, S), (0x3043, S), (0x3045, S),
        (0x3047, S), (0x3049, S), (0x3063, S), (0x3083, S), (0x3085, S), (0x3087, S), (0x308E, S), (0x309B, S),
        (0x309C, S), (0x309D, S), (0x309E, S), (0x30A1, S), (0x30A3, S), (0x30A5, S), (0x30A7, S), (0x30A9, S),
        (0x30C3, S), (0x30E3, S), (0x30E5, S), (0x30E7, S), (0x30EE, S), (0x30F5, S), (0x30F6, S), (0x30FB, S),
        (0x30FC, S), (0x30FD, S), (0x30FE, S), (0xFDFC, S), (0xFE50, S), (0xFE51, S), (0xFE52, S), (0xFE54, S),
        (0xFE55, S), (0xFE56, S), (0xFE57, S), (0xFE59, T), (0xFE5A, S), (0xFE5B, T), (0xFE5C, S), (0xFE5D, T),
        (0xFE5E, S), (0xFE6A, S), (0xFF01, S), (0xFF04, T), (0xFF05, S), (0xFF08, T), (0xFF09, S), (0xFF0C, S),
        (0xFF0E, S), (0xFF1A, S), (0xFF1B, S), (0xFF1F, S), (0xFF20, T), (0xFF3B, T), (0xFF3D, S), (0xFF5B, T),
        (0xFF5D, S), (0xFF61, S), (0xFF64, S), (0xFFE0, (byte)(S | T)), (0xFFE1, T), (0xFFE5, T), (0xFFE6, T),
    };
}
