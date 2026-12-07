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

    /// <summary>Chat emoticon image tag built by UIMessenger::TypeEmoticon (@0x141a10010, client/ms2/uimessenger.cpp:1448)
    /// and UIGroupMessenger::SendEmoticonImage (@0x14194afc0, client/ms2/uigroupmessenger.cpp:936):
    /// &lt;img src='img://emoticon:&lt;id&gt;' vspace='...' [width='...' height='...'] /&gt;
    /// (GFxImageLoader::Protocol::Parse type 5, gfxui/gfximageloader.h:9).</summary>
    static readonly Regex ChatEmoticon = new(
        @"\G<img src='img://emoticon:(?<id>[0-9]{1,10})' vspace='(?<vs>-?[0-9]{1,3})'(?: width='(?<w>[0-9]{1,3})' height='(?<h>[0-9]{1,3})')? {1,2}/>",
        RegexOptions.CultureInvariant);

    static bool ValidEmoticonBounds(Match m) =>
        uint.TryParse(m.Groups["id"].ValueSpan, out _)
        && int.TryParse(m.Groups["vs"].ValueSpan, out int vs) && vs is >= -100 and <= 100
        && (!m.Groups["w"].Success || (int.TryParse(m.Groups["w"].ValueSpan, out int w) && w <= 256
                                       && int.TryParse(m.Groups["h"].ValueSpan, out int h) && h <= 256));

    /// <summary>
    /// A chat line's text (after the P, BR, TEXTFORMAT and FONT tags are removed): every "&lt;" and "&gt;" is escaped except
    /// those of a whole item, achievement, bill or meret market anchor, "&lt;A HREF="event:itemTooltip,..."&gt;[name]&lt;/A&gt;",
    /// whose target is one of those four events and whose text holds no tag, or a chat emoticon sticker tag,
    /// "&lt;img src='img://emoticon:&lt;id&gt;' vspace='...' [width='...' height='...'] /&gt;". Those tags are kept byte for
    /// byte, so link colouring, tooltip clicks, server uid checks and inline chat stickers still work. Any other tag, anchor,
    /// image protocol or event is shown as the text it was typed as.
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
                var img = ChatEmoticon.Match(html, i);
                if (img.Success && ValidEmoticonBounds(img))
                {
                    sb.Append(img.Value);
                    i += img.Length - 1;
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
