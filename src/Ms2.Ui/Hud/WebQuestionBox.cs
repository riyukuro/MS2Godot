using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>
/// The question before a web address opens (<see cref="WebQuestions"/>), as a message box of the game: who wants it, the site, the whole
/// address, what is special about it, and "Always open this site". The box is a guarded one (<see cref="MessageBoxData.Guarded"/>), and a
/// long address scrolls in it. The address is somebody else's text: nothing in it becomes markup.
/// </summary>
public static partial class WebQuestionBox
{
    /// <summary>"Open" takes no press before the box was seen this long: it can come up under a finger or a mouse that is already on its way.</summary>
    public const double WaitSeconds = 0.7;
    /// <summary>The box with two checks: the one that grows with its message and scrolls it. The row of the second check is left out.</summary>
    const int BoxType = 0x19;
    const int Centre = 1;
    const int SiteSize = 24, LongSiteSize = 18, AddressSize = 12;
    /// <summary>A site of more letters takes the smaller size and breaks; an address of more letters stands under the warnings, or it
    /// would push them out of sight.</summary>
    const int LongSite = 26, LongAddress = 150;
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

    [GeneratedRegex(@"\A(?:[a-z0-9-]+\.)+[a-z]{2,}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SiteName();

    /// <summary>The same words without markup, for the page that has to ask before the game's art is there.</summary>
    public static string Plain(WebAsk ask) =>
        Who(ask.Reason) + "\n" + ask.Address.Site + "\n" + ask.Address.Target + string.Concat(Notes(ask.Address).Select(static n => "\n! " + n));

    /// <summary>The box for <paramref name="ask"/>. It answers once it is gone, however it goes: with a no unless "Open" was pressed.</summary>
    /// <param name="percent">The text size option. The box scales its own size by it, not one that a text names.</param>
    public static MessageBoxData Make(WebAsk ask, int percent = 100)
    {
        string site = ask.Address.Site, address = ask.Address.Target;
        var text = new StringBuilder();
        void Line(string words, string color, int size = 0)
        {
            if (text.Length > 0) text.Append('\n');
            text.Append("<font color='").Append(color).Append('\'');
            if (size > 0) text.Append(" size='").Append((size * Math.Max(100, percent) / 100).ToString(CultureInfo.InvariantCulture)).Append('\'');
            text.Append('>').Append(PlayerText.Attribute(words)).Append("</font>");
        }
        Line(Who(ask.Reason), White);
        Line(site, Gold, site.Length > LongSite ? LongSiteSize : SiteSize);
        bool last = address.Length > LongAddress;
        if (!last) Line(address, Grey, AddressSize);
        foreach (string note in Notes(ask.Address)) Line("! " + note, Warning);
        if (last) Line(address, Grey, AddressSize);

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
