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
    /// <summary>A link of the kind was malformed (told with the argument's length): the owner logs it once.</summary>
    public Action<int> Bad { get; init; }

    /// <summary>A link (without "event:") of this kind.</summary>
    public bool Matches(string link) => !string.IsNullOrEmpty(link) && Accepts() && link.Length > Kind.Length
        && link[Kind.Length] == ',' && link.StartsWith(Kind, StringComparison.Ordinal);

    /// <summary>The second text of a link, as html text (no markup of its own); null for a link that is none or malformed.</summary>
    public string Say(string link) => Matches(link) && Read(link[(Kind.Length + 1)..]) is { Length: > 0 } text ? PlayerText.Escape(text) : null;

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
        if (string.IsNullOrEmpty(html) || !Instead() || !Accepts()) return html;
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
            if (string.IsNullOrEmpty(text)) sb.Append(html, at, close + 4 - at); else sb.Append(PlayerText.Escape(text));
            from = close + 4;
            at = html.IndexOf(open, from, StringComparison.OrdinalIgnoreCase);
        }
        return sb.Append(html, from, html.Length - from).ToString();
    }
}
