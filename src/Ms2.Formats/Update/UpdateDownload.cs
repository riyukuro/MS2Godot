using System.Net;
using Ms2.Formats.Options;

namespace Ms2.Formats.Update;

/// <summary>
/// Fetches a release's archive from the repository the update check reads, and only from there: HTTPS, the hosts named here (also after
/// a redirect, each of which is looked at), a cap on every answer, and nothing about the player or the PC in a request. First the release's
/// signed text (<see cref="SignedUpdate"/>), into the memory; only what that names is fetched, and its size and SHA-256 have to be those
/// before anybody opens it.
/// </summary>
public sealed class UpdateDownload(HttpClient client, string repository, string loopback = null)
{
    public const long MostArchiveBytes = 1L << 30;
    const int MostRedirects = 5;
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

    /// <summary>The release's signed text, when it is right (<see cref="SignedUpdate.Check"/>); throws otherwise. Nothing is written.</summary>
    public async Task<SignedUpdate> AskAsync(string tag, IReadOnlyList<string> keys, long running, CancellationToken stop)
    {
        if (!UpdateCheck.IsValidRepoSlug(repository) || !UpdateCheck.IsClientReleaseTag(tag)) throw new InvalidDataException("no release");
        using var text = new MemoryStream();
        try { await Get(Asset(tag, SignedUpdate.AssetName), text, SignedUpdate.MostBytes, null, 0, stop).ConfigureAwait(false); }
        catch (InvalidDataException e) { throw new UnsignedUpdateException(e.Message); }
        return SignedUpdate.Check(text.ToArray(), keys, repository, tag, running);
    }

    /// <summary>Downloads an archive of a signed release to <paramref name="path"/> and checks it; <paramref name="progress"/> hears the bytes
    /// that came and those there are. Throws and leaves no file otherwise.</summary>
    public async Task FetchAsync(SignedUpdate release, string name, string path, Action<long, long> progress, CancellationToken stop)
    {
        if (!release.TryGet(name, out string sum, out long size)) throw new UnsignedUpdateException("this file is not in it");
        try
        {
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 0))
            {
                await Get(Asset(release.Tag, name), file, size, progress, size, stop).ConfigureAwait(false);
                file.Flush(true);
            }
            if (PackageList.Sum(path, stop) != sum) throw new InvalidDataException("the checksum is not the signed one");
        }
        catch
        {
            try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    async Task Get(Uri at, Stream into, long most, Action<long, long> progress, long size, CancellationToken stop)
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
                long told = answer.Content.Headers.ContentLength ?? 0;
                if (told > most) throw new InvalidDataException("too large");
                using var from = await answer.Content.ReadAsStreamAsync(quiet.Token).ConfigureAwait(false);
                var buffer = new byte[1 << 17];
                long got = 0;
                for (int n; (n = await from.ReadAsync(buffer, quiet.Token).ConfigureAwait(false)) > 0;)
                {
                    quiet.CancelAfter(Silence);
                    if ((got += n) > most) throw new InvalidDataException("too large");
                    await into.WriteAsync(buffer.AsMemory(0, n), stop).ConfigureAwait(false);
                    progress?.Invoke(got, size);
                }
                if (told > 0 && got != told) throw new IOException("the line broke");
                return;
            }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new IOException("the line is dead"); }
        }
    }
}
