using System.Text;

namespace Ms2.Ui.Hud;

/// <summary>
/// A chat line whose words come with a second text inside a link: the connection that sends such lines names the link kind, says
/// how to read the text out of the link's argument, and whether the player wants it put in place of the words. The chat knows
/// nothing else of where the lines come from; with no <see cref="Accepts"/> answer a link of that kind is the player's typed
/// markup like any other and is shown as text.
/// </summary>
public sealed class ChatSecondText
{
    /// <summary>The link kind, the word in front of the first comma of the link.</summary>
    public string Kind { get; init; } = "";
    /// <summary>The connection sends such links now.</summary>
    public Func<bool> Accepts { get; init; } = static () => false;
    /// <summary>The player wants the second text shown in place of the words.</summary>
    public Func<bool> Instead { get; init; } = static () => false;
    /// <summary>The text in a link's argument, null when it is malformed.</summary>
    public Func<string, string> Read { get; init; } = static _ => null;
    /// <summary>The argument that holds a text, the way back of <see cref="Read"/>.</summary>
    public Func<string, string> Write { get; init; } = static _ => "";
    /// <summary>A link of the kind was malformed (told with the argument's length): the owner logs it once.</summary>
    public Action<int> Bad { get; init; }

    /// <summary>A link (without "event:") of this kind.</summary>
    public bool Matches(string link) => !string.IsNullOrEmpty(link) && Accepts() && link.Length > Kind.Length
        && link[Kind.Length] == ',' && link.StartsWith(Kind, StringComparison.Ordinal);

    /// <summary>The second text of a link, as html text (no markup of its own); null for a link that is none or malformed.</summary>
    public string Say(string link) => Matches(link) && Read(link[(Kind.Length + 1)..]) is { Length: > 0 } text ? PlayerText.ChatWords(text) : null;

    /// <summary>The one form the chat keeps a link of the kind in.</summary>
    public string Link(string args, string words) => "<a href='event:" + Kind + "," + args + "'>" + words + "</a>";

    /// <summary>The words now shown in place of a link's are the second text.</summary>
    public bool Swaps => Instead() && Accepts();

    /// <summary>A line through the chat's word filter: the second text is masked as the words are, though the filter
    /// passes over what stands in a tag. A line without a link of the kind goes through whole. Null when the filter hides a part of it.</summary>
    public string Filter(string html, Func<string, string> filter)
    {
        if (string.IsNullOrEmpty(html) || !html.Contains("event:" + Kind + ",", StringComparison.OrdinalIgnoreCase) || !Accepts()) return filter(html);
        var sb = new StringBuilder(html.Length);
        int from = 0;
        bool Plain(int to)
        {
            if (to <= from) return true;
            if (filter(html[from..to]) is not { } piece) return false;
            sb.Append(piece);
            return true;
        }
        for (int at = html.IndexOf('<'); at >= 0; at = at < html.Length ? html.IndexOf('<', at) : -1)
        {
            if (PlayerText.SecondAnchor(html, at, this) is not { } link) { at++; continue; }
            if (!Plain(at)) return null;
            if (filter(link.Words) is not { } words) return null;
            string args = link.Args;
            if (Read(args) is { Length: > 0 } text)
            {
                if (filter(text) is not { } masked) return null;
                if (masked != text) args = Write(masked);
            }
            sb.Append(Link(args, words));
            from = at += link.Length;
        }
        return Plain(html.Length) ? sb.ToString() : null;
    }

    /// <summary>The text of a link whose argument <see cref="Read"/> takes, or null; a malformed one is told to <see cref="Bad"/>.</summary>
    public string Check(string args)
    {
        if (!Accepts()) return null;
        string text = Read(args);
        if (string.IsNullOrEmpty(text)) Bad?.Invoke(args.Length);
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>The line with each link of the kind replaced by its second text, when the player wants that; as it is otherwise.</summary>
    public string Apply(string html)
    {
        if (string.IsNullOrEmpty(html) || !Swaps) return html;
        string open = "<a href='event:" + Kind + ",";
        int at = html.IndexOf(open, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return html;
        var sb = new StringBuilder(html.Length);
        int from = 0;
        while (at >= 0)
        {
            int argEnd = html.IndexOf('\'', at + open.Length), close = argEnd < 0 ? -1 : html.IndexOf("</a>", argEnd, StringComparison.OrdinalIgnoreCase);
            if (close < 0) break;
            string text = Read(html[(at + open.Length)..argEnd]);
            sb.Append(html, from, at - from);
            if (string.IsNullOrEmpty(text)) sb.Append(html, at, close + 4 - at); else sb.Append(PlayerText.ChatWords(text));
            from = close + 4;
            at = html.IndexOf(open, from, StringComparison.OrdinalIgnoreCase);
        }
        return sb.Append(html, from, html.Length - from).ToString();
    }
}
