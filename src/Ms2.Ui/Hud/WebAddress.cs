using System.Globalization;

namespace Ms2.Ui.Hud;

/// <summary>
/// An http or https address somebody gave us, in the one form the question shows and the browser gets
/// (<see cref="WebQuestions"/>). The form is ASCII without spaces: a host in another alphabet is its "xn--" name, so a
/// look-alike letter shows, and every other character outside ASCII is %XX. It is stricter than
/// <see cref="WebPage.Target"/> where two programs could read two different sites in one address, and takes addresses
/// <see cref="ChatWebLinks.Check"/> refuses (an own network, a user name before the site, a long query): a server may have
/// a use for them, and the question says what is special about them.
/// </summary>
/// <param name="Target">The whole address as it opens.</param>
/// <param name="Site">The host, and the port when it is not the scheme's own.</param>
/// <param name="Host">The host alone.</param>
/// <param name="Port">The port, also the scheme's own.</param>
/// <param name="Https">The page is encrypted.</param>
/// <param name="HasUser">Text stands before an '@' in front of the site ("https://www.example.com@other.example").</param>
/// <param name="OwnNetwork">The site is the player's own computer or network.</param>
public sealed record WebAddress(string Target, string Site, string Host, int Port, bool Https, bool HasUser, bool OwnNetwork)
{
    /// <summary>A longer address does not open: nobody can read it, and some systems cut it on the way to the browser.</summary>
    public const int MaxLength = 4000;

    /// <summary>The port is not the scheme's own.</summary>
    public bool OddPort => Port != (Https ? 443 : 80);

    /// <summary>A part of the host is written in another alphabet ("xn--").</summary>
    public bool OtherAlphabet => Host.StartsWith("xn--", StringComparison.OrdinalIgnoreCase) || Host.Contains(".xn--", StringComparison.OrdinalIgnoreCase);

    /// <summary>What a remembered answer is for: this host, this port, nothing below or beside it.</summary>
    public string Key => Host + ":" + Port.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether <paramref name="next"/> is a page of the same site: the same host and port, or its encrypted form.</summary>
    public bool SameSite(WebAddress next) =>
        next != null && next.Host == Host && (next.Port == Port && next.Https == Https || !Https && Port == 80 && next.Https && next.Port == 443);

    /// <summary>The address of <paramref name="url"/>, or null when it does not open.</summary>
    public static WebAddress Read(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > MaxLength) return null;
        try
        {
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return null;
            bool https = u.Scheme == Uri.UriSchemeHttps;
            if (!https && u.Scheme != Uri.UriSchemeHttp) return null;
            string host = u.IdnHost.ToLowerInvariant();
            if (u.HostNameType == UriHostNameType.IPv6)
            {
                host = host.Trim('[', ']');
                foreach (char c in host) if (!char.IsAsciiHexDigit(c) && c is not (':' or '.')) return null;   // a zone
                host = "[" + host + "]";
            }
            else if (u.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4) || !ChatWebLinks.IsHostName(host, u.HostNameType)) return null;
            string user = u.GetComponents(UriComponents.UserInfo, UriFormat.UriEscaped).Replace("@", "%40").Replace("\\", "%5C");
            string site = u.IsDefaultPort ? host : host + ":" + u.Port.ToString(CultureInfo.InvariantCulture);
            string rest = u.GetComponents(UriComponents.PathAndQuery | UriComponents.Fragment, UriFormat.UriEscaped).Replace("\\", "%5C");
            string target = u.Scheme + "://" + (user.Length > 0 ? user + "@" : "") + site + rest;
            if (target.Length > MaxLength || target.AsSpan().IndexOfAnyExceptInRange('!', '~') >= 0) return null;
            // the finished form must read as the same site again
            if (!Uri.TryCreate(target, UriKind.Absolute, out var again) || again.Port != u.Port
                || !string.Equals(again.IdnHost.Trim('[', ']'), host.Trim('[', ']'), StringComparison.OrdinalIgnoreCase)) return null;
            return new WebAddress(target, site, host, u.Port, https, user.Length > 0, ChatWebLinks.IsOwnNetwork(host));
        }
        catch (Exception e) when (e is UriFormatException or ArgumentException or InvalidOperationException) { return null; }
    }
}
