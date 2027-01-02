using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// Server extension Register (docs/server-extensions.md): a request for an account against a fake login server, KMS and GMS2: what goes out,
/// how each answer reads, and that a server without the extension gets nothing new.
/// </summary>
public class RegisterClientTests {
    const string Id = "New-Player", Password = "a good one";
    static readonly byte[] Machine = Enumerable.Range(1, 16).Select(i => (byte) i).ToArray();
    static readonly ExtensionSet Registers = ExtensionSet.Of(ServerExtension.Register, ServerExtension.ChannelLoad);

    internal static byte[] AddressFrame(FakeServer srv, string url) =>
        srv.Frame(Inbound.Extension, w => { w.WriteByte(10); w.WriteByte(0); w.WriteUnicodeString(url); });

    static byte[] AnswerFrame(FakeServer srv, int status, int rule = 0, int min = 0, int max = 0) =>
        srv.Frame(Inbound.Extension, w => { w.WriteByte(10); w.WriteByte(1); w.WriteByte((byte) status); w.WriteByte((byte) rule); w.WriteShort((short) min); w.WriteShort((short) max); });

    /// <summary>The answer every connection gives: the 8 bytes of the original client and, to a server that offers extensions, this client's whole
    /// list with nothing after it. The list grows with its highest bit, so its own length counts here, not a number of bytes.</summary>
    internal static void AssertVersionAnswer(byte[] body, bool offered) {
        Assert.That(body, Has.Length.AtLeast(8), "the version answer");
        if (!offered) { Assert.That(body, Has.Length.EqualTo(8), "nothing more for a server without extensions"); return; }
        Assert.That(ExtensionBlock.TryRead(body.AsSpan(8), out var asked, out int read), "the list of extensions");
        Assert.That(asked, Is.EqualTo(ExtensionSet.Implemented));
        Assert.That(8 + read, Is.EqualTo(body.Length), "nothing after the list");
    }

    /// <summary>
    /// One request against a server that sends its hello, <paramref name="address"/> when set, RequestLogin, and <paramref name="answer"/> to
    /// the first packet after the version, then ends the connection. Gives back every packet after the version answer.
    /// </summary>
    internal static async Task<(RegisterAnswer Answer, List<(ushort Op, byte[] Body)> Sent)> Ask(ExtensionSet? offer, Func<FakeServer, byte[]> answer,
        string address = null, System.Net.Http.HttpClient http = null, bool gms2 = false, int timeoutMs = 10000,
        string webBefore = null, Action<ExtensionSet, string> heard = null) {
        var srv = new FakeServer(1, 2, gms2, offer);
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        try {
            var asking = RegisterClient.AskAsync("127.0.0.1", ((IPEndPoint) l.LocalEndpoint).Port, Id, "KR", Password, Machine, http, timeoutMs: timeoutMs, webBefore: webBefore, heard: heard);
            using var client = await l.AcceptTcpClientAsync();
            var s = client.GetStream();
            await s.WriteAsync(srv.HelloFrame);
            var version = await ReadFrame(s, srv);
            AssertVersionAnswer(version.Value.Body, offered: offer != null);
            if (address != null) await s.WriteAsync(AddressFrame(srv, address));
            await s.WriteAsync(srv.Frame(Inbound.RequestLogin));
            var sent = new List<(ushort, byte[])>();
            while (await ReadFrame(s, srv) is { } frame) {
                sent.Add(frame);
                if (sent.Count > 1) continue;
                if (answer != null) await s.WriteAsync(answer(srv));
                client.Client.Shutdown(SocketShutdown.Send);
            }
            return (await asking.WaitAsync(TimeSpan.FromSeconds(15)), sent);
        } finally { l.Stop(); }
    }

    static async Task<(ushort Op, byte[] Body)?> ReadFrame(NetworkStream s, FakeServer srv) {
        try {
            var head = new byte[6]; await s.ReadExactlyAsync(head);
            var frame = new byte[6 + BitConverter.ToInt32(head, 2)]; head.CopyTo(frame, 0);
            await s.ReadExactlyAsync(frame.AsMemory(6));
            return srv.Read(frame);
        } catch (IOException) { return null; }   // the client is through
    }

    [Test] public void TheNumbersAreThoseOfTheDocs() {
        Assert.That((int) ServerExtension.Register, Is.EqualTo(11));
        Assert.That((byte) ExtensionCommand.Register, Is.EqualTo(10));
        Assert.That(ExtensionSet.Implemented.Has(ServerExtension.Register), Is.True);
    }

    [Test] public async Task TheRequestStandsInTheLoginsPlace([Values] bool gms2) {
        var (answer, sent) = await Ask(Registers, srv => AnswerFrame(srv, 0), gms2: gms2);
        Assert.That(answer, Is.EqualTo(new RegisterAnswer(RegisterStatus.Made)));
        Assert.That(sent, Has.Count.EqualTo(1), "no login follows");
        Assert.That(sent[0].Op, Is.EqualTo(0x7E00));
        var r = new ByteReader(sent[0].Body);
        Assert.That((r.ReadByte(), r.ReadUnicodeString(), r.ReadUnicodeString(), r.ReadUnicodeString()), Is.EqualTo(((byte) 10, Id, Password, "KR")));
        Assert.That(r.ReadBytes(16), Is.EqualTo(Machine));
        Assert.That(r.Available, Is.Zero);
    }

    [TestCase(1, 0, 0, 0, RegisterStatus.Taken, RegisterRule.None)]
    [TestCase(2, 1, 3, 20, RegisterStatus.NotAllowed, RegisterRule.IdLength)]
    [TestCase(2, 5, 0, 0, RegisterStatus.NotAllowed, RegisterRule.PasswordIsId)]
    [TestCase(2, 77, 0, 0, RegisterStatus.NotAllowed, RegisterRule.None)]
    [TestCase(3, 0, 0, 0, RegisterStatus.Limited, RegisterRule.None)]
    [TestCase(4, 0, 0, 0, RegisterStatus.Closed, RegisterRule.None)]
    [TestCase(5, 0, 0, 0, RegisterStatus.Failed, RegisterRule.None)]
    [TestCase(99, 0, 0, 0, RegisterStatus.Failed, RegisterRule.None)]
    public async Task EachAnswer(int status, int rule, int min, int max, RegisterStatus expected, RegisterRule broken) {
        var (answer, _) = await Ask(Registers, srv => AnswerFrame(srv, status, rule, min, max));
        Assert.That(answer, Is.EqualTo(new RegisterAnswer(expected, broken, min, max)));
    }

    // a stock server, and a server with extensions that takes no requests
    [Test] public async Task AServerThatDoesNotOfferItGetsNothing([Values] bool stock, [Values] bool gms2) {
        var (answer, sent) = await Ask(stock ? null : ExtensionSet.Of(ServerExtension.WebLogin, ServerExtension.ChannelLoad), null,
            address: "https://127.0.0.1:1/login/register", gms2: gms2);
        Assert.That(answer.Status, Is.EqualTo(RegisterStatus.Closed));
        Assert.That(sent, Is.Empty);
    }

    // the password never goes into a packet once the web login is agreed, whatever is wrong with the address
    [TestCase(null)] [TestCase("")] [TestCase("http://127.0.0.1:1/login/register")] [TestCase("not an address")]
    public async Task WithTheWebLoginAndNoHttpsAddressItGivesUp(string address) {
        var (answer, sent) = await Ask(ExtensionSet.Of(ServerExtension.WebLogin, ServerExtension.Register), null, address);
        Assert.That(answer.Status, Is.EqualTo(RegisterStatus.Failed));
        Assert.That(sent, Is.Empty);
    }

    // a server that had the web login and does not offer it now: the hello may have been changed on the way
    [Test] public async Task WithoutTheWebLoginTheServerHadNoPasswordGoesOut() {
        var heard = new List<(ExtensionSet, string)>();
        var held = Assert.ThrowsAsync<PasswordHeldException>(() => Ask(Registers, srv => AnswerFrame(srv, 0), webBefore: "", heard: (e, web) => heard.Add((e, web))));
        Assert.That(held.MovedTo, Is.Null);
        Assert.That(heard, Is.EqualTo(new[] { (Registers, "") }), "the player is asked with the server's newest word known");
        var (answer, sent) = await Ask(Registers, srv => AnswerFrame(srv, 0));
        Assert.That((answer.Status, sent.Count), Is.EqualTo((RegisterStatus.Made, 1)), "after a yes it goes in the packet");
    }

    // the https address came over the open game connection
    [Test] public void WithAnotherHttpsHostThanBeforeNoPasswordGoesOut() {
        var held = Assert.ThrowsAsync<PasswordHeldException>(() => Ask(ExtensionSet.Of(ServerExtension.WebLogin, ServerExtension.Register), null,
            "https://other.example.test/login/register", webBefore: "login.example.test"));
        Assert.That(held.MovedTo, Is.EqualTo("other.example.test"));
    }

    [Test] public async Task TheHelloOfTheRequestIsHeard([Values] bool stock) {
        var heard = new List<(ExtensionSet, string)>();
        await Ask(stock ? null : Registers, srv => AnswerFrame(srv, 1), heard: (e, web) => heard.Add((e, web)));
        Assert.That(heard, Is.EqualTo(new[] { (stock ? ExtensionSet.Empty : Registers, "") }));
    }

    [Test] public async Task AConnectionThatEndsWithoutAnAnswerIsAFailure() {
        Assert.That((await Ask(Registers, null)).Answer.Status, Is.EqualTo(RegisterStatus.Failed));
        Assert.That((await Ask(Registers, srv => srv.Frame(Inbound.Extension, w => { w.WriteByte(10); w.WriteByte(1); w.WriteByte(0); }))).Answer.Status,
            Is.EqualTo(RegisterStatus.Failed), "an answer that is cut off is none");
    }

    [Test] public async Task ASilentServerAndNoServerAreFailures() {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        int port = ((IPEndPoint) l.LocalEndpoint).Port;
        Assert.That((await RegisterClient.AskAsync("127.0.0.1", port, Id, "KR", Password, timeoutMs: 300)).Status, Is.EqualTo(RegisterStatus.Failed));
        l.Stop();
        Assert.That((await RegisterClient.AskAsync("127.0.0.1", port, Id, "KR", Password, timeoutMs: 3000)).Status, Is.EqualTo(RegisterStatus.Failed));
    }

    // a server that is busy with other packets, or asks for the login again and again, but never answers: one request at most goes out
    [Test] public async Task AServerThatOnlyTalksIsAFailure([Values] bool asksAgain) {
        var srv = new FakeServer(1, 2, false, Registers);
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        using var stop = new CancellationTokenSource();
        try {
            var asking = RegisterClient.AskAsync("127.0.0.1", ((IPEndPoint) l.LocalEndpoint).Port, Id, "KR", Password, Machine, timeoutMs: 500);
            using var client = await l.AcceptTcpClientAsync();
            var s = client.GetStream();
            await s.WriteAsync(srv.HelloFrame);
            await ReadFrame(s, srv);
            var requests = Task.Run(async () => { int n = 0; while (await ReadFrame(s, srv) != null) n++; return n; });
            var talking = Task.Run(async () => {
                try { while (!stop.IsCancellationRequested) await s.WriteAsync(asksAgain ? srv.Frame(Inbound.RequestLogin) : srv.Frame(Inbound.Extension, w => { w.WriteByte(10); w.WriteByte(0); w.WriteUnicodeString(""); })); }
                catch (IOException) { }   // the client is through
            });
            Assert.That((await asking.WaitAsync(TimeSpan.FromSeconds(10))).Status, Is.EqualTo(RegisterStatus.Failed));
            stop.Cancel();
            await talking;
            Assert.That(await requests.WaitAsync(TimeSpan.FromSeconds(10)), Is.EqualTo(asksAgain ? 1 : 0));
        } finally { stop.Cancel(); l.Stop(); }
    }

    [Test] public void ThePasswordIsInNoText() =>
        Assert.That($"{new RegisterRequest(Id, Password, "KR", Machine)}", Does.Not.Contain(Password));

    [TestCase("ab", "12345678", RegisterRule.IdLength)]
    [TestCase("abcdefghijklmnopqrstu", "12345678", RegisterRule.IdLength)]
    [TestCase("a b c", "12345678", RegisterRule.IdCharacters)]
    [TestCase("\u00e9t\u00e9", "12345678", RegisterRule.IdCharacters)]
    [TestCase("player", "1234567", RegisterRule.PasswordLength)]
    [TestCase("player", " 2345678", RegisterRule.PasswordCharacters)]
    [TestCase("player", "2345678 ", RegisterRule.PasswordCharacters)]
    [TestCase("player", "caf\u00e9caf\u00e9", RegisterRule.PasswordCharacters)]
    [TestCase("LongPlayer", "longplayer", RegisterRule.PasswordIsId)]
    [TestCase(null, null, RegisterRule.IdLength)]
    public void TheRulesHere(string id, string password, RegisterRule rule) => Assert.That(RegisterRules.Check(id, password)?.Rule, Is.EqualTo(rule));

    [Test] public void AGoodPairBreaksNoRule() {
        Assert.That(RegisterRules.Check("abc", "12345678"), Is.Null);
        Assert.That(RegisterRules.Check(new string('Z', 20), new string('~', 64)), Is.Null);
        Assert.That(RegisterRules.Check(new string('Z', 20), new string('~', 65))?.Max, Is.EqualTo(64));
    }
}

/// <summary>The request over https, with the certificates and the server of the web login's tests.</summary>
public partial class WebLoginTests {
    static readonly ExtensionSet RegistersByWeb = ExtensionSet.Of(ServerExtension.WebLogin, ServerExtension.Register);

    [Test] public async Task ARequestForAnAccountGoesToTheHttpsAddressOnly() {
        using var http = TrustingClient();
        using var web = new TicketServer(200, "{\"version\":1,\"status\":\"made\"}");
        var (answer, sent) = await RegisterClientTests.Ask(RegistersByWeb, null, web.Url, http);
        Assert.That(answer, Is.EqualTo(new RegisterAnswer(RegisterStatus.Made)));
        Assert.That(sent, Is.Empty, "nothing on the game connection");
        using var posted = JsonDocument.Parse(await web.Body.WaitAsync(TimeSpan.FromSeconds(10)));
        string Of(string name) => posted.RootElement.GetProperty(name).GetString();
        Assert.That((Of("id"), Of("region"), Of("password"), Of("machine")),
            Is.EqualTo(("New-Player", "KR", "a good one", new Guid(Enumerable.Range(1, 16).Select(i => (byte) i).ToArray()).ToString())));
        Assert.That(posted.RootElement.GetProperty("version").GetInt32(), Is.EqualTo(1));
    }

    [TestCase(200, "{\"version\":1,\"status\":\"taken\"}", RegisterStatus.Taken, RegisterRule.None, 0)]
    [TestCase(200, "{\"version\":1,\"status\":\"closed\"}", RegisterStatus.Closed, RegisterRule.None, 0)]
    [TestCase(200, "{\"version\":1,\"status\":\"not-allowed\",\"rule\":3,\"min\":8,\"max\":64}", RegisterStatus.NotAllowed, RegisterRule.PasswordLength, 64)]
    [TestCase(200, "{\"version\":2,\"status\":\"later\"}", RegisterStatus.Failed, RegisterRule.None, 0)]
    [TestCase(200, "{\"status\":\"made\"}", RegisterStatus.Failed, RegisterRule.None, 0)]
    [TestCase(200, "<html>", RegisterStatus.Failed, RegisterRule.None, 0)]
    [TestCase(429, "", RegisterStatus.Limited, RegisterRule.None, 0)]
    [TestCase(404, "", RegisterStatus.Closed, RegisterRule.None, 0)]
    [TestCase(503, "", RegisterStatus.Failed, RegisterRule.None, 0)]
    [TestCase(302, "", RegisterStatus.Failed, RegisterRule.None, 0)]
    public async Task EachHttpsAnswer(int status, string json, RegisterStatus expected, RegisterRule rule, int max) {
        using var http = TrustingClient();
        using var web = new TicketServer(status, json, status == 302 ? "Location: https://127.0.0.1:1/\r\n" : "");
        var (answer, _) = await RegisterClientTests.Ask(RegistersByWeb, null, web.Url, http);
        Assert.That((answer.Status, answer.Rule, answer.Max), Is.EqualTo((expected, rule, max)));
    }

    // the page takes the connection and says nothing: the limit holds for the post too
    [Test] public async Task ASilentPageIsAFailure() {
        using var http = TrustingClient();
        var silent = new TcpListener(IPAddress.Loopback, 0); silent.Start();
        var time = System.Diagnostics.Stopwatch.StartNew();
        try {
            var (answer, sent) = await RegisterClientTests.Ask(RegistersByWeb, null, $"https://127.0.0.1:{((IPEndPoint) silent.LocalEndpoint).Port}/login/register", http, timeoutMs: 1000);
            Assert.That(answer.Status, Is.EqualTo(RegisterStatus.Failed));
            Assert.That(sent, Is.Empty);
            Assert.That(time.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)), "the limit of the request, not the 15 seconds of the web login");
        } finally { silent.Stop(); }
    }

    [Test] public async Task AnUntrustedCertificateGetsNoRequestForAnAccount() {
        using var web = new TicketServer(200, "{\"version\":1,\"status\":\"made\"}");
        var (answer, sent) = await RegisterClientTests.Ask(RegistersByWeb, null, web.Url);
        Assert.That(answer.Status, Is.EqualTo(RegisterStatus.Failed));
        Assert.That(sent, Is.Empty);
        Assert.That(await web.Body.WaitAsync(TimeSpan.FromSeconds(10)), Is.Null, "the post never went out");
    }
}
