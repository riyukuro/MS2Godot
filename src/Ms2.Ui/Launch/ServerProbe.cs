using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Ms2.Net;
using Ms2.Net.Wire;

namespace Ms2.Ui.Launch;

/// <summary>What a server answered: whether it took the connection, after how many milliseconds, which game it runs,
/// whether it makes accounts for players who ask (server extension Register), whether it takes passwords over https (WebLogin),
/// whether it has game data of its own (ServerData), and whether it tells something of itself for the list (ServerInfo).</summary>
public readonly record struct ServerAnswer(bool Up, int Ms = 0, ServerKind Kind = ServerKind.Unknown, bool Registers = false, bool WebLogin = false, bool Data = false, bool Tells = false);

/// <summary>
/// Asks a login server whether it is there: one TCP connection, on which nothing is sent. The server speaks first
/// (<see cref="Handshake"/>), and the version in that says which game it is; a server that stays silent is still up.
/// One that says it tells something of itself is asked for that on another connection (<see cref="ServerInfoReader"/>).
/// </summary>
public static class ServerProbe
{
    /// <summary>A connection attempt gives up after this long (the lookup of its name too), and so does the wait for the server's first words.</summary>
    public const int ConnectMs = 800, HelloMs = 500;

    /// <summary>Never throws, and runs on the pool from its first line on: a name is looked up there too.</summary>
    public static Task<ServerAnswer> Ask(string host, int port, CancellationToken stop) => Task.Run(async () =>
    {
        try
        {
            var at = await AddressesOf(host, stop).ConfigureAwait(false);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(ConnectMs);
            using var client = new TcpClient();
            var watch = Stopwatch.StartNew();
            await client.ConnectAsync(at, port, limit.Token).ConfigureAwait(false);
            int ms = (int)watch.ElapsedMilliseconds;
            var (kind, offer) = await HelloOf(client.GetStream(), stop).ConfigureAwait(false);
            return new ServerAnswer(true, ms, kind, offer.Has(ServerExtension.Register), offer.Has(ServerExtension.WebLogin), offer.Has(ServerExtension.ServerData), offer.Has(ServerExtension.ServerInfo));
        }
        catch (Exception) { return default; }
    });

    /// <summary>The name is looked up first: the first lookup of a name takes much longer than the way to the server, whose time is shown.</summary>
    static async Task<IPAddress[]> AddressesOf(string host, CancellationToken stop)
    {
        if (IPAddress.TryParse(host, out var ip)) return new[] { ip };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(ConnectMs);
        return await Dns.GetHostAddressesAsync(host, limit.Token).WaitAsync(limit.Token).ConfigureAwait(false);   // the system's lookup itself does not stop
    }

    static async Task<(ServerKind Kind, ExtensionSet Offer)> HelloOf(NetworkStream from, CancellationToken stop)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(HelloMs);
            var frame = new byte[6 + 1024];
            int have = 0;
            while (have < frame.Length)
            {
                int n = await from.ReadAsync(frame.AsMemory(have), limit.Token).ConfigureAwait(false);
                if (n == 0) break;
                have += n;
                if (Handshake.TryParse(frame.AsSpan(0, have), out var hello, out _))
                    return ProtocolProfile.ForVersion(hello.Version) is not { } p ? default
                        : (p.IsGms2 ? ServerKind.Global : ServerKind.Korean, hello.Offer);
            }
        }
        catch (Exception) { }       // silent, or not a server of this game
        return default;
    }
}
