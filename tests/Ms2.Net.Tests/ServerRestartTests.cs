using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The ServerRestart extension (docs/planned-restarts.md): what the server says of an announced restart, and the login with the note it gave for it.
/// The server's half is written here from the document; each login runs against it on a loopback socket.
/// </summary>
public class ServerRestartTests {
    static readonly ExtensionSet Bit = ExtensionSet.Of(ServerExtension.ServerRestart);
    static readonly byte[] Plan = [.. Enumerable.Range(1, 16).Select(i => (byte) i)];
    const long Account = 42;
    const string User = "someone", Password = "not-to-be-sent";

    static byte[] KeyOf(ECDsa key) { var q = key.ExportParameters(false).Q; return [.. q.X, .. q.Y]; }
    static ECDsa NewKey() => ECDsa.Create(ECCurve.NamedCurves.nistP256);
    static ECDsa Public(byte[] key) => ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = key[..32], Y = key[32..] } });
    static byte[] Sign(ECDsa key, byte[] data) => key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    static bool Fits(byte[] key, byte[] data, byte[] signature) {
        using var k = Public(key);
        return k.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    /// <summary>The server's keys for one plan.</summary>
    sealed class Keys : IDisposable {
        public readonly ECDsa NoteKey = NewKey(), ServerKey = NewKey();
        public RestartNote Give(byte[] plan, byte[] clientKey) {
            byte[] said = [1, .. plan, .. BitConverter.GetBytes(Account), .. clientKey];
            return new RestartNote(plan, KeyOf(ServerKey), [.. said, .. Sign(NoteKey, [.. "M2EX return note"u8, .. said])]);
        }
        public void Dispose() { NoteKey.Dispose(); ServerKey.Dispose(); }
    }

    static byte[] Body(byte kind, Action<ByteWriter> rest = null) {
        var w = new ByteWriter();
        w.WriteByte(14); w.WriteByte(kind);
        rest?.Invoke(w);
        return w.ToArray();
    }

    static RestartMessage Read(byte[] body) => RestartMessage.Read(new ByteReader(body));

    static byte[] PlanBody(int ms = 60000, int down = 600, int spread = 5, string reason = "New maps") =>
        Body(0, w => { w.WriteBytes(Plan); w.WriteInt(ms); w.WriteInt(down); w.WriteInt(spread); w.WriteUnicodeString(reason); });

    [Test] public void TheBitAndTheCommandAreThoseOfTheDocs() {
        Assert.That((int) ServerExtension.ServerRestart, Is.EqualTo(15));
        Assert.That((byte) ExtensionCommand.ServerRestart, Is.EqualTo(14));
        Assert.That(ExtensionSet.Implemented.Has(ServerExtension.ServerRestart), Is.True, "this client asks for it");
    }

    [Test] public void ThePlanReads() {
        var plan = (RestartPlanned) Read(PlanBody());
        Assert.That((plan.PlanId, plan.MsLeft, plan.DownSeconds, plan.SpreadSeconds, plan.Reason), Is.EqualTo((Plan, 60000, 600, 5, "New maps")));
        Assert.That(Read(Body(1)), Is.TypeOf<RestartEnded>());
        var down = (RestartDown) Read(Body(2, w => { w.WriteBytes(Plan); w.WriteInt(900); w.WriteInt(7); }));
        Assert.That((down.PlanId, down.DownSeconds, down.SpreadSeconds), Is.EqualTo((Plan, 900, 7)));
        Assert.That(Read(Body(99)), Is.Null, "a kind of a later server");
    }

    [Test] public void TimesPastWhatIsSensibleAreCut() {
        var plan = (RestartPlanned) Read(PlanBody(down: int.MaxValue, spread: int.MaxValue));
        Assert.That((plan.DownSeconds, plan.SpreadSeconds), Is.EqualTo((RestartMessage.MaxDownSeconds, RestartMessage.MaxSpreadSeconds)));
    }

    [TestCase(-1, 1, 1, "x")] [TestCase(1, -1, 1, "x")] [TestCase(1, 1, -1, "x")] [TestCase(1, 1, 1, "two\nlines")] [TestCase(1, 1, 1, "\u202Eturned")]
    public void APlanThatMakesNoSenseIsRefused(int ms, int down, int spread, string reason) =>
        Assert.That(() => Read(PlanBody(ms, down, spread, reason)), Throws.InstanceOf<InvalidDataException>());

    [Test] public void AReasonIsReadToItsLimit() {
        Assert.That(((RestartPlanned) Read(PlanBody(reason: new string('x', 200)))).Reason, Has.Length.EqualTo(200));
        Assert.That(((RestartPlanned) Read(PlanBody(reason: new string('x', 201)))).Reason, Is.EqualTo(new string('x', 197) + "..."));
    }

    [TestCase("New maps tonight", 16, "New maps tonight")] [TestCase("New maps tonight", 15, "New maps...")] [TestCase("New maps tonight", 11, "New maps...")]
    [TestCase("New maps. Tonight", 13, "New maps...")] [TestCase("New mapsandmore", 12, "New mapsa...")] [TestCase("\uC0C8\uC9C0\uC5ED\uACFC\uBCF4\uC2A4", 5, "\uC0C8\uC9C0...")]
    [TestCase("ab\U0001F600cdef", 6, "ab...")]
    public void ALongerTextEndsAtAWholeWord(string text, int most, string shown) => Assert.That(SeenText.Cut(text, most), Is.EqualTo(shown));

    [Test] public void ABodyOfAnotherLengthIsRefused() {
        Assert.That(() => Read([.. PlanBody(), 0]), Throws.Exception);
        Assert.That(() => Read(PlanBody()[..^1]), Throws.Exception);
        Assert.That(() => Read(Body(3, w => w.WriteBytes(new byte[16 + 64 + 152]))), Throws.Exception);
    }

    [Test] public void WithoutTheAgreedBitNothingIsRead() {
        var packet = new ByteWriter();
        packet.WriteShort(unchecked((short) Inbound.Extension)); packet.WriteBytes(Body(1));
        var p = new RawPacket((ushort) Inbound.Extension, packet.ToArray()[2..]);
        Assert.That(RestartMessage.Accept(ExtensionSet.Of(ServerExtension.ChannelLoad), p), Is.Null);
        Assert.That(RestartMessage.Accept(Bit, p), Is.TypeOf<RestartEnded>());
    }

    [Test] public void TheAskNamesThePlanAndTheKeyAndNoAccount() {
        using var note = new ReturnNote(Plan);
        var w = new ByteWriter();
        note.Request().Write(w);
        Assert.That(w.ToArray(), Is.EqualTo((byte[]) [14, 0, .. Plan, .. note.ClientKey]));
        using var other = new ReturnNote(Plan);
        Assert.That(other.ClientKey, Is.Not.EqualTo(note.ClientKey), "a key per plan");
    }

    [Test] public void OnlyTheNoteForThisPlanAndKeyIsTaken() {
        using var keys = new Keys();
        using var note = new ReturnNote(Plan);
        using var other = new ReturnNote(Plan);
        byte[] plan2 = [.. Plan.Reverse()];
        Assert.That(note.Take(keys.Give(Plan, other.ClientKey)), Is.False, "for another client");
        Assert.That(note.Take(keys.Give(plan2, note.ClientKey)), Is.False, "for another restart");
        Assert.That(note.Take(keys.Give(plan2, note.ClientKey) with { PlanId = Plan }), Is.False, "the plan inside the note counts");
        Assert.That(note.Ready, Is.False);
        Assert.That(note.Take(keys.Give(Plan, note.ClientKey)), Is.True);
        Assert.That(note.Ready, Is.True);
    }

    [Test] public void NothingOfTheNoteIsInItsText() {
        using var keys = new Keys();
        using var note = new ReturnNote(Plan);
        note.Take(keys.Give(Plan, note.ClientKey));
        Assert.That(note.ToString(), Is.EqualTo("return note"));
        Assert.That(note.Show(1, new byte[32], new byte[32]).ToString(), Is.EqualTo("ReturnShown"));
    }

    /// <summary>What the scripted login server does when it is asked who it is.</summary>
    enum Answer { Proof, ProofOfAnother, ProofOfAnotherNonce, Later, Never, Garbage, Close, Queue }

    sealed record Login(byte[] Shown, byte[] Form, byte[] ClientNonce, byte[] ServerNonce, ServerListAnswer List, LoginOutcome Outcome, Exception Failure, List<byte[]> All, ReturnStop? Asked = null);

    /// <summary>The look whether the server takes the note, without a login.</summary>
    const byte OnlyAsk = 0;

    /// <summary>One login with the note: hello offering <paramref name="offer"/>, ResponseVersion, RequestLogin, and the server's part by the document.</summary>
    static async Task<Login> Run(Keys keys, ReturnNote note, byte type, ExtensionSet? offer, Answer answer) {
        var srv = new FakeServer(1, 2, offer: offer);
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        var all = new List<byte[]>();
        byte[] shown = null, form = null, clientNonce = null, serverNonce = RandomNumberGenerator.GetBytes(32);
        try {
            var accept = l.AcceptTcpClientAsync();
            using var t = new TcpTransport();
            var login = new LoginClient(t) { Return = note, Channel = 3, WebLoginBefore = "login.example.test" };
            int port = ((IPEndPoint) l.LocalEndpoint).Port;
            Task<ServerListAnswer> listing = null; Task<LoginOutcome> logging = null; Task<ReturnStop?> asking = null;
            if (type == OnlyAsk) asking = login.AskReturnAsync("127.0.0.1", port);
            else if (type == LoginClient.ServerListType) listing = login.ServerListAsync("127.0.0.1", port, User, Password);
            else logging = login.LoginAsync("127.0.0.1", port, User, Password);
            Task client = (Task) listing ?? (Task) logging ?? asking;
            using var end = await accept;
            var s = end.GetStream();
            await s.WriteAsync(srv.HelloFrame);
            async Task<(ushort op, byte[] body)?> Next(int waitMs = 2000) {
                var head = new byte[6];
                try {
                    await s.ReadExactlyAsync(head).AsTask().WaitAsync(TimeSpan.FromMilliseconds(waitMs));
                    var frame = new byte[6 + BitConverter.ToInt32(head, 2)]; head.CopyTo(frame, 0);
                    await s.ReadExactlyAsync(frame.AsMemory(6));
                    var read = srv.Read(frame); all.Add(read.body);
                    return read;
                }
                catch (Exception e) when (e is TimeoutException or IOException) { return null; }
            }
            await Next();   // ResponseVersion
            all.Clear();
            await s.WriteAsync(answer == Answer.Queue ? srv.Frame(Inbound.WaitingTicketUpdate, w => w.WriteInt(5)) : srv.Frame(Inbound.RequestLogin));
            if (answer != Answer.Queue && offer is { } o && o.Has(ServerExtension.ServerRestart)) {
                var ask = (await Next()).Value.body;
                Assert.That(ask[..18], Is.EqualTo((byte[]) [14, 1, .. Plan]));
                clientNonce = ask[18..];
                Assert.That(clientNonce, Has.Length.EqualTo(32));
                using var another = NewKey();
                byte[] said = [.. "M2EX return server"u8, .. Plan, .. answer == Answer.ProofOfAnotherNonce ? new byte[32] : clientNonce, .. serverNonce];
                switch (answer) {
                    case Answer.Later: case Answer.Never: await s.WriteAsync(srv.Frame(Inbound.Extension, w => w.WriteBytes(Body(5, b => b.WriteByte((byte) (answer == Answer.Never ? 1 : 0)))))); break;
                    case Answer.Garbage: await s.WriteAsync(srv.Frame(Inbound.Extension, w => w.WriteBytes(Body(4, b => b.WriteByte(1))))); break;
                    case Answer.Close: end.Client.Shutdown(SocketShutdown.Both); break;
                    default: await s.WriteAsync(srv.Frame(Inbound.Extension, w => w.WriteBytes(Body(4, b => {
                        b.WriteBytes(serverNonce); b.WriteBytes(Sign(answer == Answer.ProofOfAnother ? another : keys.ServerKey, said));
                    })))); break;
                }
                if (answer == Answer.Proof && type != OnlyAsk) {
                    shown = (await Next()).Value.body;
                    var (op, body) = (await Next()).Value;
                    Assert.That(op, Is.EqualTo((ushort) Outbound.ResponseLogin));
                    form = body;
                    await s.WriteAsync(srv.Frame(Inbound.LoginResult, w => {   // the refusal "maintenance": enough to end either login
                        w.WriteByte(6); w.WriteInt(0); w.WriteUnicodeString(""); w.WriteLong(0); w.WriteLong(0); w.WriteInt(0); w.WriteByte(0); w.WriteByte(0);
                    }));
                }
            }
            Exception failure = null;
            try { await client.WaitAsync(TimeSpan.FromSeconds(10)); } catch (Exception e) { failure = e; }
            if (answer != Answer.Proof || type == OnlyAsk) while (await Next(200) != null) { }   // whatever else it sent: its sends are done, and the line is this machine
            return new Login(shown, form, clientNonce, serverNonce, failure == null && listing != null ? listing.Result : null, failure == null && logging != null ? logging.Result : null, failure, all, failure == null ? asking?.Result : null);
        } finally { l.Stop(); }
    }

    static (Keys, ReturnNote) Given() {
        var keys = new Keys();
        var note = new ReturnNote(Plan);
        Assert.That(note.Take(keys.Give(Plan, note.ClientKey)), Is.True);
        return (keys, note);
    }

    static bool Carries(IEnumerable<byte[]> sent, string text) => sent.Any(b => b.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text)) >= 0 || b.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)) >= 0);

    // both logins: the note and this client's signature over this connection's numbers, then a form with no id and no password, though both were given
    [Test] public async Task AServerThatProvesItselfGetsTheNoteAndNoPassword([Values((byte) 1, (byte) 2)] byte type) {
        var (keys, note) = Given();
        using var k = keys; using var n = note;
        var login = await Run(keys, note, type, Bit, Answer.Proof);
        Assert.That(login.Failure, Is.Null);
        byte[] given = keys.Give(Plan, note.ClientKey).Note[..(153 - 64)];
        Assert.That(login.Shown, Has.Length.EqualTo(2 + 153 + 64));
        Assert.That(login.Shown[..2], Is.EqualTo(new byte[] { 14, 2 }));
        Assert.That(login.Shown[2..(2 + given.Length)], Is.EqualTo(given));
        byte[] said = [.. "M2EX return client"u8, type, .. Plan, .. login.ClientNonce, .. login.ServerNonce, .. KeyOf(keys.ServerKey)];
        Assert.That(Fits(note.ClientKey, said, login.Shown[^64..]), Is.True, "signed for this login of this connection");
        said[18] ^= 3;
        Assert.That(Fits(note.ClientKey, said, login.Shown[^64..]), Is.False, "not for the other login");
        var form = ResponseLogin.Read(new ByteReader(login.Form));
        Assert.That((form.Type, form.User, form.Password), Is.EqualTo((type, "", "")));
        Assert.That(Carries(login.All, User) || Carries(login.All, Password), Is.False);
        Assert.That((login.List?.Refusal ?? login.Outcome?.Result)?.Success, Is.False, "the server's answer is the login's, as always");
    }

    // the wait looks with this: the server proves itself and hears nothing more, whatever it says
    [TestCase(Answer.Proof, null)] [TestCase(Answer.Later, ReturnStop.Wait)] [TestCase(Answer.Never, ReturnStop.Unknown)] [TestCase(Answer.ProofOfAnother, ReturnStop.OtherServer)]
    public async Task ALookShowsNothing(object answer, ReturnStop? why) {
        var (keys, note) = Given();
        using var k = keys; using var n = note;
        var look = await Run(keys, note, OnlyAsk, Bit, (Answer) answer);
        Assert.That(look.Failure, Is.Null);
        Assert.That(look.Asked, Is.EqualTo(why));
        Assert.That(look.All, Has.Count.EqualTo(1), "only the question");
    }

    // it never got its note: it hears whether the plan is over, has nothing to check a proof with and never logs in
    [TestCase(Answer.Proof, null)] [TestCase(Answer.ProofOfAnother, null)] [TestCase(Answer.Later, ReturnStop.Wait)] [TestCase(Answer.Never, ReturnStop.Unknown)]
    public async Task AClientWithoutItsNoteOnlyAsks(object answer, ReturnStop? why) {
        using var keys = new Keys(); using var note = new ReturnNote(Plan);
        var look = await Run(keys, note, OnlyAsk, Bit, (Answer) answer);
        Assert.That((look.Failure, look.Asked), Is.EqualTo(((Exception) null, why)));
        foreach (byte type in (byte[]) [1, 2]) {
            var login = await Run(keys, note, type, ExtensionSet.Of(), Answer.Close);
            Assert.That((login.Failure as ReturnStoppedException)?.Why, Is.EqualTo(ReturnStop.Unknown), login.Failure?.ToString());
            Assert.That(login.All, Is.Empty, "no question, no form");
        }
    }

    [Test] public async Task AQueueIsWaitedOutByTheWaitAndNotInIt([Values((byte) 0, (byte) 1, (byte) 2)] byte type) {
        var (keys, note) = Given();
        using var k = keys; using var n = note;
        var login = await Run(keys, note, type, Bit, Answer.Queue);
        Assert.That(login.Asked ?? (login.Failure as ReturnStoppedException)?.Why, Is.EqualTo(ReturnStop.Wait), login.Failure?.ToString());
        Assert.That(login.All, Is.Empty);
    }

    [Test] public async Task TwoConnectionsHaveTwoNumbers() {
        var (keys, note) = Given();
        using var k = keys; using var n = note;
        var a = await Run(keys, note, 1, Bit, Answer.Proof);
        var b = await Run(keys, note, 1, Bit, Answer.Proof);
        Assert.That(a.ClientNonce, Is.Not.EqualTo(b.ClientNonce));
    }

    [TestCase(Answer.ProofOfAnother, ReturnStop.OtherServer)] [TestCase(Answer.ProofOfAnotherNonce, ReturnStop.OtherServer)] [TestCase(Answer.Garbage, ReturnStop.OtherServer)]
    [TestCase(Answer.Later, ReturnStop.Wait)] [TestCase(Answer.Never, ReturnStop.Unknown)]
    public async Task AServerThatDoesNotProveItselfGetsNeitherNoteNorForm(object answer, ReturnStop why) {
        var (keys, note) = Given();
        using var k = keys; using var n = note;
        foreach (byte type in (byte[]) [1, 2]) {
            var login = await Run(keys, note, type, Bit, (Answer) answer);
            Assert.That((login.Failure as ReturnStoppedException)?.Why, Is.EqualTo(why), login.Failure?.ToString());
            Assert.That(login.All, Has.Count.EqualTo(1), "nothing after the question");
        }
    }

    [Test] public async Task AServerWithoutTheExtensionGetsNothingAtAll([Values] bool others) {
        var (keys, note) = Given();
        using var k = keys; using var n = note;
        var login = await Run(keys, note, 1, others ? ExtensionSet.Of(ServerExtension.ChannelLoad) : null, Answer.Close);
        Assert.That((login.Failure as ReturnStoppedException)?.Why, Is.EqualTo(ReturnStop.OtherServer));
        Assert.That(login.All, Is.Empty);
    }

    [Test] public async Task AConnectionThatEndsIsAnOrdinaryConnectError() {
        var (keys, note) = Given();
        using var k = keys; using var n = note;
        var login = await Run(keys, note, 1, Bit, Answer.Close);
        Assert.That(login.Failure, Is.InstanceOf<IOException>(), "the wait goes on after it");
    }
}
