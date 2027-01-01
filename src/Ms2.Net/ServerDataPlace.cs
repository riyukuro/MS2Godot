using System.Buffers.Binary;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;

namespace Ms2.Net;

/// <summary>
/// Where a server's pack is fetched from (docs/server-data.md, "Address"). The address is the server's word, so what a request may reach is
/// decided here: https with a certificate the system trusts on any host, plain http on the host the player is connected to only. No redirects,
/// no proxy, no cookies. An https host that is not the server's has to be a public address, so that a server can not send its players'
/// clients into their own network; a server that is itself in a private network may name others there. The address that is looked at is the
/// one that is connected to: a name is looked up once.
/// </summary>
public sealed class ServerDataPlace {
    public Uri Base { get; }
    readonly IPAddress server;      // what the game connection is connected to
    readonly bool own;              // the address names the server's own host

    /// <summary>Connections at a time.</summary>
    public const int Lines = 4;

    ServerDataPlace(Uri at, IPAddress server, bool own) => (Base, this.server, this.own) = (at, server, own);

    /// <summary>The place an offer names; null for an address that is not allowed.</summary>
    /// <param name="host">The host the player connects to, a name or an address.</param>
    /// <param name="connected">The address that connection was really made to.</param>
    public static ServerDataPlace Of(string address, string host, IPAddress connected) {
        if (connected == null || string.IsNullOrEmpty(host) || !Uri.TryCreate(address, UriKind.Absolute, out var uri)) return null;
        bool https = uri == WebLogin.HttpsUri(address);
        if (!https && uri.Scheme != Uri.UriSchemeHttp) return null;
        if (uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.Host.Length == 0) return null;
        bool own = IPAddress.TryParse(uri.IdnHost, out var literal) ? Plain(literal).Equals(Plain(connected)) : SameName(uri, host);
        if (!https && !own) return null;
        return new(uri.AbsolutePath.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/"), Plain(connected), own);
    }

    static bool SameName(Uri uri, string host) =>
        Uri.CheckHostName(host) == UriHostNameType.Dns && Uri.TryCreate("http://" + host + "/", UriKind.Absolute, out var h) && string.Equals(h.IdnHost.TrimEnd('.'), uri.IdnHost.TrimEnd('.'), StringComparison.OrdinalIgnoreCase);

    public Uri ListAt => new(Base, "list.json");
    public Uri FileAt(string hash) => new(Base, "files/" + hash);

    /// <summary>A client whose every connection goes through <see cref="ConnectAsync"/>. <paramref name="tls"/>: null for the system's trust and
    /// checks; the tests' own authority.</summary>
    public HttpClient NewClient(SslClientAuthenticationOptions tls = null) {
        var handler = new SocketsHttpHandler {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None,
            MaxConnectionsPerServer = Lines, MaxResponseHeadersLength = 16, MaxResponseDrainSize = 0, ConnectTimeout = TimeSpan.FromSeconds(15),
            ConnectCallback = ConnectAsync,
        };
        if (tls != null) handler.SslOptions = tls;
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };   // the download has limits of its own for each answer
    }

    async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct) {
        var addresses = await AddressesAsync(context.DnsEndPoint.Host, ct);
        if (addresses.Length == 0) throw new ServerDataPlaceException();
        Exception last = null;
        foreach (var address in addresses) {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), ct);
                return new NetworkStream(socket, true);
            }
            catch (SocketException e) { socket.Dispose(); last = e; }
            catch { socket.Dispose(); throw; }
        }
        throw last;
    }

    /// <summary>What a connection to the host may be made to.</summary>
    async Task<IPAddress[]> AddressesAsync(string host, CancellationToken ct) {
        if (own) return [server];       // the very address of the game connection, whatever the name says now
        var found = IPAddress.TryParse(host, out var literal) ? [literal] : await Dns.GetHostAddressesAsync(host, ct);
        return found.Where(a => Allowed(a, server)).OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).ToArray();   // a line without IPv6 may keep silent about it
    }

    /// <summary>Whether a server on <paramref name="server"/> may send its players' clients to <paramref name="address"/>.</summary>
    public static bool Allowed(IPAddress address, IPAddress server) => IsPublic(address) || Plain(address).Equals(Plain(server)) || !IsPublic(server) && !IsNoHost(address);

    static IPAddress Plain(IPAddress a) => a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a;

    /// <summary>Unspecified, multicast and broadcast: nothing one machine has.</summary>
    static bool IsNoHost(IPAddress address) {
        address = Plain(address);
        return address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.IsIPv6Multicast
            || address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes()[0] is 0 or >= 224;
    }

    /// <summary>Whether an address is one of the open internet: none of the ranges set aside for private networks, the machine itself, the
    /// link, tests or groups (the IANA special-purpose registries). An IPv6 address that carries an IPv4 one is as public as that.</summary>
    public static bool IsPublic(IPAddress address) {
        address = Plain(address);
        Span<byte> b = stackalloc byte[16];
        if (!address.TryWriteBytes(b, out int n)) return false;
        if (n == 4) return IsPublic4(b);
        if (Starts(b, [0x00, 0x64, 0xFF, 0x9B, 0, 0, 0, 0, 0, 0, 0, 0], 96)) return IsPublic4(b[12..]);   // a phone network that turns IPv4 into IPv6 (NAT64)
        if (Starts(b, [0x20, 0x02], 16)) return IsPublic4(b[2..]);                                         // 6to4
        return Starts(b, [0x20], 3)                                                                         // 2000::/3, all that is given out so far
            && !Starts(b, [0x20, 0x01, 0x00], 23) && !Starts(b, [0x20, 0x01, 0x0D, 0xB8], 32) && !Starts(b, [0x3F, 0xFF, 0x00], 20);
    }

    static bool IsPublic4(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadUInt32BigEndian(b) switch {
        < 0x01000000 => false,                          // 0/8
        >= 0x0A000000 and < 0x0B000000 => false,        // 10/8
        >= 0x64400000 and < 0x64800000 => false,        // 100.64/10
        >= 0x7F000000 and < 0x80000000 => false,        // 127/8
        >= 0xA9FE0000 and < 0xA9FF0000 => false,        // 169.254/16
        >= 0xAC100000 and < 0xAC200000 => false,        // 172.16/12
        >= 0xC0000000 and < 0xC0000100 => false,        // 192.0.0/24
        >= 0xC0000200 and < 0xC0000300 => false,        // 192.0.2/24
        >= 0xC0586300 and < 0xC0586400 => false,        // 192.88.99/24
        >= 0xC0A80000 and < 0xC0A90000 => false,        // 192.168/16
        >= 0xC6120000 and < 0xC6140000 => false,        // 198.18/15
        >= 0xC6336400 and < 0xC6336500 => false,        // 198.51.100/24
        >= 0xCB007100 and < 0xCB007200 => false,        // 203.0.113/24
        >= 0xE0000000 => false,                         // groups, set aside, broadcast
        _ => true,
    };

    static bool Starts(ReadOnlySpan<byte> address, ReadOnlySpan<byte> with, int bits) {
        int whole = bits / 8, rest = bits % 8;
        if (!address[..whole].SequenceEqual(with[..whole])) return false;
        return rest == 0 || (address[whole] ^ with[whole]) >> (8 - rest) == 0;
    }
}

/// <summary>The host of a pack's address leads to no address a server may name (<see cref="ServerDataPlace"/>).</summary>
public sealed class ServerDataPlaceException() : IOException("the address leads into a private network");
