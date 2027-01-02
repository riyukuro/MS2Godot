namespace Ms2.Net;

/// <summary>An http or https address out of a packet, a table or a page, read without trusting the text.</summary>
public static class WebUri
{
    /// <summary>The address, or null for anything that is not a whole http or https one. The start is looked at before .NET reads the
    /// rest: a text that starts with "//" is a file's path to it on Linux, and one with a direction mark behind that makes
    /// <see cref="Uri.TryCreate(string, UriKind, out Uri)"/> itself throw.</summary>
    public static Uri Read(string url)
    {
        if (url == null) return null;
        var start = url.AsSpan().TrimStart();
        if (!start.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !start.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        try { return Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) ? u : null; }
        catch (IndexOutOfRangeException) { return null; }
    }
}
