using System.Text;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>
/// The lines of an extended server that come translated. The server sends the words already in the reader's language, in the stock chat
/// packet, with a link around them that holds what the sender typed; nothing goes out from here and no other service is asked. The
/// link's argument is the original, percent-escaped. The chat shows the translated words (hover, or a tap on the phone, shows the
/// original) or, when the player turned the translations off, the original in their place. What the player types is translated by the
/// server all the same: that is not in the client's hands, and the option's text says so.
/// <para>A link that does not read (bad escapes, bytes that are no text, nothing in it, too long) loses its link and keeps its words, and
/// is told once.</para>
/// </summary>
public sealed class TranslatedChat
{
    /// <summary>The link kind that holds the original.</summary>
    public const string Kind = "original";
    /// <summary>The longest argument and the longest original a link may hold.</summary>
    public const int MostArgument = 3072, MostText = 1000;

    readonly MessengerBrowser browser;
    readonly Func<bool> original;
    bool last, told;

    TranslatedChat(MessengerBrowser browser, Func<bool> original) => (this.browser, this.original, last) = (browser, original, original());

    /// <summary>The chat browser takes this server's lines: the link kind is read while the feature is on, and the original takes the
    /// place of the words while <paramref name="original"/> says so.</summary>
    public static TranslatedChat Attach(MessengerBrowser browser, ExtendedFeatures features, Func<bool> original, Action<string> log)
    {
        TranslatedChat made = null;
        browser.SecondText = new ChatSecondText
        {
            Kind = Kind,
            Accepts = () => features.On(ExtendedFeature.TranslatedChat),
            Instead = original,
            Read = Read,
            Write = Uri.EscapeDataString,
            Bad = length =>
            {
                if (made == null || made.told) return;
                made.told = true;
                log?.Invoke("a chat line's link with the original does not read (" + length + " characters); its words are kept without it");
            },
        };
        return made = new TranslatedChat(browser, original);
    }

    /// <summary>The player's choice may have changed: the kept lines are drawn again with the words or the original.</summary>
    public void Sync()
    {
        bool now = original();
        if (now == last) return;
        last = now;
        browser.RefreshStreamerMode();
    }

    static readonly UTF8Encoding Strict = new(false, true);

    /// <summary>The original in a link's argument, null when the argument is no such thing: percent-escaped text of the unreserved
    /// characters and "%XX" bytes only, UTF-8 without a broken sequence, 1 to <see cref="MostText"/> characters, no control character.</summary>
    public static string Read(string args)
    {
        if (string.IsNullOrEmpty(args) || args.Length > MostArgument) return null;
        var bytes = new List<byte>(args.Length);
        for (int i = 0; i < args.Length; i++)
        {
            char c = args[i];
            if (c == '%')
            {
                if (i + 2 >= args.Length || !Hex(args[i + 1], out int hi) || !Hex(args[i + 2], out int lo)) return null;
                bytes.Add((byte)(hi << 4 | lo));
                i += 2;
            }
            else if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_' or '.' or '~') bytes.Add((byte)c);
            else return null;
        }
        string text;
        try { text = Strict.GetString(bytes.ToArray()); }
        catch (ArgumentException) { return null; }
        if (text.Length is 0 or > MostText) return null;
        foreach (char c in text) if (char.IsControl(c)) return null;
        return text;
    }

    static bool Hex(char c, out int value)
    {
        value = c is >= '0' and <= '9' ? c - '0' : c is >= 'a' and <= 'f' ? c - 'a' + 10 : c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;
        return value >= 0;
    }
}
