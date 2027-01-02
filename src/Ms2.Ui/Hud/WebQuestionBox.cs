using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>
/// The question before a web address opens (<see cref="WebQuestions"/>), as a message box of the game: who wants it, the site, the
/// address, what is special about it, and "Always open this site". The box is a guarded one (<see cref="MessageBoxData.Guarded"/>). A site
/// that is too long loses its front, for its end says whose it is; a long address loses its end, and opens whole all the same. The address
/// is somebody else's text: nothing in it becomes markup.
/// </summary>
public static partial class WebQuestionBox
{
    /// <summary>"Open" takes no press before the box was seen this long: it can come up under a finger or a mouse that is already on its way.</summary>
    public const double WaitSeconds = 0.7;
    /// <summary>The box with two checks: the one that grows with its message. The row of the second check is left out.</summary>
    public const int BoxType = 0x19;
    const int Centre = 1;
    const int SiteSize = 24, LongSiteSize = 18, AddressSize = 12, GapSize = 6;
    /// <summary>The size of the box's own text: a site is not written smaller to stay on one line.</summary>
    const int LeastSiteSize = 14;
    /// <summary>The width a line of the message has, and that of a letter of common width as a part of its size.</summary>
    const double LineRoom = 320, LetterWide = 0.53;
    /// <summary>How much of a site, of an address and of the text before its '@' is shown, in letters of common width (<see cref="Wide"/>):
    /// about two lines of the site and three of the address.</summary>
    internal const double MostSite = 70, MostAddress = 150, MostUser = 24;
    /// <summary>A name before the '@' is repeated up to this length.</summary>
    const int LongestName = 60;
    const string White = "#EEEEEE", Gold = "#FFCE46", Grey = "#C9C9C9", Warning = "#FF9646";

    public static string Yes => OwnWords.Of("Open");
    public static string No => OwnWords.Of("Do not open");

    static string Who(WebReason reason) => reason switch
    {
        WebReason.Press => OwnWords.Of("This button opens a web page the server chose."),
        WebReason.ChatLink or WebReason.Player => OwnWords.Of("Another player posted this link."),
        _ => OwnWords.Of("The server wants to open a web page."),
    };

    /// <summary>What is said about the address, in the order it stands there.</summary>
    public static IEnumerable<string> Notes(WebAddress a)
    {
        if (a.HasUser) yield return NameBefore(a) is { } name ? OwnWords.Of("This is not {0}.", name) : OwnWords.Of("The text before the @ is not the site.");
        if (a.OtherAlphabet) yield return OwnWords.Of("The name may imitate a site you know.");
        if (a.OddPort) yield return OwnWords.Of("The site uses the unusual port {0}.", a.Port.ToString(CultureInfo.InvariantCulture));
        if (a.OwnNetwork) yield return OwnWords.Of("The site is on your own computer or network.");
        if (!a.Https) yield return OwnWords.Of("The connection is not encrypted.");
    }

    /// <summary>The text before the '@' when it looks like the name of a site, else null.</summary>
    static string NameBefore(WebAddress a)
    {
        int from = a.Target.IndexOf("://", StringComparison.Ordinal) + 3, to = a.Target.IndexOf('@');
        if (to <= from) return null;
        string name = a.Target[from..to];
        if (name.IndexOf(':') is >= 0 and var colon) name = name[..colon];
        return name.Length <= LongestName && SiteName().IsMatch(name) ? name.ToLowerInvariant() : null;
    }

    const string Cut = "...";
    /// <summary>How many letters of common width this one is as wide as.</summary>
    static double Wide(char c) => char.IsAsciiLetterUpper(c) || c is 'm' or 'w' or '@' or '%' or '&' ? 1.5 : 1;
    internal static double Wide(string s) { double sum = 0; foreach (char c in s) sum += Wide(c); return sum; }

    /// <summary>A text of at most this width, its end or its front left out.</summary>
    internal static string Short(string s, double most, bool front = false)
    {
        if (Wide(s) <= most) return s;
        double room = most - Cut.Length;
        int n = 0;
        for (; n < s.Length; n++) if ((room -= Wide(front ? s[^(n + 1)] : s[n])) < 0) break;
        return front ? Cut + s[^n..] : s[..n] + Cut;
    }

    /// <summary>The site as the question shows it. Its end, which says whose it is, is always there.</summary>
    public static string Site(WebAddress a) => Short(a.Site, MostSite, front: true);

    /// <summary>The largest size that keeps the site on one line; one that is too long for that breaks, and is large again.</summary>
    internal static int SizeOf(string site, int percent)
    {
        int fits = (int)(LineRoom / (LetterWide * Wide(site) * Math.Max(100, percent) / 100));
        return fits < LeastSiteSize ? LongSiteSize : Math.Min(SiteSize, fits);
    }

    /// <summary>The address as the question shows it: the site in it is never the part left out.</summary>
    public static string Address(WebAddress a)
    {
        int from = a.Target.IndexOf("://", StringComparison.Ordinal) + 3, end = a.Target.IndexOfAny(['/', '?', '#'], from);
        int site = a.HasUser ? a.Target.LastIndexOf('@', (end < 0 ? a.Target.Length : end) - 1) + 1 : from;
        string user = a.HasUser ? Short(a.Target[from..(site - 1)], MostUser) + "@" : "";
        return Short(a.Target[..from] + user + Site(a) + a.Target[(site + a.Site.Length)..], MostAddress);
    }

    [GeneratedRegex(@"\A(?:[a-z0-9-]+\.)+[a-z]{2,}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SiteName();

    /// <summary>The same words without markup, for the page that has to ask before the game's art is there.</summary>
    public static string Plain(WebAsk ask) =>
        Who(ask.Reason) + "\n" + Site(ask.Address) + "\n" + Address(ask.Address) + string.Concat(Notes(ask.Address).Select(static n => "\n! " + n));

    /// <summary>The box for <paramref name="ask"/>. It answers once it is gone, however it goes: with a no unless "Open" was pressed.</summary>
    /// <param name="percent">The text size option. The box enlarges every text by it, also one whose size is named here; what it is asked
    /// for is the size at which the site still has room on one line.</param>
    public static MessageBoxData Make(WebAsk ask, int percent = 100)
    {
        string site = Site(ask.Address);
        var text = new StringBuilder();
        void Line(string words, string color, int size = 0)
        {
            if (text.Length > 0) text.Append('\n');
            text.Append("<font color='").Append(color).Append('\'');
            if (size > 0) text.Append(" size='").Append(size.ToString(CultureInfo.InvariantCulture)).Append('\'');
            text.Append('>').Append(PlayerText.Attribute(words)).Append("</font>");
        }
        Line(Who(ask.Reason), White);
        Line(site, Gold, SizeOf(site, percent));
        Line(Address(ask.Address), Grey, AddressSize);
        // a little air over the warnings, and under them where no check box follows
        bool warned = false;
        foreach (string note in Notes(ask.Address))
        {
            if (!warned) Line(" ", Warning, GapSize);
            warned = true;
            Line("! " + note, Warning);
        }
        if (warned && !ask.CanRemember) Line(" ", Warning, GapSize);

        bool yes = false, always = false;
        var box = MessageBoxQueue.CreateWithCallback(text.ToString(), BoxType, (button, data) =>
        {
            yes = button == 0;
            always = data.Check0Selected;
            return true;
        });
        box.Align = Centre;
        box.GuardSeconds = WaitSeconds;
        box.SetButtonLabels(Yes, No, "");
        if (ask.CanRemember) box.SetCheckbox0(OwnWords.Of("Always open this site"), false);
        box.Ended = () => ask.Answer(yes, always);
        return box;
    }
}
