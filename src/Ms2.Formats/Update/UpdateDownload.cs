using System.Net;
using System.Text;
using Ms2.Formats.Options;

namespace Ms2.Formats.Update;

/// <summary>
/// Fetches a release's archive from the repository the update check reads, and only from there: HTTPS, the hosts named here (also after
/// a redirect, each of which is looked at), a cap on every answer, and nothing about the player or the PC in a request. The archive's
/// SHA-256 has to be the one SHA256SUMS.txt of the same release gives for it before anybody opens it.
/// </summary>
public sealed class UpdateDownload(HttpClient client, string repository, string loopback = null)
{
    public const string SumsName = "SHA256SUMS.txt";
    public const long MostArchiveBytes = 1L << 30;
    const int MostSumsBytes = 64 << 10, MostRedirects = 5;
    /// <summary>github.com sends a release's file on to one of the other two.</summary>
    public static readonly string[] Hosts = ["github.com", "release-assets.githubusercontent.com", "objects.githubusercontent.com"];

    /// <summary>No bytes for this long is a dead line.</summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The name of a release's archive for this system; null for a tag without one.</summary>
    public static string ArchiveName(string tag, bool windows) =>
        tag != null && UpdateCheck.IsClientReleaseTag(tag) && tag.StartsWith("client-", StringComparison.Ordinal)
            ? "MS2Godot-" + tag["client-".Length..] + (windows ? "-windows-x86_64.zip" : "-linux-x86_64.tar.xz") : null;

    Uri Asset(string tag, string name) => new((loopback ?? "https://github.com").TrimEnd('/') + $"/{repository}/releases/download/{tag}/{name}");

    bool Allowed(Uri at)
    {
        if (at.UserInfo.Length > 0) return false;
        if (loopback != null && at.IsLoopback) return true;     // the tests' own server
        return at.Scheme == Uri.UriSchemeHttps && at.IsDefaultPort && Hosts.Contains(at.Host, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The SHA-256 a sums file gives for a name; null when it has none or two.</summary>
    public static string SumOf(string sums, string name)
    {
        string found = null;
        foreach (string raw in sums.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length < 67 || line[64] != ' ' || line[65] is not (' ' or '*') || line[66..] != name) continue;
            if (found != null || !PackageList.IsSha256(line[..64])) return null;
            found = line[..64];
        }
        return found;
    }

    /// <summary>Downloads the archive to <paramref name="path"/> and checks it; <paramref name="progress"/> hears the bytes that came and those
    /// there are (0 = not told). Throws and leaves no file otherwise.</summary>
    public async Task FetchAsync(string tag, string name, string path, Action<long, long> progress, Action<long> room, CancellationToken stop)
    {
        if (!UpdateCheck.IsValidRepoSlug(repository) || !UpdateCheck.IsClientReleaseTag(tag)) throw new InvalidDataException("no release");
        using var sums = new MemoryStream();
        await Get(Asset(tag, SumsName), sums, MostSumsBytes, null, null, stop).ConfigureAwait(false);
        string sum = SumOf(Encoding.ASCII.GetString(sums.ToArray()), name) ?? throw new InvalidDataException("the release has no checksum for this file");
        try
        {
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 0))
            {
                await Get(Asset(tag, name), file, MostArchiveBytes, progress, room, stop).ConfigureAwait(false);
                file.Flush(true);
            }
            if (PackageList.Sum(path, stop) != sum) throw new InvalidDataException("the checksum is another one");
        }
        catch
        {
            try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    async Task Get(Uri at, Stream into, long most, Action<long, long> progress, Action<long> room, CancellationToken stop)
    {
        for (int hop = 0; ; hop++)
        {
            if (hop > MostRedirects || !Allowed(at)) throw new InvalidDataException("sent to a place that is not allowed");
            using var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop);
            quiet.CancelAfter(Silence);
            try
            {
                using var ask = new HttpRequestMessage(HttpMethod.Get, at);
                ask.Headers.TryAddWithoutValidation("User-Agent", UpdateCheck.UserAgent);
                using var answer = await client.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, quiet.Token).ConfigureAwait(false);
                if (answer.StatusCode is HttpStatusCode.Found or HttpStatusCode.MovedPermanently or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                {
                    at = new Uri(at, answer.Headers.Location ?? throw new InvalidDataException("sent nowhere"));
                    continue;
                }
                if (answer.StatusCode != HttpStatusCode.OK) throw new HttpRequestException("answer " + (int)answer.StatusCode);
                long all = answer.Content.Headers.ContentLength ?? 0;
                if (all > most) throw new InvalidDataException("too large");
                room?.Invoke(all);
                using var from = await answer.Content.ReadAsStreamAsync(quiet.Token).ConfigureAwait(false);
                var buffer = new byte[1 << 17];
                long got = 0;
                for (int n; (n = await from.ReadAsync(buffer, quiet.Token).ConfigureAwait(false)) > 0;)
                {
                    quiet.CancelAfter(Silence);
                    if ((got += n) > most) throw new InvalidDataException("too large");
                    await into.WriteAsync(buffer.AsMemory(0, n), stop).ConfigureAwait(false);
                    progress?.Invoke(got, all);
                }
                if (all > 0 && got != all) throw new IOException("the line broke");
                return;
            }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new IOException("the line is dead"); }
        }
    }
}
