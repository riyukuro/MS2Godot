using System.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Net;

/// <summary>What a login server said about its data pack before a login: the offer, null for none, and the connection it came on
/// (<see cref="ServerDataPlace.Of"/>).</summary>
public sealed record ServerDataWord(ServerDataOffer Offer, string Host, IPAddress Connected);

/// <summary>
/// Asks a login server for its data pack on a connection of its own, which ends without a login: the player is asked and the game starts again
/// before anything is typed. It is for a server whose hello is known to offer <see cref="ServerExtension.ServerData"/>; any other has nothing to say.
/// The login itself looks again (<see cref="ServerDataHeldException"/>), so an answer that does not come is no fault.
/// </summary>
public static class ServerDataClient {
    /// <summary>For the connection and for the server's words, each.</summary>
    public const int TimeoutMs = 5000;

    /// <summary>Null when the server did not answer. Never throws but for <paramref name="ct"/>.</summary>
    public static async Task<ServerDataWord> AskAsync(string host, int port, CancellationToken ct = default, int timeoutMs = TimeoutMs) {
        // one limit for all of the server's words: one that goes on sending something else does not hold it
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeoutMs);
        try {
            using var transport = new TcpTransport();
            await transport.ConnectAsync(host, port, limit.Token);
            limit.CancelAfter(timeoutMs);
            while (true) {
                limit.Token.ThrowIfCancellationRequested();
                if (!transport.TryNext(out var p, out bool ended)) {
                    if (ended) return null;
                    await Task.Delay(5, limit.Token);
                    continue;
                }
                switch (transport.OpOf(p)) {
                    case Inbound.VersionResult: return null;
                    case Inbound.Extension:
                        if (ServerDataOffer.Accept(transport.Session?.Extensions ?? ExtensionSet.Empty, p) is { } offer) return new(offer, transport.Host, transport.RemoteAddress);
                        break;
                    case Inbound.RequestLogin: return new(null, transport.Host, transport.RemoteAddress);      // the offer comes before it
                }
            }
        } catch (Exception) when (!ct.IsCancellationRequested) {
            return null;
        }
    }
}
