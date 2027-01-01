using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;

namespace Ms2.Ui.Launch;

/// <summary>Why a server's pack was not loaded.</summary>
public enum PackFault
{
    /// <summary>The offer's address is not one a server may name.</summary>
    Address,
    /// <summary>No connection, or it broke or fell silent each time.</summary>
    Unreachable,
    /// <summary>What lies there is not the pack that was offered: most likely it was just changed.</summary>
    Changed,
    /// <summary>The pack breaks a rule, or is made for other game data.</summary>
    Broken,
    /// <summary>It is made for a later version of this client.</summary>
    Newer,
    /// <summary>It is larger than the offer, and so the question, said.</summary>
    Larger,
    /// <summary>It does not fit on the disk (<see cref="PackDownload.Needs"/>).</summary>
    NoSpace,
    /// <summary>The disk would not take it.</summary>
    Disk,
}

public sealed class PackLoadException(PackFault fault, string message, Exception inner = null) : Exception(message, inner)
{
    public PackFault Fault { get; } = fault;
}

/// <summary>
/// Loads the pack a server offers into the store (docs/server-data.md): the list, which has to have the offered hash, then each file that is
/// not there yet, by its hash. Nothing the server's side sends is believed: every answer has a cap and a time limit, a file counts only once
/// its content has its hash, and at the end the whole pack is checked. What was loaded stays, so a broken or stopped load goes on where it
/// was. The store is held until this is disposed.
/// </summary>
public sealed class PackDownload : IDisposable
{
    /// <summary>Room that has to be left on the disk after the load.</summary>
    public const long Spare = 1L << 30;
    const int Tries = 3, Rounds = 3;

    /// <summary>No bytes for this long is a dead line.</summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>And so is one that brings fewer than <see cref="LeastBytes"/> in each of these.</summary>
    public TimeSpan Window { get; init; } = TimeSpan.FromSeconds(60);
    public int LeastBytes { get; init; } = 64 << 10;
    public TimeSpan Pause { get; init; } = TimeSpan.FromSeconds(1);
    /// <summary>The bytes free for this user where the store is.</summary>
    public Func<string, long> Free { get; init; } = FreeAt;

    /// <summary>A folder on a network path of Windows is on no drive: the load is tried then, and a full disk ends it.</summary>
    internal static long FreeAt(string folder)
    {
        try { return new DriveInfo(folder).AvailableFreeSpace; }
        catch (ArgumentException) { return long.MaxValue; }
    }

    readonly ServerPackStore store;
    readonly ServerDataPlace place;
    readonly HttpClient client;
    readonly ServerDataOffer offer;
    IDisposable held;
    ServerPack list;
    long got, of, passed, toCheck;

    /// <summary>The bytes that came and those there are to load, for the window to read at any time.</summary>
    public long Got => Interlocked.Read(ref got);
    public long Of => Interlocked.Read(ref of);
    /// <summary>How far the check after the load is, 0 to 1.</summary>
    public double Checked => Interlocked.Read(ref toCheck) is > 0 and var all ? Math.Min((double)Interlocked.Read(ref passed) / all, 1) : 0;
    /// <summary>The room the disk has to have for a <see cref="PackFault.NoSpace"/>.</summary>
    public long Needs { get; private set; }

    /// <param name="place">Null, for an address that is not allowed, ends in <see cref="PackFault.Address"/>.</param>
    /// <param name="client">For the tests; null for the place's own.</param>
    public PackDownload(ServerPackStore store, ServerDataOffer offer, ServerDataPlace place, HttpClient client = null) =>
        (this.store, this.offer, this.place, this.client) = (store, offer, place, client ?? place?.NewClient());

    /// <summary>Fetches the list if it is not kept already and says how many bytes there are to load; 0 when all is there.</summary>
    /// <exception cref="PackLoadException"/>
    public async Task<long> ListAsync(CancellationToken stop)
    {
        if (place == null) throw new PackLoadException(PackFault.Address, "the address is not allowed");
        for (int i = 0; held == null; i++)
        {
            try { held = store.Use(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new PackLoadException(PackFault.Disk, e.Message, e); }
            if (held == null && i == 20) throw new PackLoadException(PackFault.Disk, "another client is at the store");
            if (held == null) await Task.Delay(Pause / 4, stop).ConfigureAwait(false);     // another client is cleaning
        }
        if ((list = store.ListOnly(offer.List)) == null)
        {
            using var into = new MemoryStream();
            string hash = await Try(place.ListAt, into, ServerPackRules.MaxList, null, false, stop).ConfigureAwait(false);
            if (hash != offer.List) throw new PackLoadException(PackFault.Changed, "the list is not the offered one");
            byte[] bytes = into.ToArray();
            try { list = ServerPack.OfList(bytes); }
            catch (ServerPackException e) { throw new PackLoadException(e.Newer ? PackFault.Newer : PackFault.Broken, e.Message, e); }
            OnDisk(() => store.KeepList(bytes));
        }
        if (list.Size > offer.Size) throw new PackLoadException(PackFault.Larger, $"{list.Size} bytes, the offer says {offer.Size}");
        Interlocked.Exchange(ref of, store.Missing(list).Sum(f => (long)f.Size));
        return Of;
    }

    /// <summary>Loads what is missing and checks the pack. <paramref name="nifXml"/>: as in <see cref="ServerPack.Open"/>.</summary>
    /// <param name="fits">What is wrong with this pack for the player's game files, or null.</param>
    /// <exception cref="PackLoadException"/>
    public async Task<ServerPack> LoadAsync(Func<ServerPack, string> fits, Func<string> nifXml, CancellationToken stop)
    {
        if (list == null) await ListAsync(stop).ConfigureAwait(false);
        for (int round = 1; ; round++)
        {
            var missing = store.Missing(list);
            Interlocked.Exchange(ref got, 0);
            Interlocked.Exchange(ref of, missing.Sum(f => (long)f.Size));
            Needs = Of + Spare;
            if (missing.Count > 0 && OnDisk(() => Free(store.Root)) < Needs) throw new PackLoadException(PackFault.NoSpace, $"{Needs} bytes have to be free");
            await FilesAsync(missing, stop).ConfigureAwait(false);
            try
            {
                Interlocked.Exchange(ref passed, 0);
                Interlocked.Exchange(ref toCheck, list.Files.Sum(f => (long)f.Size));
                var pack = await Task.Run(() => store.Open(offer.List, null, nifXml, size => Interlocked.Add(ref passed, size), stop), stop).ConfigureAwait(false);
                if (fits?.Invoke(pack) is { } wrong) throw new PackLoadException(PackFault.Broken, wrong);
                return pack;
            }
            catch (ServerPackException e)
            {
                // a file kept from before was damaged: the check has thrown it out
                if (round == Rounds || store.Missing(list).Count == 0) throw new PackLoadException(PackFault.Broken, e.Message, e);
            }
        }
    }

    async Task FilesAsync(List<(string Hash, int Size)> missing, CancellationToken stop)
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(stop);
        int next = -1;
        var lines = Enumerable.Range(0, Math.Min(ServerDataPlace.Lines, missing.Count)).Select(_ => Task.Run(async () =>
        {
            try
            {
                for (int i; (i = Interlocked.Increment(ref next)) < missing.Count;) await FileAsync(missing[i].Hash, missing[i].Size, end.Token).ConfigureAwait(false);
            }
            catch { end.Cancel(); throw; }
        }, CancellationToken.None)).ToArray();
        try { await Task.WhenAll(lines).ConfigureAwait(false); }
        catch (Exception)
        {
            stop.ThrowIfCancellationRequested();
            // the first line that failed has stopped the others: theirs says nothing
            var why = lines.Where(l => l.IsFaulted).Select(l => l.Exception.InnerException).ToList();
            throw why.FirstOrDefault(e => e is PackLoadException) ?? why.FirstOrDefault() ?? new PackLoadException(PackFault.Unreachable, "stopped");
        }
    }

    async Task FileAsync(string hash, int size, CancellationToken stop)
    {
        string part = OnDisk(() => store.PartOf(hash));
        try
        {
            using (var file = OnDisk(() => new FileStream(part, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 0)))
            {
                if (await Try(place.FileAt(hash), file, size, hash, true, stop).ConfigureAwait(false) != hash)
                    throw new PackLoadException(PackFault.Changed, $"file {hash[..8]} is not the one of the list");
                OnDisk(() => file.Flush(true));
            }
            OnDisk(() => store.Keep(part, hash));
        }
        finally { ServerPackStore.Drop(part); }
    }

    /// <summary>Gets one answer into a stream, more than once if need be, and says its hash. <paramref name="want"/>: the hash to try again for.</summary>
    async Task<string> Try(Uri at, Stream into, int most, string want, bool exact, CancellationToken stop)
    {
        for (int n = 1; ; n++)
        {
            long before = 0;
            try
            {
                OnDisk(() => { into.SetLength(0); into.Position = 0; });
                string hash = await Get(at, into, most, exact, bytes => { if (exact) { before += bytes; Interlocked.Add(ref got, bytes); } }, stop).ConfigureAwait(false);
                if (want == null || hash == want || n == Tries) return hash;
            }
            catch (PackLoadException e) when (e.Fault == PackFault.Unreachable && n < Tries) { }
            Interlocked.Add(ref got, -before);
            await Task.Delay(Pause * n, stop).ConfigureAwait(false);
        }
    }

    async Task<string> Get(Uri at, Stream into, int most, bool exact, Action<int> came, CancellationToken stop)
    {
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop);
        quiet.CancelAfter(Silence);
        try
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, at);
            ask.Headers.TryAddWithoutValidation("User-Agent", "MS2Godot");
            using var answer = await client.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, quiet.Token).ConfigureAwait(false);
            if (answer.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) throw new PackLoadException(PackFault.Changed, "it is not there");
            if (answer.StatusCode != HttpStatusCode.OK) throw new PackLoadException(PackFault.Unreachable, "answer " + (int)answer.StatusCode);
            if (answer.Content.Headers.ContentLength is { } told && (exact ? told != most : told > most)) throw new PackLoadException(PackFault.Changed, "an answer of another size");
            using var from = await answer.Content.ReadAsStreamAsync(quiet.Token).ConfigureAwait(false);
            using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 16];
            long all = 0, since = System.Diagnostics.Stopwatch.GetTimestamp(), then = 0;
            for (int n; (n = await from.ReadAsync(buffer, quiet.Token).ConfigureAwait(false)) > 0;)
            {
                quiet.CancelAfter(Silence);
                if ((all += n) > most) throw new PackLoadException(PackFault.Changed, "an answer of another size");
                if (System.Diagnostics.Stopwatch.GetElapsedTime(since) >= Window)
                {
                    if (all - then < LeastBytes) throw new PackLoadException(PackFault.Unreachable, "the line is too slow");
                    (since, then) = (System.Diagnostics.Stopwatch.GetTimestamp(), all);
                }
                sum.AppendData(buffer, 0, n);
                try { await into.WriteAsync(buffer.AsMemory(0, n), stop).ConfigureAwait(false); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new PackLoadException(PackFault.Disk, e.Message, e); }
                came(n);
            }
            if (exact && all != most) throw new PackLoadException(PackFault.Unreachable, "the line broke");
            return Convert.ToHexString(sum.GetHashAndReset()).ToLowerInvariant();
        }
        catch (OperationCanceledException e) when (!stop.IsCancellationRequested) { throw new PackLoadException(PackFault.Unreachable, "the line is dead", e); }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            bool place = e is ServerDataPlaceException || e.InnerException is ServerDataPlaceException;
            throw new PackLoadException(place ? PackFault.Address : PackFault.Unreachable, e.Message, e);
        }
    }

    static void OnDisk(Action work) => OnDisk(() => { work(); return 0; });
    static T OnDisk<T>(Func<T> work)
    {
        try { return work(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new PackLoadException(PackFault.Disk, e.Message, e); }
    }

    public void Dispose()
    {
        client?.Dispose();
        held?.Dispose();
    }
}
