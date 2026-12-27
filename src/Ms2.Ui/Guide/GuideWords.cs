using System.Text;

namespace Ms2.Ui.Guide;

/// <summary>Cuts a guide's text where a row may end, for a line that goes on in the next row (a phone's).</summary>
public static class GuideWords
{
    const string StaysBehind = ".,!?:;)]}%。、，．！？：；）」』】〉》…";

    /// <summary>The words of a text with the space behind them, each with the colour it stands in; a line break is a word of its own.
    /// In Chinese and Japanese, written without spaces, every letter may begin a row, a full stop never.</summary>
    public static List<string> Split(string html)
    {
        var words = new List<string>();
        var open = new List<string>();
        var word = new StringBuilder();
        bool ends = false;
        for (int i = 0; i < html.Length; i++)
        {
            char c = html[i];
            if (c == '<' && html.IndexOf('>', i) is var end and > 0)
            {
                string tag = html[i..(end + 1)];
                i = end;
                if (tag.StartsWith("<br", StringComparison.OrdinalIgnoreCase)) { Close(); words.Add("\n"); continue; }
                bool closing = tag.StartsWith("</", StringComparison.Ordinal);
                if (!closing && ends) Close();
                if (closing && open.Count > 0) open.RemoveAt(open.Count - 1);
                else if (!closing && !tag.EndsWith("/>", StringComparison.Ordinal)) open.Add(tag);
                if (word.Length > 0) word.Append(tag);
                continue;
            }
            if (c == '\r') continue;
            if (c == '\n') { Close(); words.Add("\n"); continue; }
            bool space = c == ' ', wide = IsWide(c);
            if (word.Length > 0 && !space && StaysBehind.IndexOf(c) < 0 && (ends || wide)) Close();
            if (word.Length == 0) foreach (string tag in open) word.Append(tag);
            word.Append(c);
            ends = space || wide;
        }
        Close();
        return words;

        void Close()
        {
            if (word.Length > 0)
            {
                for (int k = open.Count - 1; k >= 0; k--) word.Append("</").Append(NameOf(open[k])).Append('>');
                words.Add(word.ToString());
            }
            word.Clear();
            ends = false;
        }
    }

    static string NameOf(string tag)
    {
        int end = tag.IndexOfAny([' ', '>'], 1);
        return tag[1..end];
    }

    /// <summary>Letters of writing that has no spaces; Korean has them.</summary>
    static bool IsWide(char c) => c is >= '\u3040' and <= '\u30ff' or >= '\u3400' and <= '\u9fff' or >= '\uff10' and <= '\uff5a';
}
