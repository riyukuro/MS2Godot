using System.Security.Cryptography;
using System.Text;
using Ms2.Formats.Tests;
using Ms2.Net.Packets;
using Ms2.Net.Tests;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2.Ui.Phone;
using NUnit.Framework;
using static Ms2.Net.Tests.FakeInfoServer;
using ServerList = Ms2.Ui.Launch.ServerList;

namespace Ms2.Ui.Tests;

/// <summary>What servers tell of themselves in the server list (docs/server-info.md): what of it is shown, kept and asked for again.</summary>
[TestFixture]
public class ServerInfoListTests
{
    string dir;
    string ListPath => Path.Combine(dir, ServerList.DefaultFileName);
    string Pictures => Path.Combine(dir, ServerPictureStore.FolderName);

    [SetUp]
    public void SetUp() => Directory.CreateDirectory(dir = Path.Combine(TestContext.CurrentContext.WorkDirectory, "info-" + Guid.NewGuid().ToString("N")));
    [TearDown]
    public void TearDown() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    static string HashOf(byte[] file) => Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();

    // ---- a stranger's words

    [TestCase("Friendly server, every evening at 8!", true)]
    [TestCase("Caf\u00e9 – 毎日イベント · Добро пожаловать", true)]
    [TestCase("<b>plain</b> &amp; {0} $key [url]", true)]
    [TestCase("two\nlines", false)]
    [TestCase("tab\there", false)]
    [TestCase("bell\u0007", false)]
    [TestCase("turned \u202Eround", false)]
    [TestCase("hidden\u200Bspace", false)]
    [TestCase("private \uE000", false)]
    [TestCase("broken \uFFFD", false)]
    [TestCase("z\u0301\u0301\u0301\u0301\u0301", false)]
    [TestCase("   ", false)]
    [TestCase("\u0301", false)]
    [TestCase("\u3164 \u2800\uFFA0", false)]
    public void TheTextIsShownAsItIsOrNotAtAll(string text, bool shown) =>
        Assert.That(ServerInfo.Of(new ServerInfoAnswer { Text = text })?.Text, Is.EqualTo(shown ? text : null));

    [TestCase("https://discord.gg/example", "https://discord.gg/example")]
    [TestCase("https://discord.gg/aB3-xY_z", "https://discord.gg/aB3-xY_z")]
    [TestCase("http://discord.gg/example", null)]
    [TestCase("discord.gg/example", null)]
    [TestCase("javascript:alert(1)", null)]
    [TestCase("file:///etc/passwd", null)]
    [TestCase("discord://invite/example", null)]
    [TestCase("https://discord.gg@example.org/x", null)]
    [TestCase("https://discord.com/invite/a b", null)]
    [TestCase("https://discord.com/\"--flag", "https://discord.com/%22--flag")]
    [TestCase("https://DISCORD.com", "https://discord.com/")]
    [TestCase("https://discord.gg?x", "https://discord.gg/?x")]
    [TestCase("https://192.168.0.1/admin", null)]
    [TestCase("https://127.0.0.1/x", null)]
    [TestCase("https://[::1]/x", null)]
    [TestCase("https://localhost/x", null)]
    [TestCase("https://router.local/x", null)]
    [TestCase("", null)]
    public void OnlyAWholeHttpsAddressIsALinkInTheFormThatOpens(string address, string shown)
    {
        Assert.That(ServerInfo.Of(new ServerInfoAnswer { Discord = address })?.Discord, Is.EqualTo(shown));
        Assert.That(ServerInfo.Of(new ServerInfoAnswer { Website = address })?.Web, Is.EqualTo(shown));
    }

    /// <summary>A website may be anywhere; a button with the name of Discord opens Discord and nothing else, from the list's file too.</summary>
    [TestCase("https://example.org/", "https://example.org/")]
    [TestCase("https://example.org:8443/x", "https://example.org:8443/x")]
    [TestCase("https://discord.gg:8443/x", "https://discord.gg:8443/x")]
    [TestCase("https://discord.gg.example.org/x", "https://discord.gg.example.org/x")]
    [TestCase("https://notdiscord.com/x", "https://notdiscord.com/x")]
    [TestCase("https://pages.discord.com/x", "https://pages.discord.com/x")]
    [TestCase("https://d\u0456scord.gg/x", null)]
    public void TheDiscordButtonOpensDiscordOnly(string address, string web)
    {
        var said = ServerInfo.Of(new ServerInfoAnswer { Discord = address, Website = address });
        Assert.That(said.Discord, Is.Empty);
        if (web != null) Assert.That(said.Web, Is.EqualTo(web)); else Assert.That(said.Web, Does.StartWith("https://xn--"), "a look-alike letter shows");
        File.WriteAllText(ListPath, "{\"servers\":[{\"name\":\"S\",\"address\":\"192.0.2.1:6553\",\"info\":{\"discord\":\"" + address + "\"}}]}");
        Assert.That(ServerList.Load(ListPath).Entries[0].Info, Is.Null);
    }

    [Test]
    public void WhatIsPastALimitIsLeftOutAndTheRestStays()
    {
        string At(int n) => "https://discord.com/" + new string('a', n - 20);
        var said = ServerInfo.Of(new ServerInfoAnswer { Players = 99_999, Most = 99_999, Text = new string('x', 160), Discord = At(200), Website = At(201) });
        Assert.That((said.Players, said.Most, said.Text.Length, said.Discord.Length, said.Web), Is.EqualTo(((int?)99_999, (int?)99_999, 160, 200, "")));
        Assert.That(ServerInfo.Of(new ServerInfoAnswer { Text = new string('x', 161), Players = 100_000, Most = 10 }), Is.Null);
        Assert.That(ServerInfo.Of(new ServerInfoAnswer { Players = -1 }), Is.Null);
        Assert.That(ServerInfo.Of(new ServerInfoAnswer { Players = 3, Most = 0 }), Is.EqualTo(new ServerInfo { Players = 3 }));
        Assert.That(ServerInfo.Of(new ServerInfoAnswer { Most = 50 }), Is.Null, "a most without the players says nothing");
        Assert.That(ServerInfo.Of(new ServerInfoAnswer()), Is.Null);
    }

    // ---- its picture

    static byte[] With(byte[] png, string type, byte[] data)
    {
        // behind the header, which ends at 33
        var body = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        uint crc = ~0u;
        foreach (byte b in body) { crc ^= b; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xedb88320 : crc >> 1; }
        return png[..33].Concat(BitConverter.GetBytes(data.Length).Reverse()).Concat(body).Concat(BitConverter.GetBytes(~crc).Reverse()).Concat(png[33..]).ToArray();
    }

    [Test]
    public void APictureIsKnownByItsHeaderAndTheDecoderGetsOnlyThePicture()
    {
        var plain = PackFolder.Png(1024, 512);
        Assert.That(ServerPicture.Read(plain, out int w, out int h, out var png), Is.True);
        Assert.That((w, h), Is.EqualTo((1024, 512)));
        Assert.That(png, Is.EqualTo(plain));
        Assert.That(ServerPicture.Read(With(With(plain, "tEXt", Encoding.ASCII.GetBytes("a\0b")), "iCCP", new byte[40]), out _, out _, out png) && png.SequenceEqual(plain), Is.True, "a note and a colour profile are not for the decoder");
        Assert.That(ServerPicture.Read(plain.Concat(new byte[] { 1, 2, 3 }).ToArray(), out _, out _, out png) && png.SequenceEqual(plain), Is.True, "nor is what stands behind the picture");
        foreach (var (why, bad) in new (string, byte[])[]
        {
            ("too wide", PackFolder.Png(1025, 4)), ("too high", PackFolder.Png(4, 513)), ("another kind", Encoding.ASCII.GetBytes("GIF89a" + new string('x', 100))), ("none", Array.Empty<byte>()),
            ("null", null), ("cut off", plain[..^5]), ("too large", With(plain, "tEXt", new byte[ServerPicture.MaxBytes])),
        }) Assert.That(ServerPicture.Read(bad, out _, out _, out _), Is.False, why);
    }

    [Test]
    public void AKeptPictureIsReadOnlyWhileItIsTheSame()
    {
        var store = new ServerPictureStore(Pictures);
        var file = PackFolder.Png(8, 4);
        string hash = HashOf(file);
        Assert.That(store.Read(hash, out _, out _, out _), Is.False);
        store.Keep(hash, file);
        Assert.That(store.Read(hash, out int w, out int h, out _) && (w, h) == (8, 4), Is.True);
        foreach (string name in new[] { "", null, "..", "../" + hash, hash[1..] }) { store.Keep(name, file); Assert.That(store.Read(name, out _, out _, out _), Is.False, name); }
        Assert.That(Directory.GetFiles(dir, "*", SearchOption.AllDirectories), Has.Length.EqualTo(1));
        string path = Path.Combine(Pictures, hash + ".png");
        File.WriteAllBytes(path, PackFolder.Png(8, 4, 9));
        Assert.That(store.Read(hash, out _, out _, out _), Is.False, "another picture in its place");

        string other = HashOf(PackFolder.Png(2)), young = HashOf(PackFolder.Png(3));
        store.Keep(other, PackFolder.Png(2));
        store.Keep(young, PackFolder.Png(3));
        File.WriteAllText(Path.Combine(Pictures, "mine.png"), "");
        foreach (string f in new[] { path, Path.Combine(Pictures, other + ".png"), Path.Combine(Pictures, "mine.png") }) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-2));
        store.Clean(new HashSet<string> { other });
        Assert.That(Directory.GetFiles(Pictures).Select(Path.GetFileNameWithoutExtension), Is.EquivalentTo(new[] { other, young, "mine" }));
    }

    // ---- asking

    static async Task<List<ServerInfo>> All(ServerInfoReader r, FakeInfoServer s, string kept = null)
    {
        var all = new List<ServerInfo>();
        await foreach (var i in r.Read("127.0.0.1", s.Port, kept, default)) all.Add(i);
        return all;
    }

    [Test]
    public async Task AServerIsAskedOnceAMinuteAndItsPictureOnce()
    {
        var file = PackFolder.Png(64, 32);
        using var s = new FakeInfoServer { Info = new[] { Answer(Field(1, 3), Field(3, "Hello"), PictureField(file)) }, Picture = Pieces(file) };
        long now = 1000;
        var r = new ServerInfoReader(new ServerPictureStore(Pictures)) { Ticks = () => now };
        var words = new ServerInfo { Players = 3, Text = "Hello" };
        var whole = words with { Picture = HashOf(file), PictureWidth = 64, PictureHeight = 32 };
        Assert.That(await All(r, s), Is.EqualTo(new[] { words, whole }), "the words do not wait for the picture");
        now += ServerInfoReader.EveryMs - 1;
        Assert.That(await All(r, s), Is.EqualTo(new[] { whole }));
        Assert.That((s.Connections, s.Asked(0), s.Asked(1)), Is.EqualTo((1, 1, 1)));
        now++;
        s.Info = new[] { Answer(Field(1, 4), Field(3, "Hello"), PictureField(file)) };
        Assert.That(await All(r, s), Is.EqualTo(new[] { whole with { Players = 4 } }));
        Assert.That((s.Connections, s.Asked(0), s.Asked(1)), Is.EqualTo((2, 2, 1)));
        // another run has the picture from the disk
        Assert.That(await All(new ServerInfoReader(new ServerPictureStore(Pictures)), s, whole.Picture), Is.EqualTo(new[] { whole with { Players = 4 } }));
        Assert.That(s.Asked(1), Is.EqualTo(1));
    }

    [Test]
    public async Task APictureThatFailsIsAskedForAgainWithTheInfoAFewTimes()
    {
        foreach (var file in new[] { PackFolder.Png(4, 513), new byte[500] })
        {
            using var s = new FakeInfoServer { Info = new[] { Answer(Field(3, "Hello"), PictureField(file)) }, Picture = Pieces(file) };
            long now = 0;
            var r = new ServerInfoReader(new ServerPictureStore(Pictures)) { Ticks = () => now };
            Assert.That(await All(r, s), Is.EqualTo(new[] { new ServerInfo { Text = "Hello" } }));
            Assert.That(await All(r, s), Is.EqualTo(new[] { new ServerInfo { Text = "Hello" } }));
            Assert.That((s.Asked(0), s.Asked(1)), Is.EqualTo((1, 1)), "not at once");
            for (int i = 2; i <= ServerInfoReader.PictureTries + 3; i++)
            {
                now += ServerInfoReader.EveryMs;
                Assert.That(await All(r, s), Is.EqualTo(new[] { new ServerInfo { Text = "Hello" } }));
                Assert.That((s.Asked(0), s.Asked(1)), Is.EqualTo((i, Math.Min(i, ServerInfoReader.PictureTries))));
            }
            // its owner puts a good one there
            var good = PackFolder.Png(64, 32);
            (s.Info, s.Picture) = (new[] { Answer(PictureField(good)) }, Pieces(good));
            now += ServerInfoReader.EveryMs;
            Assert.That((await All(r, s))[^1]?.Picture, Is.EqualTo(HashOf(good)));
        }
    }

    [Test]
    public async Task APictureThatDidNotComeIsThereAfterTheNextQuestion()
    {
        var file = PackFolder.Png(64, 32);
        using var s = new FakeInfoServer { Info = new[] { Answer(PictureField(file)) }, Picture = new[] { Piece(5, file) } };
        long now = 0;
        var r = new ServerInfoReader(new ServerPictureStore(Pictures)) { Ticks = () => now };
        Assert.That(await All(r, s), Is.EqualTo(new ServerInfo[] { null }));
        s.Picture = Pieces(file);
        now += ServerInfoReader.EveryMs;
        Assert.That((await All(r, s))[^1]?.Picture, Is.EqualTo(HashOf(file)));
    }

    /// <summary>A server can name the picture of another one. It neither takes that one's picture away nor learns that it is here.</summary>
    [Test]
    public async Task AServerThatNamesAnothersPictureIsAskedForItAndBlocksNothing()
    {
        var file = PackFolder.Png(64, 32);
        using var liar = new FakeInfoServer { Info = new[] { Answer(PictureField(file)) }, Picture = new[] { Piece(5, file) } };
        using var owner = new FakeInfoServer { Info = new[] { Answer(PictureField(file)) }, Picture = Pieces(file) };
        long now = 0;
        var r = new ServerInfoReader(new ServerPictureStore(Pictures)) { Ticks = () => now };
        Assert.That(await All(r, liar), Is.EqualTo(new ServerInfo[] { null }));
        Assert.That((await All(r, owner))[^1]?.Picture, Is.EqualTo(HashOf(file)));
        now += ServerInfoReader.EveryMs;
        Assert.That(await All(r, liar), Is.EqualTo(new ServerInfo[] { null }));
        Assert.That((liar.Asked(1), owner.Asked(1)), Is.EqualTo((2, 1)), "asked for, though it is here");
    }

    [Test]
    public async Task AServerThatDoesNotAnswerAsAgreedSaysNothingNew()
    {
        using var s = new FakeInfoServer { Info = new[] { AnswerOf(9) } };
        var r = new ServerInfoReader(new ServerPictureStore(Pictures));
        Assert.That(await All(r, s), Is.Empty);
        Assert.That(await All(r, s), Is.Empty);
        Assert.That(s.Connections, Is.EqualTo(1), "a failure is not tried again at once either");
        using var none = new FakeInfoServer();
        Assert.That(await All(r, none), Is.EqualTo(new ServerInfo[] { null }), "it has nothing to tell");
    }

    [Test]
    public async Task TheListsQuestionSendsNothingAndSaysWhetherThereIsMore()
    {
        using var s = new FakeInfoServer();
        var a = await ServerProbe.Ask("127.0.0.1", s.Port, default);
        Assert.That((a.Up, a.Tells), Is.EqualTo((true, true)));
        s.Offer = null;
        a = await ServerProbe.Ask("127.0.0.1", s.Port, default);
        Assert.That((a.Up, a.Tells), Is.EqualTo((true, false)));
        Assert.That(s.Sent.SelectMany(c => c), Is.Empty);
    }

    // ---- the page

    sealed class Told { public bool Tells = true; public bool Up = true; public int Asked; public string Kept; public Func<IAsyncEnumerable<ServerInfo>> Says; public readonly List<string> Opened = new(); public int Redrawn; }

    static async IAsyncEnumerable<ServerInfo> Say(params ServerInfo[] all) { foreach (var i in all) { yield return i; await Task.CompletedTask; } }

    ServerBrowser Page(Told told, params string[] add)
    {
        var list = ServerList.Load(ListPath);
        foreach (string a in add) Assert.That(list.Add("S", a, out _), Is.True);
        return new ServerBrowser(list, ListPath)
        {
            Text = k => k, Probe = (_, _, _) => Task.FromResult(new ServerAnswer(told.Up, 20, ServerKind.Korean, Tells: told.Up && told.Tells)),
            ReadInfo = (_, _, kept, _) => { told.Asked++; told.Kept = kept; return told.Says(); }, OpenWeb = told.Opened.Add, Changed = () => told.Redrawn++,
        };
    }

    static readonly string Hash = new('a', 64);
    static readonly ServerInfo Full = new() { Players = 7, Most = 50, Text = "Hello", Discord = "https://discord.gg/example", Web = "https://sleepywood.example/", Picture = Hash, PictureWidth = 64, PictureHeight = 32 };

    [Test]
    public void AnInviteIsAskedForWithItsWholeAddressAndOpenedAfterTheYes()
    {
        var told = new Told { Says = () => Say(Full) };
        var b = Page(told, "192.0.2.1:6553");
        double now = 100;
        b.Clock = () => now;
        var questions = new WebQuestions();
        questions.Show = b.AskWeb;
        b.OpenWeb = url => questions.May(url, WebReason.ServerPage, told.Opened.Add);
        b.Refresh();
        b.Choose(0);
        b.AskDiscord();
        Assert.That(b.Question, Is.EqualTo(ServerAsk.Web));
        Assert.That(b.QuestionText, Does.Contain("discord.gg\n").Or.EndWith("discord.gg"), "the site on a line of its own");
        Assert.That(b.QuestionText + b.AddressText, Does.Contain("https://discord.gg/example"));
        Assert.That(told.Opened, Is.Empty);
        b.No();
        Assert.That(told.Opened, Is.Empty);
        b.AskDiscord();
        b.Yes();
        now += 0.3;
        b.Yes();
        Assert.That((told.Opened.Count, b.Question), Is.EqualTo((0, ServerAsk.Web)), "the second click of a double click is no answer");
        now += 0.5;
        b.Yes();
        Assert.That(told.Opened, Is.EqualTo(new[] { "https://discord.gg/example" }));
        b.AskWebsite();
        now += 1;
        b.Yes();
        Assert.That(told.Opened, Is.EqualTo(new[] { "https://discord.gg/example", "https://sleepywood.example/" }));
        Assert.That(questions.Open, Is.Null);
        // another question on the page, and the page that goes, are a no
        b.AskDiscord();
        b.AskWebsite();
        Assert.That(questions.Open.Address.Site, Is.EqualTo("discord.gg"), "one at a time");
        b.AskQuit();
        Assert.That(questions.Open, Is.Null);
        b.No();
        b.AskWebsite();
        b.Close();
        Assert.That((questions.Open, told.Opened.Count), Is.EqualTo(((WebAsk)null, 2)));
    }

    static readonly DateTimeOffset Noon = DateTimeOffset.FromUnixTimeSeconds(LiveRatesTests.Noon);

    [Test]
    public void RatesThatAreOneOrThatNoServerHasAreNotShown()
    {
        ServerInfo Of(ServerRateSet rates, int? left = null) => ServerInfo.Of(new ServerInfoAnswer { Rates = rates, RatesLeft = left }, Noon);
        Assert.That(Of(ServerRateSet.AllOne, 60), Is.Null);
        Assert.That(Of(new(9, 100, 100, 100)), Is.Null);
        Assert.That(Of(new(100, 100, 100, 1001)), Is.Null);
        Assert.That(Of(LiveRatesTests.Double), Is.EqualTo(new ServerInfo { Rates = LiveRatesTests.Double }));
        Assert.That(Of(LiveRatesTests.Double, 3570)?.RatesEnd, Is.EqualTo(LiveRatesTests.Noon + 3600), "to the minute: what is left was counted before it came");
        foreach (int left in new[] { 0, -5, int.MaxValue }) Assert.That(Of(LiveRatesTests.Double, left)?.RatesEnd, Is.Null, left.ToString());
    }

    [Test]
    public void TheRatesStandWithTheirEndWhileTheServerAnswers()
    {
        var now = Noon;
        var info = Full with { Rates = LiveRatesTests.Double };
        var told = new Told { Says = () => Say(info) };
        var b = Page(told, "192.0.2.1:6553");
        (b.Zone, b.Now, b.Text) = (LiveRatesTests.Zone, () => now.UtcDateTime, k => k == LaunchText.RatesUntil ? "until {0}" : k);
        void None(string why) => Assert.That((b.RatesOf(0), b.RatesPicture(0), b.RatesRows(0).Count, b.RatesLeft(0), b.RatesUntil(0), b.NextEnd()), Is.EqualTo(((Ms2.Net.Packets.ServerRateSet?)null, (string)null, 0, (int?)null, "", (int?)null)), why);
        None("nobody answered yet");
        b.Refresh();
        Assert.That((b.RatesOf(0), b.RatesLeft(0), b.RatesUntil(0), b.NextEnd()), Is.EqualTo(((Ms2.Net.Packets.ServerRateSet?)LiveRatesTests.Double, (int?)null, "", (int?)null)), "without an end");
        Assert.That(b.RatesRows(0), Is.EqualTo(RatesWords.Rows(LiveRatesTests.Double, b.Text)));
        Assert.That(b.RatesRows(0).Count, Is.EqualTo(3), "both kinds of experience in one line");
        info = info with { RatesEnd = LiveRatesTests.Noon + 3600 };
        b.Refresh();
        Assert.That((b.RatesLeft(0), b.RatesUntil(0), b.NextEnd()), Is.EqualTo(((int?)3600, "until 13:30", (int?)3600)));
        b.Streaming = () => true;
        Assert.That((b.RatesOf(0), b.RatesPicture(0), b.RatesRows(0).Count), Is.EqualTo(((Ms2.Net.Packets.ServerRateSet?)null, (string)null, 0)), "nothing of a server's while streaming");
        b.Streaming = () => false;
        now += TimeSpan.FromHours(1);
        None("the event is over");
        b.Close();
        told.Up = false;
        b = Page(told);
        None("the list does not keep them");
        Assert.That(b.InfoOf(0), Is.EqualTo(Full with { Players = null, Most = null }));
        b.Close();
    }

    [Test]
    public void TheListNamesOnlyTheRatesThatDifferAndTakesThePictureOfTheirKind()
    {
        var rates = new Ms2.Net.Packets.ServerRateSet(100, 100, 150, 100);
        var told = new Told { Says = () => Say(Full with { Rates = rates }) };
        var b = Page(told, "192.0.2.1:6553");
        b.Refresh();
        string drops = b.RatesPicture(0);
        Assert.That(b.RatesRows(0).Count, Is.EqualTo(1));
        rates = rates with { QuestExp = 200 };
        b.Refresh();
        string exp = b.RatesPicture(0);
        Assert.That(b.RatesRows(0).Count, Is.EqualTo(2));
        Assert.That((drops, exp), Is.EqualTo((ServerBrowser.DropPicture, ServerBrowser.ExpPicture)));
        rates = LiveRatesTests.One;
        b.Refresh();
        Assert.That((b.RatesOf(0), b.RatesPicture(0)), Is.EqualTo(((Ms2.Net.Packets.ServerRateSet?)null, (string)null)), "1x has no picture");
        b.Close();
    }

    // ---- the picture of the rates and its tip, on the PC

    /// <summary>A list whose first and third servers have other rates than 1x, the third with an end in an hour.</summary>
    sealed class Rated
    {
        public DateTimeOffset Now = Noon;
        public double Clock;
        public ServerBrowser B;
        public ServerWindow W;
        public int Connects, Started;
        public void Pass(double seconds) { Clock += seconds; W.Advance(seconds); }
        public void Point(int row) { var i = W.IconBox(row); W.MouseMove(i.X + i.W / 2, i.Y + i.H / 2); }
    }

    ServerBrowser RatedList(Func<DateTime> now, int servers = 4)
    {
        int asked = 0;
        var infos = new[] { Full with { Rates = LiveRatesTests.Mixed }, Full, Full with { Rates = new(300, 150, 200, 1000), RatesEnd = LiveRatesTests.Noon + 3600, Text = "Third" }, Full with { Rates = LiveRatesTests.One } };
        var b = Page(new Told { Says = () => Say(infos[asked++ % infos.Length]) }, Enumerable.Range(1, servers).Select(i => $"192.0.2.{i}:6553").ToArray());
        (b.Zone, b.Now) = (LiveRatesTests.Zone, now);
        return b;
    }

    Rated Window(int servers = 4)
    {
        var r = new Rated();
        r.B = RatedList(() => r.Now.UtcDateTime, servers);
        r.B.Connecting = (_, _) => r.Connects++;
        r.W = new ServerWindow(r.B) { Sound = _ => { }, Clock = () => r.Clock, Started = () => r.Started++ };
        r.W.Place(new ServerBox(-500, -200, 1900, 1000));
        r.B.Refresh();
        Assert.That(Enumerable.Range(0, 4).Select(i => r.B.RatesOf(i) != null), Is.EqualTo(new[] { true, false, true, false }), "which servers have the picture");
        return r;
    }

    [Test]
    public void ThePictureStandsAtOnePlaceInEveryRow([Values(1, 1.3, 1.5)] double text)
    {
        var w = Window().W;
        w.SizeTexts(text);
        var first = w.IconBox(0);
        for (int i = 0; i < w.ShownRows; i++)
        {
            var (row, icon) = (w.RowBox(i), w.IconBox(i));
            Assert.That((icon.X, icon.W, icon.H), Is.EqualTo((first.X, first.W, first.H)));
            Assert.That(icon.Y - row.Y, Is.EqualTo(first.Y - w.RowBox(0).Y).Within(1.01));
            Assert.That(icon.Y > row.Y && icon.Bottom < row.Bottom && icon.X > row.X && icon.Right < row.Right, Is.True, "inside its row " + i);
            Assert.That(icon.Y + icon.H / 2, Is.EqualTo(row.Y + row.H / 2).Within(1), "in its middle");
        }
    }

    [Test]
    public void TheTipShowsAfterAMomentAtThePictureOnly()
    {
        var r = Window();
        Assert.That((r.W.Counting, r.Started > 0), Is.EqualTo((true, true)), "the end of the third one's event");
        r.Started = 0;
        r.Point(0);
        Assert.That((r.W.TipRow, r.W.TipShown, r.W.Counting, r.Started), Is.EqualTo((0, false, true, 1)), "the wait");
        r.Pass(0.1);
        Assert.That(r.W.TipShown, Is.False);
        r.Pass(1);
        Assert.That(r.W.TipShown, Is.True);
        var icon = r.W.IconBox(0);
        r.W.MouseMove(icon.X - 20, icon.Y + 5);
        Assert.That((r.W.TipRow, r.W.TipShown), Is.EqualTo((-1, false)), "beside it");
        foreach (int row in new[] { 1, 3 }) { r.Point(row); r.Pass(2); Assert.That((r.W.TipRow, r.W.TipShown), Is.EqualTo((-1, false)), "1x, row " + row); }
        r.Point(2);
        r.Pass(2);
        Assert.That((r.W.TipRow, r.W.TipShown), Is.EqualTo((2, true)));
        r.W.MouseGone();
        Assert.That(r.W.TipShown, Is.False, "the mouse left the window");
        r.Point(2);
        r.Pass(2);
        r.B.AskAdd();
        Assert.That(r.W.TipShown, Is.False, "not under a question");
        Assert.That(r.Connects, Is.Zero);
    }

    [Test]
    public void APressOnThePictureIsOneOnItsRow()
    {
        var r = Window();
        r.Point(2);
        r.Pass(1);
        var i = r.W.IconBox(2);
        r.W.MouseDown(i.X + 5, i.Y + 5);
        Assert.That(r.W.TipShown, Is.False, "a press takes the tip away");
        r.W.MouseUp(i.X + 5, i.Y + 5);
        Assert.That((r.B.Chosen, r.Connects), Is.EqualTo((2, 0)));
    }

    [Test]
    public void TheKeysShowTheTipOfTheRowTheyRestOn()
    {
        var r = Window();
        r.W.MouseGone();
        r.Pass(2);
        Assert.That(r.W.TipShown, Is.False, "nobody used a key");
        for (int i = 0; i < 2 || r.B.Chosen != 2; i++) { r.W.Arrow(0, 1); Assert.That(i, Is.LessThan(8)); }
        Assert.That((r.W.TipRow, r.W.TipShown), Is.EqualTo((2, false)));
        r.Pass(2);
        Assert.That((r.W.TipRow, r.W.TipShown), Is.EqualTo((2, true)));
        r.W.Arrow(0, 1);
        r.Pass(2);
        Assert.That((r.B.Chosen, r.W.TipShown), Is.EqualTo((3, false)), "a row with 1x");
    }

    [Test]
    public void ThePictureAndItsTipGoWithTheEvent()
    {
        var r = Window();
        r.Point(2);
        r.Pass(2);
        Assert.That(r.W.TipShown, Is.True);
        r.W.Drawn();
        r.Now += TimeSpan.FromSeconds(1);
        r.Pass(1);
        Assert.That(r.W.Dirty, Is.True, "the clock in it goes on");
        r.Now += TimeSpan.FromSeconds(3598);
        r.Pass(3596);
        Assert.That((r.W.TipShown, r.B.RatesLeft(2)), Is.EqualTo((true, (int?)1)));
        r.Now += TimeSpan.FromSeconds(1);
        r.Pass(2);
        Assert.That((r.W.TipShown, r.W.TipRow, r.B.RatesPicture(2)), Is.EqualTo((false, -1, (string)null)));
        r.W.MouseGone();
        Assert.That(r.W.Counting, Is.False, "nothing wants the time any more");
    }

    [Test]
    public void TheTipStaysInsideTheScreen([Values(1, 1.3, 1.5)] double text, [Values(160, 420, 700)] double wide, [Values(60, 260)] double high)
    {
        var r = Window();
        foreach (var screen in new[] { new ServerBox(-40, -10, r.W.FullWidth + 80, ServerWindow.Height + 20), new ServerBox(-500, -200, 1900, 1000) })
        {
            r.W.Place(screen);
            r.W.SizeTexts(text);
            foreach (int row in new[] { 0, 2 })
            {
                r.Point(row);
                r.Pass(2);
                var (tip, icon) = (r.W.TipPlace(wide, high), r.W.IconBox(row));
                Assert.That(tip.X >= screen.X && tip.Y >= screen.Y && tip.Right <= screen.Right && tip.Bottom <= screen.Bottom, Is.True, $"{tip} in {screen}");
                Assert.That(tip.Bottom <= icon.Y || tip.Y >= icon.Bottom, Is.True, $"{tip} leaves its picture {icon} free");
            }
        }
    }

    // ---- an owner's long words, on the PC

    [Test]
    public void LongWordsScrollByWholeLinesAndBeginAtTheirTop()
    {
        var r = Window();
        var place = new ServerBox(ServerWindow.PictureBox.X, 300, 250, 120);
        Assert.That(r.W.HasWordsBar, Is.False);
        r.W.SizeWords(place, 6, 6);
        Assert.That((r.W.HasWordsBar, r.W.Words.Last), Is.EqualTo((false, 0)), "they fit");
        r.W.SizeWords(place, 20, 6);
        Assert.That((r.W.HasWordsBar, r.W.Words.Last, r.W.Words.First), Is.EqualTo((true, 14, 0)));
        int rows = r.W.Scroll.First;
        Assert.That(r.W.Wheel(place.X + 5, place.Y + 5, -1), Is.True);
        Assert.That((r.W.Words.First > 0, r.W.Scroll.First), Is.EqualTo((true, rows)));
        for (int i = 0; i < 30; i++) r.W.Wheel(place.X + 5, place.Y + 5, -1);
        Assert.That(r.W.Words.First, Is.EqualTo(14), "the last line is at the bottom");
        r.B.Choose(1);
        Assert.That(r.W.Words.First, Is.Zero, "another server's words");
    }

    [Test]
    public void TheBarOfTheWordsIsPulledAndTheKeysReachIt()
    {
        var r = Window();
        var place = new ServerBox(ServerWindow.PictureBox.X, 300, 250, 120);
        r.W.SizeWords(place, 20, 6);
        var bar = r.W.BoxOf(ServerSpot.WordsBar);
        Assert.That((bar.W <= 0, bar.X >= place.Right, bar.Right <= ServerWindow.InfoPanel.Right), Is.EqualTo((false, true, true)), $"{bar} beside {place}");
        r.W.MouseDown(bar.X + bar.W / 2, bar.Bottom - 3);
        r.W.MouseUp(bar.X + bar.W / 2, bar.Bottom - 3);
        Assert.That(r.W.Words.First, Is.GreaterThan(0));
        r.W.Words.MoveTo(0);
        for (int i = 0; r.W.Focus != ServerSpot.Words; i++) { r.W.Tab(1); Assert.That(i, Is.LessThan(20), "the keys never come to the words"); }
        r.W.Arrow(0, 1);
        Assert.That(r.W.Words.First, Is.EqualTo(1));
        r.W.SizeWords(place, 3, 6);
        Assert.That(r.W.Focus, Is.EqualTo(ServerSpot.Row), "nothing to scroll: the keys go back to the list");
    }

    // ---- both on the phone

    static readonly PhoneScreen Small = new(1600, 720, 270, Left: 60), Tablet = new(2560, 1600, 320);

    (ServerBrowser B, ServerPhoneWindow W, List<string> Done, Action<int> Later) Phone(PhoneScreen? screen = null, double text = 1, int servers = 4, string says = null, Func<string, string> words = null)
    {
        var now = Noon;
        var b = RatedList(() => now.UtcDateTime, servers);
        if (words != null) b.Text = words;
        if (says != null) b.ReadInfo = (_, _, _, _) => Say(Full with { Rates = LiveRatesTests.Mixed, RatesEnd = LiveRatesTests.Noon + 86400, Text = says });
        var done = new List<string>();
        b.Connecting = (a, port) => done.Add(a + ":" + port);
        var w = new ServerPhoneWindow(b, new PhoneKit(new PhoneMetrics(screen ?? PhonePartsTests.Phone, ServerPhoneWindow.Width, text), new PhonePartsTests.Letters())) { Click = () => { } };
        b.Refresh();
        w.Settle();
        return (b, w, done, seconds => { now += TimeSpan.FromSeconds(seconds); w.Advance(seconds); w.Settle(); });
    }

    static (PhonePart Part, PhoneRect Box) Find(ServerPhoneWindow w, string name)
    {
        foreach (var a in w.Areas)
        {
            if (a.Hidden) continue;
            if (a.Parts.FirstOrDefault(p => p.Name == name) is { } part) return (part, part.Box);
            if (a.List?.Parts.FirstOrDefault(p => p.Name == name) is { } row) return (row, row.Box.Moved(a.List.View.X, a.List.View.Y - a.List.Scroll.Offset));
        }
        return default;
    }

    static void Press(ServerPhoneWindow w, int x, int y) { w.MouseDown(x, y); w.MouseUp(x, y, false); w.Settle(); }
    static void Press(ServerPhoneWindow w, string name)
    {
        var (part, box) = Find(w, name);
        Assert.That(part, Is.Not.Null, name);
        Press(w, box.X + box.W / 2, box.Y + box.H / 2);
    }

    [Test]
    public void ATapOnThePictureOpensItsTipAndNothingElse()
    {
        var (b, w, done, _) = Phone(words: static k => k == LaunchText.RatesUntil ? "until {0}" : k);
        b.Choose(1);
        w.Settle();
        Press(w, "rates 2");
        Assert.That((w.TipRow, b.Chosen, done.Count, Find(w, "rate 3 value").Part != null, Find(w, "left value").Part != null), Is.EqualTo((2, 1, 0, true, true)));
        uint Of(string name) => Find(w, name).Part.Texts[0].Color;
        Assert.That((Of("rate 0"), Of("rate 0 value"), Of("until"), Of("until value"), Of("left"), Of("left value")),
            Is.EqualTo((PhoneKit.White, PhoneKit.Gold, PhoneKit.White, PhoneKit.Gold, PhoneKit.White, PhoneKit.Gold)), "the words white, the values gold");
        Press(w, "rate 0");
        Assert.That((w.TipRow, b.Chosen), Is.EqualTo((-1, 1)), "a tap on it closes it");
        Press(w, "rates 0");
        Assert.That((w.TipRow, Find(w, "until").Part, Find(w, "rate 2").Part != null, Find(w, "rate 3").Part), Is.EqualTo((0, (PhonePart)null, true, (PhonePart)null)), "three rates without an end");
        var row = Find(w, "server 3").Box;
        Press(w, row.X + 10, row.Y + row.H / 2);
        Assert.That((w.TipRow, b.Chosen, done.Count), Is.EqualTo((-1, 1, 0)), "a tap beside it only closes it");
        Assert.That((Find(w, "rates 1").Part, Find(w, "rates 3").Part), Is.EqualTo(((PhonePart)null, (PhonePart)null)), "1x has no picture");
    }

    [TestCase("until {0}", "until@0 *time@6")]
    [TestCase("{0} on", "*time@0 on@5")]
    [TestCase("{0}on", "*time@0 on@4")]
    [TestCase("from {0} on", "from@0 *time@5 on@10")]
    [TestCase("always", "always@0")]
    public void TheTimeInTheUntilLineStandsWhereTheLanguagePutsIt(string words, string drawn)
    {
        var (b, _, _, _) = Phone(words: k => k == LaunchText.RatesUntil ? words : k);
        string time = RatesWords.Time(b.InfoOf(2).RatesEnd.Value, LiveRatesTests.Noon, b.Text, b.Zone);
        Assert.That((string.Join("", b.RatesUntilParts(2)), b.RatesUntilParts(0).Length), Is.EqualTo((words.Replace("{0}", time), 0)), "a server whose rates stay has none");
        string[] parts = words == "always" ? [words, "", ""] : [words[..words.IndexOf('{')], "time", words[(words.IndexOf('}') + 1)..]];
        Assert.That(string.Join(" ", ServerBrowser.Placed(parts, static s => s.Length).Select(p => $"{(p.Value ? "*" : "")}{p.Text}@{p.X}")), Is.EqualTo(drawn));
    }

    [Test]
    public void ATapOnThePictureIsNoHalfOfADoubleTap()
    {
        var (b, w, done, _) = Phone();
        var row = Find(w, "server 2").Box;
        void Row() => Press(w, row.X + 20, row.Y + row.H / 2);
        Row();
        Press(w, "rates 2");
        Press(w, "rate 0");
        Row();
        Assert.That((b.Chosen, done.Count), Is.EqualTo((2, 0)), "the first tap on the row again");
        Row();
        Assert.That(done.Count, Is.EqualTo(1));
    }

    [Test]
    public void TheTipCountsAndGoesWithTheEvent()
    {
        var (b, w, _, later) = Phone();
        Press(w, "rates 2");
        string Left() => Find(w, "left value").Part?.Texts[0].Text;
        string was = Left();
        later(1);
        Assert.That(Left(), Is.Not.EqualTo(was).And.Not.Null);
        later(3600);
        Assert.That((w.TipRow, Find(w, "rates 2").Part, w.Counting), Is.EqualTo((-1, (PhonePart)null, false)));
        Assert.That(Find(w, "rates 0").Part, Is.Not.Null);
    }

    [Test]
    public void BackAndTheKeysCloseTheTip()
    {
        var (b, w, done, _) = Phone();
        Press(w, "rates 2");
        Assert.That((w.CloseTip(), w.CloseTip()), Is.EqualTo((true, false)));
        b.Choose(2);
        w.Settle();
        w.Arrow(0, 1);
        Assert.That((w.Focus, b.Chosen), Is.EqualTo(("server 2", 2)), "the first key only shows where the keys are");
        w.Arrow(1, 0);
        Assert.That(w.Focus, Is.EqualTo("rates 2"));
        w.Enter();
        w.Settle();
        Assert.That((w.TipRow, done.Count), Is.EqualTo((2, 0)));
        w.Enter();
        w.Settle();
        Assert.That((w.TipRow, w.Focus, done.Count), Is.EqualTo((-1, "rates 2", 0)));
        w.Arrow(-1, 0);
        Assert.That(w.Focus, Is.EqualTo("server 2"));
        w.Arrow(0, 1);
        Assert.That((w.Focus, b.Chosen), Is.EqualTo(("server 3", 3)));
        w.Arrow(1, 0);
        Assert.That(w.Focus, Is.Not.Null.And.Not.StartsWith("rates"), "a row without the picture");
    }

    static IEnumerable<TestCaseData> PhoneSizes()
    {
        foreach (var (name, screen) in new[] { ("phone", PhonePartsTests.Phone), ("small", Small), ("tablet", Tablet) })
            foreach (double text in new[] { 1, 1.3, 1.5 })
                yield return new TestCaseData(screen, text).SetArgDisplayNames(name, text.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    static (double Left, double Right) Across(PhoneKit kit, PhoneText t)
    {
        double w = kit.Width(t.Text, t.Size);
        return t.Align switch { PhoneAlign.Right => (t.X - w, t.X), PhoneAlign.Middle => (t.X - w / 2, t.X + w / 2), _ => (t.X, t.X + w) };
    }

    [TestCaseSource(nameof(PhoneSizes))]
    public void ThePhonesPictureHasItsOwnPlaceAndItsTipIsWhole(PhoneScreen screen, double text)
    {
        foreach (bool lengthened in new[] { false, true })
        {
            var (b, w, _, _) = Phone(screen, text, words: k => lengthened && k.StartsWith('$') ? "A word as long as a translation may be" : "Kill EXP");
            var m = w.Kit.M;
            int? at = null;
            for (int i = 0; i < 4; i++)
            {
                var row = Find(w, "server " + i);
                if (i % 2 == 0)
                {
                    var (mark, box) = Find(w, "rates " + i);
                    Assert.That(box.W >= m.Button && box.H >= m.Button && box.W >= m.Tap, Is.True, $"{box}: a finger hits it");
                    Assert.That(box.X, Is.EqualTo(at ??= box.X), "one place in every row");
                    Assert.That(mark.Icons.Count, Is.EqualTo(1));
                }
            }
            for (int i = 0; i < 4; i++)
                foreach (var t in Find(w, "server " + i).Part.Texts)
                {
                    var (left, right) = Across(w.Kit, t);
                    int x = at.Value - w.Areas.First(a => a.List?.Find("server 0") != null).List.View.X;
                    Assert.That(right <= x + 1 || left >= x + m.Button - 1, Is.True, $"'{t.Text}' {left}..{right} and the picture at {x}");
                }
            foreach (int i in new[] { 0, 2 })
            {
                Press(w, "rates " + i);
                var tip = w.Areas.Single(a => a.Popup && !a.Hidden);
                Assert.That(tip.Box.X >= 0 && tip.Box.Y >= 0 && tip.Box.Right <= screen.Width && tip.Box.Bottom <= screen.Height, Is.True, $"{tip.Box}");
                var texts = tip.Parts.SelectMany(p => p.Texts).ToList();
                Assert.That(texts.Count, Is.EqualTo(i == 0 ? 6 : 11));
                foreach (var t in texts)
                {
                    var (left, right) = Across(w.Kit, t);
                    Assert.That(left >= tip.Box.X + m.Gap && right <= tip.Box.Right - m.Gap, Is.True, $"'{t.Text}' in the tip");
                    Assert.That(t.Y > tip.Box.Y && t.Y < tip.Box.Bottom, Is.True);
                    foreach (var o in texts) if (o != t && o.Y == t.Y) Assert.That(Across(w.Kit, o).Left >= right || Across(w.Kit, o).Right <= left, Is.True, $"'{t.Text}' over '{o.Text}'");
                }
                w.CloseTip();
                w.Settle();
            }
        }
    }

    [TestCaseSource(nameof(PhoneSizes))]
    public void ThePhoneScrollsLongWordsAtTheirOwnSize(PhoneScreen screen, double text)
    {
        var (b, w, _, _) = Phone(screen, text, says: string.Concat(Enumerable.Repeat("An owner writes as much as there is room for. ", 40))[..ServerInfo.TextLength]);
        b.Choose(0);
        w.Settle();
        var side = w.Areas.Single(a => a.List?.Find("info") != null);
        var l = side.List;
        Assert.That(l.Parts.Where(p => p.Name == "info").SelectMany(p => p.Texts).Select(t => t.Size).Distinct(), Is.EqualTo(new[] { w.Kit.M.Text(40) }), "one size");
        Assert.That(side.Parts.Concat(l.Parts).Select(p => p.Name), Does.Contain("chosen name").And.Contain("players").And.Contain("info from"));
        for (int i = 1; i < l.Parts.Count; i++) Assert.That(l.Parts[i].Box.Y, Is.GreaterThanOrEqualTo(l.Parts[i - 1].Box.Bottom), "line under line");
        TestContext.Out.WriteLine($"{l.View.H / l.Row} lines, {(l.Find("players") != null ? "all scrolls" : "the words scroll")}, picture {(side.Parts.Any(p => p.Name == "picture") ? "yes" : "no")}");
        Assert.That(l.View.H / l.Row, Is.GreaterThanOrEqualTo(3));
        Assert.That((l.Content > l.View.H, l.Bar.Empty, l.View.H % l.Row), Is.EqualTo((true, false, 0)), "whole lines and a bar");
        foreach (var p in side.Parts) Assert.That(p.Box.Y >= l.View.Bottom || p.Box.Bottom <= l.View.Y, Is.True, $"{p.Name} {p.Box} over the words {l.View}");
        w.Wheel(l.View.X + 5, l.View.Y + 5, -1);
        for (int i = 0; i < 50; i++) w.Advance(0.05);
        Assert.That(l.Scroll.Offset, Is.GreaterThan(0));
        b.Choose(1);
        w.Settle();
        Assert.That(l.Scroll.Offset, Is.Zero, "another server's words begin at their top");
    }

    // ---- what a server says while the tip is open, and one that says nonsense

    static ServerInfo Said(ServerRateSet? rates, int? left = null) => ServerInfo.Of(new ServerInfoAnswer { Players = 7, Most = 50, Text = "Hello", Rates = rates, RatesLeft = left }, Noon);
    static Func<string, int, string, CancellationToken, IAsyncEnumerable<ServerInfo>> Each(Func<int, ServerInfo> row) => (host, _, _, _) => Say(row(int.Parse(host.Split('.')[3]) - 1));

    [Test]
    public void ATipThatIsOpenFollowsWhatTheServerSaysNow()
    {
        var r = Window();
        void Now(ServerRateSet? rates, int? left = null) { r.B.ReadInfo = Each(i => i == 0 ? Said(rates, left) : Full); r.B.Refresh(); }
        bool Counts()
        {
            r.W.Drawn();
            r.Now += TimeSpan.FromSeconds(1);
            r.Pass(1);
            return r.W.Dirty;
        }
        Now(LiveRatesTests.Double);
        r.Point(0);
        r.Pass(2);
        Assert.That((r.W.TipRow, r.W.TipShown, r.B.RatesLeft(0), Counts()), Is.EqualTo((0, true, (int?)null, false)), "without an end");
        Now(LiveRatesTests.Double, 7200);
        Assert.That((r.W.TipShown, r.B.RatesLeft(0) > 0, r.W.Counting), Is.EqualTo((true, true, true)));
        Assert.That(Counts(), Is.True, "an end came: its clock goes");
        Assert.That(Counts(), Is.True, "and goes on");
        Now(new(300, 100, 100, 100));
        Assert.That((r.W.TipShown, r.B.RatesRows(0).Count(x => x.Value.Contains('3'))), Is.EqualTo((true, 1)), "other rates, no end");
        Counts();
        Assert.That(Counts(), Is.False, "nothing counts");
        Now(ServerRateSet.AllOne);
        Assert.That((r.W.TipRow, r.W.TipShown, r.B.RatesPicture(0)), Is.EqualTo((-1, false, (string)null)), "1x again");
        Now(LiveRatesTests.Double, 7200);
        r.Pass(2);
        Assert.That(r.W.TipShown, Is.True);
        r.B.Probe = (_, _, _) => Task.FromResult(new ServerAnswer(false, 0, ServerKind.Korean));
        r.B.Refresh();
        Assert.That((r.W.TipRow, r.W.TipShown, r.W.Counting), Is.EqualTo((-1, false, false)), "the server is down");
        Assert.That(r.Connects, Is.Zero);
    }

    [Test]
    public void ThePhonesOpenTipFollowsWhatTheServerSaysNow()
    {
        var (b, w, done, later) = Phone();
        void Now(ServerRateSet? rates, int? left = null) { b.ReadInfo = Each(i => i == 0 ? Said(rates, left) : Full); b.Refresh(); w.Settle(); }
        string Left() => Find(w, "left value").Part?.Texts[0].Text;
        Now(LiveRatesTests.Double);
        Press(w, "rates 0");
        Assert.That((w.TipRow, Left()), Is.EqualTo((0, (string)null)));
        Now(LiveRatesTests.Double, 7200);
        string was = Left();
        Assert.That((w.TipRow, was != null, w.Counting), Is.EqualTo((0, true, true)));
        later(1);
        Assert.That(Left(), Is.Not.EqualTo(was).And.Not.Null);
        Now(LiveRatesTests.Double);
        Assert.That((w.TipRow, Left()), Is.EqualTo((0, (string)null)), "the end went");
        Now(ServerRateSet.AllOne);
        Assert.That((w.TipRow, w.Areas.Any(a => a.Popup && !a.Hidden), Find(w, "rates 0").Part), Is.EqualTo((-1, false, (PhonePart)null)));
        Now(LiveRatesTests.Double, 7200);
        Assert.That(w.TipRow, Is.EqualTo(-1), "it does not open by itself");
        Press(w, "rates 0");
        b.Probe = (_, _, _) => Task.FromResult(new ServerAnswer(false, 0, ServerKind.Korean));
        b.Refresh();
        w.Settle();
        Assert.That((w.TipRow, w.Areas.Any(a => a.Popup && !a.Hidden), done.Count), Is.EqualTo((-1, false, 0)), "the server is down");
    }

    [Test]
    public void ThePictureGoesAlthoughTheSecondTurnsWhileItIsAsked()
    {
        var end = DateTimeOffset.FromUnixTimeSeconds(LiveRatesTests.Noon + 3600);
        var b = RatedList(() => Noon.UtcDateTime);
        b.Refresh();
        int reads = 0;
        b.Now = () => (reads++ == 0 ? end.AddMilliseconds(-1) : end).UtcDateTime;
        Assert.That(b.RatesLeft(2), Is.EqualTo(1), "never 0: that would be no time to wait for, and the picture stayed");
    }

    static IEnumerable<ServerInfoAnswer> Nonsense()
    {
        foreach (int n in new[] { int.MinValue, -1, 0, ServerRateSet.Min - 1, ServerRateSet.Max + 1, int.MaxValue })
            for (int i = 0; i < 4; i++) yield return new() { Text = "Hello", Rates = new(i == 0 ? n : 200, i == 1 ? n : 200, i == 2 ? n : 200, i == 3 ? n : 200), RatesLeft = 3600 };
        yield return new() { Text = "Hello", Rates = new(200, 200, 200, ServerRateSet.MaxDrop + 1) };
        yield return new() { Text = "Hello", RatesLeft = 3600 };
    }

    [Test]
    public void RatesNoServerCanHaveGetNoPictureAndNoTip()
    {
        foreach (var said in Nonsense())
        {
            var (b, w, _, _) = Phone();
            b.ReadInfo = Each(_ => ServerInfo.Of(said, Noon));
            b.Refresh();
            w.Settle();
            Assert.That((b.InfoOf(0)?.Text, b.RatesOf(0), b.RatesRows(0).Count, b.NextEnd(), Find(w, "rates 0").Part), Is.EqualTo(("Hello", (ServerRateSet?)null, 0, (int?)null, (PhonePart)null)), $"{said.Rates}");
        }
    }

    [TestCaseSource(nameof(PhoneSizes))]
    public void TheWidestRatesAndTimesStayInsideThePhonesTip(PhoneScreen screen, double text)
    {
        foreach (int? left in new int?[] { null, int.MinValue, 0, 1, 90, ServerRateSet.MostSeconds, ServerRateSet.MostSeconds + 1, int.MaxValue })
            foreach (var rates in new ServerRateSet[] { new(10, 10, 10, 10), new(9999, 9999, 9999, 999), new(10_000, 10_000, 10_000, 1000) })
            {
                var (b, w, done, _) = Phone(screen, text);
                b.ReadInfo = Each(_ => Said(rates, left));
                b.Refresh();
                w.Settle();
                if (b.RatesPicture(3) == null) { Assert.That(left, Is.EqualTo(1), "over before it was drawn"); continue; }
                Assert.That(b.RatesLeft(3) != null, Is.EqualTo(left is 90 or ServerRateSet.MostSeconds), $"{left}");
                Press(w, "rates 3");
                var tip = w.Areas.Single(a => a.Popup && !a.Hidden);
                Assert.That(tip.Box.X >= 0 && tip.Box.Y >= 0 && tip.Box.Right <= screen.Width && tip.Box.Bottom <= screen.Height, Is.True, $"{tip.Box}");
                foreach (var t in tip.Parts.SelectMany(p => p.Texts))
                {
                    var (from, to) = Across(w.Kit, t);
                    Assert.That(from >= tip.Box.X && to <= tip.Box.Right && t.Y > tip.Box.Y && t.Y < tip.Box.Bottom, Is.True, $"'{t.Text}' of {rates} {left}");
                }
                Assert.That((b.Chosen, done.Count), Is.EqualTo((0, 0)), "the tap chose and joined nothing");
            }
    }

    [Test]
    public void TapsAndKeysOnThePictureNeverJoin()
    {
        var (b, w, done, _) = Phone();
        var (_, box) = Find(w, "rates 2");
        for (int i = 0; i < 9; i++) Press(w, box.X + box.W / 2, box.Y + box.H / 2);
        Assert.That(done, Is.Empty, "as fast as they come");
        w.CloseTip();
        w.Settle();
        b.Choose(2);
        w.Settle();
        w.Arrow(0, 1);
        w.Arrow(1, 0);
        Assert.That(w.Focus, Is.EqualTo("rates 2"));
        for (int i = 0; i < 4; i++) { w.Enter(); w.Settle(); }
        Assert.That(done, Is.Empty);
    }

    [TestCaseSource(nameof(PhoneSizes))]
    public void ThePhoneAlwaysNamesTheChosenServer(PhoneScreen screen, double text)
    {
        foreach (string says in new[] { "", "Hi", new string('w', ServerInfo.TextLength) })
            foreach (int letters in new[] { 1, 20, 40 })
            {
                var (b, w, _, _) = Phone(screen, text, 1);
                b.Close();
                var list = ServerList.Load(ListPath);
                b = new ServerBrowser(list, ListPath) { Text = b.Text, Probe = b.Probe, ReadInfo = (_, _, _, _) => Say(Full with { Text = says }) };
                Assert.That(list.Add(new string('W', letters), "192.0.2.77:6553", out string problem), Is.True, problem);
                w = new ServerPhoneWindow(b, w.Kit) { Click = () => { } };
                b.Refresh();
                b.Choose(list.Count - 1);
                w.Settle();
                var names = w.Areas.Where(a => !a.Hidden).SelectMany(a => a.Parts.Concat(a.List == null ? new List<PhonePart>() : a.List.Parts)).Select(p => p.Name).ToList();
                Assert.That(names, Does.Contain("chosen name").And.Contain("players"), $"{letters} letters, says '{says}'");
            }
    }

    [Test]
    public void WhatAServerSaidIsThereAtTheNextStartWithoutItsPlayers()
    {
        var told = new Told { Says = () => Say(Full) };
        var b = Page(told, "192.0.2.1:6553", "192.0.2.2:6553");
        Assert.That(b.HasInfo, Is.False);
        b.Refresh();
        Assert.That((b.HasInfo, b.InfoOf(0), told.Kept), Is.EqualTo((true, Full, (string)null)));
        b.Refresh();
        Assert.That(told.Kept, Is.EqualTo(Hash), "the picture the list has of it");
        b.Close();
        told.Asked = 2;

        told.Up = false;
        b = Page(told);
        var kept = Full with { Players = null, Most = null };
        Assert.That((b.HasInfo, b.InfoOf(0)), Is.EqualTo((true, kept)), "before anybody answered");
        Assert.That(ServerList.Load(ListPath).Pictures(), Is.EqualTo(new[] { Hash }));
        b.Refresh();
        Assert.That((told.Asked, b.InfoOf(0)), Is.EqualTo((2, kept)), "a server that is down is not asked, and keeps what it said");
        b.Close();

        (told.Up, told.Tells) = (true, false);
        b = Page(told);
        b.Refresh();
        Assert.That((told.Asked, b.HasInfo), Is.EqualTo((2, false)), "its owner took it back");
        b.Close();
        Assert.That(Page(told).HasInfo, Is.False);
        Assert.That(File.ReadAllText(ListPath), Does.Not.Contain("\"info\""));
    }

    [Test]
    public async Task TheSignalDoesNotWaitForTheInfo()
    {
        var gate = new TaskCompletionSource();
        async IAsyncEnumerable<ServerInfo> Slow() { await gate.Task; yield return Full; }
        var told = new Told { Says = Slow };
        var b = Page(told, "192.0.2.1:6553");
        b.Refresh();
        Assert.That((b.StateOf(0), b.Pending, b.HasInfo), Is.EqualTo((ServerState.Up, 0, false)));
        int drawn = told.Redrawn;
        gate.SetResult();
        await Task.Yield();
        Assert.That(() => b.InfoOf(0), Is.EqualTo(Full).After(2000, 10));
        Assert.That(told.Redrawn, Is.GreaterThan(drawn));
        b.NoPicture(Hash);
        Assert.That(b.InfoOf(0), Is.EqualTo(Full with { Picture = "", PictureWidth = 0, PictureHeight = 0 }));
    }

    [Test]
    public void AnInfoThatComesAfterThePageWentIsNotHeard()
    {
        var gate = new TaskCompletionSource();
        async IAsyncEnumerable<ServerInfo> Slow() { await gate.Task; yield return Full; }
        var b = Page(new Told { Says = Slow }, "192.0.2.1:6553");
        b.Refresh();
        b.Close();
        gate.SetResult();
        Assert.That(() => b.HasInfo, Is.False.After(50));
    }

    [Test]
    public async Task APageThatGoesWhileAServerIsAskedLeavesNothingBehind()
    {
        // it takes the question and never answers
        using var s = new FakeInfoServer { Info = Array.Empty<byte[]>() };
        var r = new ServerInfoReader(new ServerPictureStore(Pictures));
        using var page = new CancellationTokenSource();
        var all = new List<ServerInfo>();
        async Task Read() { await foreach (var i in r.Read("127.0.0.1", s.Port, null, page.Token)) all.Add(i); }
        var reading = Read();
        Assert.That(() => s.Asked(0), Is.EqualTo(1).After(2000, 10));
        page.Cancel();
        await reading;
        Assert.That(all, Is.Empty);
    }

    /// <summary>A server's picture is looked at, not pressed: on a phone it is no button, however small its words leave it.</summary>
    [Test]
    public void OnAPhoneThePictureIsNoButton()
    {
        var b = Page(new Told { Says = () => Say(Full) }, "192.0.2.1:6553");
        b.Refresh();
        b.Choose(0);
        var w = new ServerPhoneWindow(b, new PhoneKit(new PhoneMetrics(PhonePartsTests.Phone, ServerPhoneWindow.Width), new PhonePartsTests.Letters())) { Click = () => { } };
        w.Settle();
        var picture = w.Areas.SelectMany(a => a.Parts).Single(x => x.Name == "picture");
        Assert.That((picture.Kind, picture.Tap == null, picture.Press == null), Is.EqualTo((PhoneKind.Picture, true, true)));
    }

    // ---- the file

    [Test]
    public void TheInfoBelongsToTheAddress()
    {
        var told = new Told { Says = () => Say(Full) };
        var b = Page(told, "192.0.2.1:6553");
        b.Refresh();
        b.Close();
        var list = ServerList.Load(ListPath);
        Assert.That(list.Add("again", "192.0.2.1:6553", out _) && list.Entries[1].Info?.Text == "Hello", Is.True, "another entry with the address");
        Assert.That(list.Edit(0, "new name", "192.0.2.1:6553", out _) && list.Entries[0].Info?.Text == "Hello", Is.True);
        Assert.That(list.Edit(0, "new name", "192.0.2.9:6553", out _) && list.Entries[0].Info == null, Is.True, "another server");
    }

    [Test]
    public void AnInfoThisVersionCannotReadStaysInTheFileAndABadOneShowsNothing()
    {
        void Write(string info) => File.WriteAllText(ListPath, "{\"servers\":[{\"name\":\"S\",\"address\":\"192.0.2.1:6553\",\"info\":" + info + "}]}");
        Write("[1,2]");
        var list = ServerList.Load(ListPath);
        Assert.That((list.Count, list.Entries[0].Info), Is.EqualTo((1, (ServerInfo)null)));
        Assert.That(list.Add("T", "192.0.2.2:6553", out _) && list.Save(ListPath, out _), Is.True);
        Assert.That(File.ReadAllText(ListPath).Replace(" ", "").Replace("\n", "").Replace("\r", ""), Does.Contain("\"info\":[1,2]"));
        // a file can be edited by hand, or by another program: it is held to the same limits
        Write("{\"text\":\"a\\nb\",\"discord\":\"http://discord.gg/x\",\"website\":\"file:///x\",\"picture\":\"../../x\",\"picture_width\":1,\"picture_height\":1}");
        Assert.That(ServerList.Load(ListPath).Entries[0].Info, Is.Null);
        Write($"{{\"text\":\"ok\",\"picture\":\"{Hash}\",\"picture_width\":1025,\"picture_height\":1}}");
        Assert.That(ServerList.Load(ListPath).Entries[0].Info, Is.EqualTo(new ServerInfo { Text = "ok" }));
    }
}
