using System.Text;
using System.Text.RegularExpressions;

namespace Ms2.Ui;

/// <summary>
/// The one rule for text another player wrote that is drawn as html. The client hands such text to its movies as it
/// arrives, and a text field makes every "&lt;a href='event:..'&gt;" in it a live link (one click opens a page through the
/// externalWeb / webPage events, or runs any other event the dialog answers); its own send escapes "&lt;" and "&gt;" only
/// on the typing side (texttohtml.cpp:708, FUN_141842320), so the markup of a modified client arrives raw. Here a player's
/// text is shown as typed: <see cref="Escape"/> for a plain field, <see cref="Chat"/> for the chat line (which keeps the
/// real item, achievement, bill and meret market links the sender's input builds) and <see cref="Attribute"/> for a name put
/// inside an href. Text the server or the data tables make (notices, mail of the system, quest text) never goes through
/// here: it keeps its links.
/// </summary>
public static class PlayerText
{
    /// <summary>FUN_141842320 (texttohtml.cpp:708): "&lt;" and "&gt;" as their entities; null is "".</summary>
    public static string Escape(string text) => (text ?? "").Replace("<", "&lt;").Replace(">", "&gt;");

    /// <summary>
    /// A player's name inside a quoted href value (event:userSelect,{name},..): a quote, an angle bracket or an ampersand
    /// is its entity, so the name cannot end the attribute or the tag. The movie reads the entities back when it takes the
    /// link text, so the event still carries the name as it is.
    /// </summary>
    public static string Attribute(string text) =>
        (text ?? "").Replace("&", "&amp;").Replace("'", "&apos;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");

    /// <summary>The links a chat line may carry: HasChatLink's four (MessengerController.HasChatLink, chatlinkhelpers.cpp:208),
    /// the only ones the client's input builds (FUN_140d2e2b0, FUN_140d2e090).</summary>
    static readonly string[] ChatLinkEvents = { "itemTooltip", "achieveTooltip", "billDialog", "searchFromMeratmarket" };

    static readonly Regex ChatAnchor = new(
        @"\G<a\s+href\s*=\s*(?<q>['""])event:(?<kind>[A-Za-z]+),(?<args>[^'""<>]*)\k<q>\s*>(?<text>[^<]*)</a>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// A chat line's text (after the P, BR, TEXTFORMAT and FONT tags are removed): every "&lt;" and "&gt;" is escaped except
    /// those of a whole item, achievement, bill or meret market anchor, "&lt;A HREF="event:itemTooltip,..."&gt;[name]&lt;/A&gt;",
    /// whose target is one of those four events and whose text holds no tag. That anchor is kept byte for byte, so the
    /// link colouring, the tooltip click and the server's own uid check still read it. Any other tag, anchor or event is
    /// shown as the text it was typed as.
    /// </summary>
    public static string Chat(string html)
    {
        if (string.IsNullOrEmpty(html)) return html ?? "";
        var sb = new StringBuilder(html.Length);
        for (int i = 0; i < html.Length; i++)
        {
            char c = html[i];
            if (c == '<')
            {
                var m = ChatAnchor.Match(html, i);
                if (m.Success && Array.IndexOf(ChatLinkEvents, m.Groups["kind"].Value) >= 0)
                {
                    sb.Append(m.Value);
                    i += m.Length - 1;
                    continue;
                }
                sb.Append("&lt;");
            }
            else if (c == '>') sb.Append("&gt;");
            else sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>The chat types whose text another player wrote (ChatType: normal, the channel and whisper lines, party,
    /// guild, world, channel, super, guild megaphone, club, the rock-paper-scissors line the server gives back to the field
    /// (0x17, shown in the speaker's balloon), wedding); the others (notices, system and announcements, the event line) are
    /// the server's own text and keep their markup.</summary>
    public static bool IsPlayerChatType(int type) =>
        type is 0 or 1 or 2 or 3 or 4 or 7 or 8 or 0xb or 0xc or 0x10 or 0x12 or 0x14 or 0x17 or 0x19;
}
