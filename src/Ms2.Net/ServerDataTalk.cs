using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Net;

/// <summary>
/// What a login says about a server's data pack (docs/server-data.md): the pack this run has, and whether a login goes on without an optional
/// one. A run has one pack at most, laid before the first game file opens, so there is one of these for the process.
/// </summary>
/// <param name="Laid">The SHA-256 of the laid pack's list in small hex letters; null for the plain game.</param>
/// <param name="Own">The player laid it by hand (an author who tries a pack): a server without an offer does not take it off.</param>
/// <param name="GoesOn">Whether to log in without this optional pack; null: yes.</param>
/// <param name="BlocksAnywhere">What the laid pack has in <c>blocks/</c> counts at every server: an author's switch, for a server without an offer.</param>
public sealed record ServerDataRule(string Laid = null, bool Own = false, Func<ServerDataOffer, bool> GoesOn = null, bool BlocksAnywhere = false) {
    static volatile ServerDataRule current = new();
    public static ServerDataRule Current { get => current; set => current = value ?? new(); }
}

/// <summary>
/// The server wants another pack than this run has (<see cref="Offer"/>), or none (null): nothing of the login was sent. Whoever asked for the
/// login closes the connection, asks the player, loads the pack and starts the game again with it.
/// </summary>
public sealed class ServerDataHeldException(ServerDataOffer offer, string host, System.Net.IPAddress connected)
    : Exception(offer == null ? "the server has no data pack, this run has one" : "the server has another data pack than this run") {
    public ServerDataOffer Offer { get; } = offer;
    /// <summary>The host of the connection that made the offer, as it was given, and the address it was really made to: what
    /// <see cref="ServerDataPlace"/> looks at.</summary>
    public string Host { get; } = host;
    public System.Net.IPAddress Connected { get; } = connected;
}

/// <summary>
/// The server data part of one login or game entry: takes the offer (the first one that reads; later ones count for nothing), says at once
/// which pack this run has, and stops the login before its packet when they do not go together.
/// </summary>
sealed class ServerDataTalk(TcpTransport transport) {
    ServerDataOffer offer;

    public async Task TakeAsync(RawPacket p, CancellationToken ct) {
        if (offer != null) return;
        try { offer = ServerDataOffer.Accept(transport.Session?.Extensions ?? ExtensionSet.Empty, p); }
        catch (Exception e) { transport.NoteFault(p, e); return; }   // no offer: a server that needs the pack refuses the login itself
        transport.ServerData = offer;
        if (offer != null) await transport.SendAsync(new ServerDataAnswer(ServerDataRule.Current.Laid), ct);
    }

    /// <summary>Right before the login or the key. <paramref name="login"/>: the player logs in; else the server moves a player who is in
    /// already, and only a needed pack stops that.</summary>
    public void Hold(bool login) {
        var rule = ServerDataRule.Current;
        if (offer?.List == rule.Laid) return;
        if (offer is { Needed: false } or null) {
            if (!login) return;
            bool right = rule.Laid == null || rule.Own;     // an old state of an optional pack comes off too
            if (right && (offer == null || rule.GoesOn?.Invoke(offer) != false)) return;
        }
        throw new ServerDataHeldException(offer, transport.Host, transport.RemoteAddress);
    }
}
