using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Ms2.Ui.Hud;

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
    /// <param name="second">A connection's own link kind that holds a second text (<see cref="ChatSecondText"/>): its whole anchors are
    /// kept in one form when the argument reads, and only their words are kept when it does not; null, or a connection without
    /// such lines, treats the anchor like any other.</param>
    public static string Chat(string html, ChatSecondText second = null)
    {
        if (string.IsNullOrEmpty(html)) return html ?? "";
        var sb = new StringBuilder(html.Length);
        for (int i = 0; i < html.Length; i++)
        {
            char c = html[i];
            if (c == '<')
            {
                if (SecondAnchor(html, i, second) is { } link)
                {
                    // a link cannot hold a link: words with an item link or an emoticon in them stay, without the second text
                    string words = Chat(link.Words);
                    sb.Append(!words.Contains('<') && second.Check(link.Args) != null ? second.Link(link.Args, words) : words);
                    i += link.Length - 1;
                    continue;
                }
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

    static readonly Regex AnchorOpen = new(
        @"\G<a\s+href\s*=\s*(?<q>['""])event:(?<kind>[A-Za-z]+),(?<args>[^'""<>]*)\k<q>\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    /// <summary>The longest words a second text's link may stand around.</summary>
    const int MostWords = 4096;

    /// <summary>The whole anchor of a connection's own kind (<paramref name="second"/>) that begins at <paramref name="at"/>: its argument, the
    /// words up to its own close (they can hold other links) and its length; null for any other text or while the connection has no such kind.</summary>
    internal static (string Args, string Words, int Length)? SecondAnchor(string html, int at, ChatSecondText second)
    {
        if (second == null || second.Kind.Length == 0 || !second.Accepts()) return null;
        var m = AnchorOpen.Match(html, at);
        if (!m.Success || !string.Equals(m.Groups["kind"].Value, second.Kind, StringComparison.OrdinalIgnoreCase)) return null;
        int from = at + m.Length, end = Math.Min(html.Length, from + MostWords), depth = 1;
        for (int i = from; i < end; i++)
        {
            if (html[i] != '<') continue;
            if (string.Compare(html, i, "</a>", 0, 4, StringComparison.OrdinalIgnoreCase) == 0)
            {
                if (--depth == 0) return (m.Groups["args"].Value, html[from..i], i + 4 - at);
            }
            else if (string.Compare(html, i, "<a ", 0, 3, StringComparison.OrdinalIgnoreCase) == 0) depth++;
        }
        return null;
    }

    /// <summary>A chat line's text without any markup, as html text: a link is its words, an emoticon nothing, all else as typed.</summary>
    public static string ChatWords(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains('<')) return Escape(text);
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '<')
            {
                var m = ChatAnchor.Match(text, i);
                if (m.Success && Array.IndexOf(ChatLinkEvents, m.Groups["kind"].Value) >= 0) { sb.Append(m.Groups["text"].Value); i += m.Length - 1; continue; }
                var img = ChatEmoticon.Match(text, i);
                if (img.Success) { i += img.Length - 1; continue; }
            }
            sb.Append(text[i]);
        }
        return Escape(sb.ToString());
    }

    /// <summary>The chat types whose text another player wrote (ChatType: normal, the channel and whisper lines, party,
    /// guild, world, channel, super, guild megaphone, club, the rock-paper-scissors line the server gives back to the field
    /// (0x17, shown in the speaker's balloon), wedding); the others (notices, system and announcements, the event line) are
    /// the server's own text and keep their markup.</summary>
    public static bool IsPlayerChatType(int type) =>
        type is 0 or 1 or 2 or 3 or 4 or 7 or 8 or 0xb or 0xc or 0x10 or 0x12 or 0x14 or 0x17 or 0x19;

    const int MaxDpsNoticeLength = 2048;
    static readonly Regex FormatSlot = new(@"\{(?<idx>[0-9]+)(?::[^}]*)?\}", RegexOptions.CultureInvariant);
    static readonly ConditionalWeakTable<GameTables, Regex[]> dpsNoticeMatchers = new();

    /// <summary>
    /// True when <paramref name="text"/> is a complete Party DPS or Chaos DPS chat summary built from
    /// s_partydps_notice_history_* or s_chaosdps_notice_history_* in <paramref name="tables"/>
    /// (UIPartyDPSDialog::vfunc_28, uipartydialog.cpp:1342-1368; UIChaosDPSDialog::vfunc_28,
    /// uichaosdpsdialog.cpp:238-264; sent via CommandChat kind 7 and rendered bold by UIMessengerBrowser::vfunc_84,
    /// uimessenger.cpp:2837,2957). Only bare &lt;b&gt;/&lt;/b&gt; tags at exact template positions can match, and every
    /// dynamic slot forbids '&lt;' and '&gt;', so arbitrary or injected markup stays escaped.
    /// </summary>
    public static bool IsDpsNotice(string text, GameTables tables)
    {
        if (tables == null || string.IsNullOrEmpty(text) || text.Length > MaxDpsNoticeLength
            || !text.Contains("<b>", StringComparison.OrdinalIgnoreCase))
            return false;
        var matchers = dpsNoticeMatchers.GetValue(tables, BuildDpsNoticeMatchers);
        foreach (var rx in matchers)
        {
            try { if (rx.IsMatch(text)) return true; }
            catch (RegexMatchTimeoutException) { }
        }
        return false;
    }

    /// <summary>Core matcher over one (prefix, row, totalTime) template triple; null/malformed templates never match.</summary>
    public static bool IsDpsNotice(string text, string prefixTemplate, string rowTemplate, string totalTemplate)
    {
        if (string.IsNullOrEmpty(text) || text.Length > MaxDpsNoticeLength
            || !text.Contains("<b>", StringComparison.OrdinalIgnoreCase))
            return false;
        var rx = BuildDpsNoticeRegex(prefixTemplate, rowTemplate, totalTemplate);
        if (rx == null) return false;
        try { return rx.IsMatch(text); }
        catch (RegexMatchTimeoutException) { return false; }
    }

    static Regex[] BuildDpsNoticeMatchers(GameTables tables)
    {
        var list = new List<Regex>(2);
        string prev = null;
        foreach (string key in new[] { "s_partydps", "s_chaosdps" })
        {
            string p = tables.Common(key + "_notice_history_prefix");
            string r = tables.Common(key + "_notice_history_row");
            string tt = tables.Common(key + "_notice_history_total_time");
            string sig = $"{p}\0{r}\0{tt}";
            if (sig == prev) continue;
            prev = sig;
            if (BuildDpsNoticeRegex(p, r, tt) is { } rx) list.Add(rx);
        }
        return list.ToArray();
    }

    static Regex BuildDpsNoticeRegex(string prefixTemplate, string rowTemplate, string totalTemplate)
    {
        if (string.IsNullOrEmpty(prefixTemplate) || string.IsNullOrEmpty(rowTemplate) || string.IsNullOrEmpty(totalTemplate))
            return null;
        if (!OnlyPlainBoldTags(prefixTemplate) || !OnlyPlainBoldTags(rowTemplate) || !OnlyPlainBoldTags(totalTemplate))
            return null;
        string p = TemplateToRegex(prefixTemplate.Trim(), static slot => slot switch
        {
            0 or 1 or 2 => "[0-9]{1,2}",
            3 => @"[^<>\r\n]{1,64}",
            _ => null,
        });
        string r = TemplateToRegex(rowTemplate.Trim(), static slot => slot switch
        {
            0 => "(?:10|[1-9])",
            1 => @"[^<>\r\n]{1,64}",
            2 => @"[0-9.,%\-\s]{0,32}",
            _ => null,
        });
        string tt = TemplateToRegex(totalTemplate.Trim(), static slot => slot == 0 ? "[0-9]{2,}:[0-9]{2}:[0-9]{2}" : null);
        if (p == null || r == null || tt == null) return null;
        return new Regex($@"\A{p}\s*(?:{r}\s*){{0,{PartyDpsController.ShownRows}}}{tt}\z",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    }

    static bool OnlyPlainBoldTags(string template)
    {
        for (int i = 0; i < template.Length; i++)
        {
            if (template[i] == '<')
            {
                if (template.AsSpan(i).StartsWith("<b>", StringComparison.OrdinalIgnoreCase)) { i += 2; continue; }
                if (template.AsSpan(i).StartsWith("</b>", StringComparison.OrdinalIgnoreCase)) { i += 3; continue; }
                return false;
            }
            if (template[i] == '>') return false;
        }
        return true;
    }

    static string TemplateToRegex(string template, Func<int, string> slotPattern)
    {
        var sb = new StringBuilder(template.Length * 2);
        int pos = 0;
        foreach (Match m in FormatSlot.Matches(template))
        {
            if (m.Index > pos) sb.Append(Regex.Escape(template[pos..m.Index]));
            if (!int.TryParse(m.Groups["idx"].ValueSpan, out int idx)) return null;
            string pat = slotPattern(idx);
            if (pat == null) return null;
            sb.Append(pat);
            pos = m.Index + m.Length;
        }
        if (pos < template.Length) sb.Append(Regex.Escape(template[pos..]));
        return sb.ToString();
    }
}
