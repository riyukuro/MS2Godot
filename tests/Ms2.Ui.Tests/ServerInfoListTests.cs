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
        b.OpenWeb = url => questions.May(url, WebReason.Press, told.Opened.Add);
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
        Assert.That(b.RatesLine(0), Is.Empty);
        b.Refresh();
        string list = RatesWords.List(LiveRatesTests.Double, b.Text);
        Assert.That(b.RatesLine(0), Is.EqualTo(list));
        info = info with { RatesEnd = LiveRatesTests.Noon + 3600 };
        b.Refresh();
        Assert.That(b.RatesLine(0), Is.EqualTo(list + " - until 13:30"));
        b.Streaming = () => true;
        Assert.That(b.RatesLine(0), Is.Empty, "nothing of a server's while streaming");
        b.Streaming = () => false;
        now += TimeSpan.FromHours(1);
        Assert.That(b.RatesLine(0), Is.Empty, "the event is over");
        b.Close();
        told.Up = false;
        b = Page(told);
        Assert.That((b.RatesLine(0), b.InfoOf(0)), Is.EqualTo(("", Full with { Players = null, Most = null })), "the list does not keep them");
        b.Close();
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

    /// <summary>On a phone the button that stands out before a web page is the no; elsewhere it stays the yes.</summary>
    [Test]
    public void OnAPhoneTheYesToAWebPageDoesNotStandOut()
    {
        var b = Page(new Told { Says = () => Say(Full) }, "192.0.2.1:6553");
        var questions = new WebQuestions { Show = b.AskWeb };
        b.OpenWeb = url => questions.May(url, WebReason.Press, static _ => { });
        b.Refresh();
        b.Choose(0);
        (PhoneLook No, PhoneLook Yes) Looks()
        {
            var w = new ServerPhoneWindow(b, new PhoneKit(new PhoneMetrics(PhonePartsTests.Phone, ServerPhoneWindow.Width), new PhonePartsTests.Letters())) { Click = () => { } };
            w.Settle();
            var parts = w.Areas.Append(w.Popup).Where(static a => a != null).SelectMany(static a => a.Parts).ToList();
            return (parts.First(static x => x.Name == "no").Look, parts.First(static x => x.Name == "yes").Look);
        }
        b.AskDiscord();
        Assert.That(Looks(), Is.EqualTo((PhoneLook.Yellow, PhoneLook.Grey)));
        b.No();
        b.AskQuit();
        Assert.That(Looks(), Is.EqualTo((PhoneLook.Grey, PhoneLook.Yellow)));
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
