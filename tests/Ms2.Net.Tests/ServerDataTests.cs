using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>A server's data pack in the login (docs/server-data.md, "The offer"): the command, what stops a login, and what an address may reach.</summary>
[NonParallelizable]     // the run's rule is one for the process
public class ServerDataTests {
    static readonly string A = new('a', 64), B = new('b', 64);
    static readonly ExtensionSet Offered = ExtensionSet.Of(ServerExtension.ServerData);

    [TearDown] public void PlainGame() => ServerDataRule.Current = null;

    static byte[] Offer(string list, bool needed, long size = 1000, string name = "Garden", string address = "http://127.0.0.1/pack", byte kind = 0) {
        var w = new ByteWriter();
        w.WriteByte((byte) ExtensionCommand.ServerData); w.WriteByte(kind);
        w.WriteBytes(Convert.FromHexString(list)); w.WriteByte((byte) (needed ? 1 : 0)); w.WriteLong(size);
        w.WriteUnicodeString(name); w.WriteUnicodeString(address);
        return w.Buffer[..w.Length];
    }

    [Test] public void TheOfferReadsAndTheAnswerWrites() {
        var o = ServerDataOffer.Accept(Offered, new RawPacket(0x7E00, Offer(A, true, 77)));
        Assert.That(o, Is.EqualTo(new ServerDataOffer(A, true, 77, "Garden", "http://127.0.0.1/pack")));
        var w = new ByteWriter();
        new ServerDataAnswer(A).Write(w);
        Assert.That(w.Buffer[..w.Length], Is.EqualTo(new byte[] { 11, 1 }.Concat(Enumerable.Repeat((byte) 0xAA, 32))));
        w = new ByteWriter();
        new ServerDataAnswer(null).Write(w);
        Assert.That(w.Buffer[..w.Length], Is.EqualTo(new byte[] { 11, 1 }.Concat(new byte[32])));
    }

    [Test] public void ABrokenOrStrayOfferIsNone() {
        Assert.That(ServerDataOffer.Accept(ExtensionSet.Empty, new RawPacket(0x7E00, Offer(A, true))), Is.Null, "not agreed");
        Assert.That(ServerDataOffer.Accept(Offered, new RawPacket(0x7E00, Offer(A, true, kind: 7))), Is.Null, "a later kind");
        Assert.That(ServerDataOffer.Accept(Offered, new RawPacket(0x7E00, new byte[] { 11 })), Is.Null, "no kind");
        foreach (var bad in new[] {
            Offer(new string('0', 64), true), Offer(A, true, -1), Offer(A, true, name: ""), Offer(A, true, name: "  "), Offer(A, true, name: new string('x', 101)),
            Offer(A, true, name: "a\nb"), Offer(A, true, name: "a\u202Eb"), Offer(A, true, name: "a\uD800b"), Offer(A, true, address: new string('x', 501)),
            Offer(A, true)[..^1], Offer(A, true).Append((byte) 0).ToArray(), Offer(A, true)[..20],
        }) Assert.Catch(() => ServerDataOffer.Accept(Offered, new RawPacket(0x7E00, bad)));
        var needed = Offer(A, true); needed[34] = 2;
        Assert.Catch(() => ServerDataOffer.Accept(Offered, new RawPacket(0x7E00, needed)));
    }

    static TcpTransport last;   // the connection of the last login

    /// <summary>A server list login: what the client sent from the hello on, up to the login, and how it ended.</summary>
    static async Task<(List<byte[]> answers, bool login, Exception failure)> Login(ExtensionSet? offer, params byte[][] packets) {
        var srv = new FakeServer(1, 2, offer: offer);
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        try {
            var accept = l.AcceptTcpClientAsync();
            using var t = new TcpTransport();
            last = t;
            var listing = new LoginClient(t).ServerListAsync("127.0.0.1", ((IPEndPoint) l.LocalEndpoint).Port, "u", "p");
            using var client = await accept;
            var s = client.GetStream();
            await s.WriteAsync(srv.HelloFrame);
            await ReadFrame(s, srv);
            foreach (var p in packets) await s.WriteAsync(srv.Frame(Inbound.Extension, w => w.WriteBytes(p)));
            await s.WriteAsync(srv.Frame(Inbound.RequestLogin));
            var answers = new List<byte[]>();
            while (true) {
                var read = ReadFrame(s, srv);
                var done = await Task.WhenAny(read, listing.ContinueWith(_ => { }), Task.Delay(TimeSpan.FromSeconds(10)));
                if (done != read) {
                    if (!listing.IsCompleted) Assert.Fail("neither a packet nor an end");
                    return (answers, false, listing.Exception?.InnerException);
                }
                var (op, body) = await read;
                if (op == (ushort) Outbound.ResponseLogin) return (answers, true, null);
                Assert.That(op, Is.EqualTo((ushort) Outbound.Extension));
                answers.Add(body);
            }
        } finally { l.Stop(); }
    }

    static byte[] Says(string list) { var w = new ByteWriter(); new ServerDataAnswer(list).Write(w); return w.Buffer[..w.Length]; }

    [Test] public async Task ANeededPackHoldsTheLoginUntilItIsLaid() {
        var (answers, login, failure) = await Login(Offered, Offer(A, true));
        Assert.That(login, Is.False);
        var held = failure as ServerDataHeldException;
        Assert.That(held?.Offer.List, Is.EqualTo(A));
        Assert.That((held.Host, held.Connected), Is.EqualTo(("127.0.0.1", IPAddress.Loopback)));

        ServerDataRule.Current = new(B);
        (_, login, failure) = await Login(Offered, Offer(A, true));
        Assert.That((login, failure), Is.EqualTo((false, failure as ServerDataHeldException)), "another pack");

        ServerDataRule.Current = new(A);
        (answers, login, _) = await Login(Offered, Offer(A, true));
        Assert.That(login, Is.True);
        Assert.That(answers, Is.EqualTo(new[] { Says(A) }));
    }

    [Test] public async Task AConnectionKnowsItsOwnOffer() {
        ServerDataRule.Current = new(A, Own: true);
        await Login(Offered, Offer(A, true));
        Assert.That(last.ServerData?.List, Is.EqualTo(A));
        await Login(Offered);
        Assert.That(last.ServerData, Is.Null, "the next server offers none");
        await Login(null);
        Assert.That(last.ServerData, Is.Null);
    }

    [Test] public async Task AnOptionalPackAsksTheRule() {
        var (answers, login, _) = await Login(Offered, Offer(A, false));
        Assert.That(login, Is.True, "nobody to ask");
        Assert.That(answers, Is.EqualTo(new[] { Says(null) }));
        ServerDataRule.Current = new(GoesOn: o => o.List == B);
        Assert.That((await Login(Offered, Offer(A, false))).failure, Is.InstanceOf<ServerDataHeldException>());
        Assert.That((await Login(Offered, Offer(B, false))).login, Is.True);
        ServerDataRule.Current = new(B);
        Assert.That((await Login(Offered, Offer(A, false))).failure, Is.InstanceOf<ServerDataHeldException>(), "an old state of it");
    }

    [Test] public async Task AServerWithoutAPackGetsThePlainGame() {
        ServerDataRule.Current = new(A);
        foreach (ExtensionSet? offer in new ExtensionSet?[] { null, Offered }) {
            var (answers, login, failure) = await Login(offer);
            Assert.That((login, (failure as ServerDataHeldException)?.Offer), Is.EqualTo((false, (ServerDataOffer) null)));
            Assert.That(failure, Is.InstanceOf<ServerDataHeldException>());
            Assert.That(answers, Is.Empty);
        }
        ServerDataRule.Current = new(A, Own: true);
        Assert.That((await Login(null)).login, Is.True, "a pack laid by hand stays");
    }

    [Test] public async Task ManyOffersAreOneAndABrokenOneIsNone() {
        ServerDataRule.Current = new(A);
        var many = Enumerable.Range(0, 3000).Select(i => Offer(i == 0 ? A : B, true)).ToArray();
        var (answers, login, _) = await Login(Offered, many);
        Assert.That(login, Is.True);
        Assert.That(answers, Has.Count.EqualTo(1));
        ServerDataRule.Current = null;
        (answers, login, _) = await Login(Offered, Offer(A, true)[..^1]);
        Assert.That((login, answers.Count), Is.EqualTo((true, 0)));
        (answers, login, _) = await Login(ExtensionSet.Of(ServerExtension.ChannelLoad), Offer(A, true));
        Assert.That((login, answers.Count), Is.EqualTo((true, 0)), "a server that did not offer the bit");
    }

    /// <summary>What the ask before the login hears from a server that sends these after its hello; null packets: the line ends there.</summary>
    static async Task<(ServerDataWord word, byte[] heard)> Ask(ExtensionSet? offer, Func<FakeServer, NetworkStream, Task> says, int timeoutMs = 5000) {
        var srv = new FakeServer(1, 2, offer: offer);
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        try {
            var accept = l.AcceptTcpClientAsync();
            var ask = ServerDataClient.AskAsync("127.0.0.1", ((IPEndPoint) l.LocalEndpoint).Port, default, timeoutMs);
            using var client = await accept;
            var s = client.GetStream();
            await s.WriteAsync(srv.HelloFrame);
            await ReadFrame(s, srv);
            try { await says(srv, s); } catch (IOException) { }
            var word = await ask.WaitAsync(TimeSpan.FromSeconds(10));
            client.Client.Shutdown(SocketShutdown.Send);
            var rest = new MemoryStream();
            try { await s.CopyToAsync(rest).WaitAsync(TimeSpan.FromSeconds(10)); } catch (IOException) { }
            return (word, rest.ToArray());
        } finally { l.Stop(); }
    }

    [Test] public async Task TheAskBeforeTheLoginSaysNothingButItsVersion() {
        ServerDataRule.Current = new(B);
        var (word, heard) = await Ask(Offered, (srv, s) => s.WriteAsync(srv.Frame(Inbound.Extension, w => w.WriteBytes(Offer(A, true)))).AsTask());
        Assert.That((word.Offer.List, word.Host, word.Connected, heard.Length), Is.EqualTo((A, "127.0.0.1", IPAddress.Loopback, 0)));
        (word, _) = await Ask(Offered, (srv, s) => s.WriteAsync(srv.Frame(Inbound.RequestLogin)).AsTask());
        Assert.That((word != null, word?.Offer), Is.EqualTo((true, (ServerDataOffer) null)), "it has none");
        (word, _) = await Ask(null, async (srv, s) => { await s.WriteAsync(srv.Frame(Inbound.Extension, w => w.WriteBytes(Offer(A, true)))); await s.WriteAsync(srv.Frame(Inbound.RequestLogin)); });
        Assert.That((word != null, word?.Offer), Is.EqualTo((true, (ServerDataOffer) null)), "the bit was not agreed");
    }

    [Test] public async Task AServerThatTalksOnOrStopsGivesNoWord() {
        var (word, _) = await Ask(Offered, (_, _) => Task.CompletedTask, 300);
        Assert.That(word, Is.Null, "silent");
        (word, _) = await Ask(Offered, (srv, s) => s.WriteAsync(srv.Frame(Inbound.Extension, w => w.WriteBytes(Offer(A, true)[..^1]))).AsTask(), 300);
        Assert.That(word, Is.Null, "broken");
        (word, _) = await Ask(Offered, async (srv, s) => {
            for (long end = Environment.TickCount64 + 3000; Environment.TickCount64 < end; await Task.Delay(20)) await s.WriteAsync(srv.Frame(Inbound.Extension, w => w.WriteByte(99)));
        }, 300);
        Assert.That(word, Is.Null, "endless");
        var gone = new TcpListener(IPAddress.Loopback, 0); gone.Start();
        int port = ((IPEndPoint) gone.LocalEndpoint).Port;
        gone.Stop();
        Assert.That(await ServerDataClient.AskAsync("127.0.0.1", port, default, 2000), Is.Null, "nobody there");
        using var stop = new CancellationTokenSource(0);
        Assert.CatchAsync<OperationCanceledException>(() => ServerDataClient.AskAsync("127.0.0.1", port, stop.Token));
    }

    [Test] public async Task AMoveStopsForANeededPackOnly([Values] bool needed) {
        var srv = new FakeServer(5, 6, offer: Offered);
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        try {
            var accept = l.AcceptTcpClientAsync();
            using var t = new TcpTransport();
            ServerDataRule.Current = new(B);
            var ret = new LoginClient(t).ReturnAsync("127.0.0.1", (ushort) ((IPEndPoint) l.LocalEndpoint).Port, 1, 2, new byte[16]);
            using var client = await accept;
            var s = client.GetStream();
            await s.WriteAsync(srv.HelloFrame);
            await ReadFrame(s, srv);
            await s.WriteAsync(srv.Frame(Inbound.Extension, w => w.WriteBytes(Offer(A, needed))));
            await s.WriteAsync(srv.Frame(Inbound.RequestKey));
            Assert.That((await ReadFrame(s, srv)).body, Is.EqualTo(Says(B)));
            if (needed) Assert.That(async () => await ret.WaitAsync(TimeSpan.FromSeconds(10)), Throws.InstanceOf<ServerDataHeldException>());
            else Assert.That((await ReadFrame(s, srv)).op, Is.EqualTo((ushort) Outbound.ResponseKey));
        } finally { l.Stop(); }
    }

    static async Task<(ushort op, byte[] body)> ReadFrame(NetworkStream s, FakeServer srv) {
        var head = new byte[6]; await s.ReadExactlyAsync(head);
        var frame = new byte[6 + BitConverter.ToInt32(head, 2)]; head.CopyTo(frame, 0);
        await s.ReadExactlyAsync(frame.AsMemory(6));
        return srv.Read(frame);
    }

    const string Public = "93.184.215.14";

    // the server's own host: plain http and https, any port; another host: https only
    [TestCase("http://play.example.org/pack", "play.example.org", true)]
    [TestCase("http://PLAY.example.org.:8080/pack/", "play.example.org", true)]
    [TestCase("https://files.example.org/pack", "play.example.org", true)]
    [TestCase("http://93.184.215.14:81/", "play.example.org", true)]
    [TestCase("http://[::ffff:93.184.215.14]/", "play.example.org", true)]
    [TestCase("http://files.example.org/pack", "play.example.org", false)]
    [TestCase("http://93.184.215.15/", "play.example.org", false)]
    [TestCase("http://play.example.org@files.example.org/", "play.example.org", false)]
    [TestCase("https://user:pw@files.example.org/", "play.example.org", false)]
    [TestCase("https://files.example.org/?a=b", "play.example.org", false)]
    [TestCase("https://files.example.org/#a", "play.example.org", false)]
    [TestCase("ftp://play.example.org/", "play.example.org", false)]
    [TestCase("file:///etc/passwd", "play.example.org", false)]
    [TestCase("//play.example.org/", "play.example.org", false)]
    [TestCase("", "play.example.org", false)]
    public void AnAddressMayName(string address, string host, bool allowed) =>
        Assert.That(ServerDataPlace.Of(address, host, IPAddress.Parse(Public)), allowed ? Is.Not.Null : Is.Null);

    [Test] public void ThePlacesFilesLieUnderIt() {
        var place = ServerDataPlace.Of("https://files.example.org/a/pack", "x", IPAddress.Parse(Public));
        Assert.That(place.ListAt.AbsoluteUri, Is.EqualTo("https://files.example.org/a/pack/list.json"));
        Assert.That(place.FileAt(A).AbsoluteUri, Is.EqualTo("https://files.example.org/a/pack/files/" + A));
    }

    [TestCase("93.184.215.14", true)]
    [TestCase("0.0.0.0", false)] [TestCase("0.1.2.3", false)] [TestCase("10.0.0.1", false)] [TestCase("100.64.0.1", false)] [TestCase("100.128.0.1", true)]
    [TestCase("127.0.0.1", false)] [TestCase("127.9.9.9", false)] [TestCase("169.254.169.254", false)] [TestCase("172.15.0.1", true)] [TestCase("172.16.0.1", false)]
    [TestCase("172.31.255.255", false)] [TestCase("172.32.0.1", true)] [TestCase("192.0.0.1", false)] [TestCase("192.0.2.1", false)] [TestCase("192.168.0.1", false)]
    [TestCase("198.18.0.1", false)] [TestCase("198.19.0.1", false)] [TestCase("198.51.100.1", false)] [TestCase("203.0.113.1", false)] [TestCase("224.0.0.1", false)] [TestCase("255.255.255.255", false)]
    [TestCase("::", false)] [TestCase("::1", false)] [TestCase("::7f00:1", false)] [TestCase("::ffff:127.0.0.1", false)] [TestCase("::ffff:192.168.0.1", false)] [TestCase("::ffff:93.184.215.14", true)]
    [TestCase("::ffff:0:127.0.0.1", false)]
    [TestCase("fc00::1", false)] [TestCase("fd12::1", false)] [TestCase("fe80::1", false)] [TestCase("fe80::1%1", false)] [TestCase("fec0::1", false)] [TestCase("ff02::1", false)] [TestCase("100::1", false)]
    [TestCase("64:ff9b::7f00:1", false)] [TestCase("64:ff9b::c0a8:1", false)] [TestCase("64:ff9b::5db8:d70e", true)] [TestCase("64:ff9b:1::1", false)]
    [TestCase("2002:7f00:1::", false)] [TestCase("2002:c0a8:1::", false)] [TestCase("2002:5db8:d70e::", true)]
    [TestCase("2001::1", false)] [TestCase("2001:db8::1", false)] [TestCase("3fff::1", false)] [TestCase("2606:4700::1111", true)]
    public void OnlyTheOpenInternetIsPublic(string address, bool open) {
        Assert.That(ServerDataPlace.IsPublic(IPAddress.Parse(address)), Is.EqualTo(open));
        Assert.That(ServerDataPlace.Allowed(IPAddress.Parse(address), IPAddress.Parse(Public)), Is.EqualTo(open), "for a server in the internet");
    }

    [Test] public void AServerAtHomeMayNameItsNeighbours() {
        var home = IPAddress.Parse("192.168.0.11");
        foreach (var a in new[] { "192.168.0.12", "127.0.0.1", "fd12::1", Public }) Assert.That(ServerDataPlace.Allowed(IPAddress.Parse(a), home), Is.True, a);
        foreach (var a in new[] { "0.0.0.0", "::", "224.0.0.1", "ff02::1", "255.255.255.255" }) Assert.That(ServerDataPlace.Allowed(IPAddress.Parse(a), home), Is.False, a);
    }

    // the name is looked up when the connection is made, and the address that comes out is what is judged
    [TestCase("https://localhost:{0}/")]
    [TestCase("https://127.0.0.1:{0}/")]
    [TestCase("https://[::ffff:127.0.0.1]:{0}/")]
    [TestCase("https://2130706433:{0}/")]
    public async Task AnAddressInThePlayersNetworkIsNeverConnected(string address) {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        try {
            var place = ServerDataPlace.Of(string.Format(address, ((IPEndPoint) l.LocalEndpoint).Port), "play.example.org", IPAddress.Parse(Public));
            using var http = place.NewClient();
            var e = Assert.CatchAsync<HttpRequestException>(() => http.GetAsync(place.ListAt));
            Assert.That(e, Has.InnerException.InstanceOf<ServerDataPlaceException>().Or.InstanceOf<ServerDataPlaceException>());
            await Task.Delay(50);
            Assert.That(l.Pending(), Is.False);
        } finally { l.Stop(); }
    }

    // plain http goes to the machine the game is connected to, whatever the name says by now
    [Test] public async Task TheOwnHostIsTheGameConnectionsMachine() {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        try {
            var place = ServerDataPlace.Of($"http://no-such-name.invalid:{((IPEndPoint) l.LocalEndpoint).Port}/", "no-such-name.invalid", IPAddress.Loopback);
            using var http = place.NewClient();
            var get = http.GetAsync(place.ListAt);
            using var client = await l.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(10));
            await client.GetStream().WriteAsync("HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:1/\r\nContent-Length: 0\r\n\r\n"u8.ToArray());
            Assert.That((await get).StatusCode, Is.EqualTo(HttpStatusCode.Found), "a redirect is not followed");
        } finally { l.Stop(); }
    }
}
