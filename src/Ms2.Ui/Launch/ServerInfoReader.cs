using System.Runtime.CompilerServices;
using Ms2.Net;

namespace Ms2.Ui.Launch;

/// <summary>
/// Gets what the servers tell of themselves, for the whole run: a server is asked once in <see cref="EveryMs"/> however often the page
/// opens or the player asks again, and its picture comes only when this client does not have it from that server. Everything waits on the pool.
/// </summary>
public sealed class ServerInfoReader(ServerPictureStore pictures)
{
    public const int EveryMs = 60_000;
    /// <summary>So often a picture that did not come, or cannot be shown, is asked for in one run, each time with a question for the info.</summary>
    public const int PictureTries = 5;

    public Func<long> Ticks = () => Environment.TickCount64;
    public ServerPictureStore Pictures => pictures;

    /// <summary>A server, by its address: what one says or does not send counts for no other.</summary>
    sealed class Asked
    {
        public long At;
        public ServerInfo Said;
        /// <summary>The picture it gave in this run, and the one that failed last with how often.</summary>
        public string Gave, Failed;
        public int Failures;
    }
    readonly Dictionary<string, Asked> asked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What the server tells, null for nothing; once more when its picture is there. Nothing comes when it was not reached or did not
    /// answer as agreed: what is known of it stays. Never throws. <paramref name="kept"/> is the picture the list has of this server: one
    /// that is here from another server is asked for all the same, or a server could find out which others the player knows.
    /// </summary>
    public async IAsyncEnumerable<ServerInfo> Read(string host, int port, string kept, [EnumeratorCancellation] CancellationToken stop)
    {
        string at = new ServerEntry("", host, port).Address;
        Asked mine;
        bool again;
        lock (asked)
        {
            again = asked.TryGetValue(at, out mine) && Ticks() - mine.At < EveryMs;
            if (!again) (asked[at] = mine ??= new()).At = Ticks();
        }
        if (again)
        {
            if (mine.Said != null) yield return mine.Said;
            yield break;
        }
        using var ask = await Task.Run(() => Ask(host, port, stop), CancellationToken.None).ConfigureAwait(false);
        if (ask == null) yield break;
        string picture = ask.Info.Picture;
        var info = ServerInfo.Of(ask.Info);
        var whole = picture == null ? info : picture != kept && picture != mine.Gave ? null : await Task.Run(() => With(picture, info), CancellationToken.None).ConfigureAwait(false);
        yield return mine.Said = whole ?? info;
        if (picture == null || whole != null) yield break;
        if (mine.Failed != picture) (mine.Failed, mine.Failures) = (picture, 0);
        if (mine.Failures >= PictureTries) yield break;
        whole = await Task.Run(async () => await Fetch(ask, stop).ConfigureAwait(false) ? With(picture, info) : null, CancellationToken.None).ConfigureAwait(false);
        if (whole != null)
        {
            mine.Gave = picture;
            yield return mine.Said = whole;
        }
        else if (!stop.IsCancellationRequested) mine.Failures++;
    }

    static async Task<ServerInfoClient> Ask(string host, int port, CancellationToken stop)
    {
        try { return await ServerInfoClient.Ask(host, port, stop).ConfigureAwait(false); }
        catch (Exception) { return null; }
    }

    async Task<bool> Fetch(ServerInfoClient from, CancellationToken stop)
    {
        try { pictures.Keep(from.Info.Picture, await from.Picture(stop).ConfigureAwait(false)); return true; }
        catch (Exception) { return false; }
    }

    /// <summary>With its picture, null when that is not here.</summary>
    ServerInfo With(string hash, ServerInfo info) =>
        pictures.Read(hash, out int width, out int height, out _) ? (info ?? new()) with { Picture = hash, PictureWidth = width, PictureHeight = height } : null;
}
