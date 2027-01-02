using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>"May this address open?": what an address reads as, when it is asked about, and what a yes and a no do.</summary>
public class WebQuestionTests
{
    sealed class Table
    {
        public readonly WebQuestions Q = new();
        public readonly List<string> Opened = new(), Log = new();
        public readonly List<WebAsk> Asked = new();
        public long Now = 1000;
        public string Server = "play.example:6000";
        public int Refused;
        public string[] Kept = [];

        public Table()
        {
            Q.Clock = () => Now;
            Q.Server = () => Server;
            Q.Show = a => { Asked.Add(a); return true; };
            Q.Log = Log.Add;
            Q.Sites.Load = () => Kept;
            Q.Sites.Save = s => Kept = s;
        }

        public void May(string url, WebReason reason = WebReason.Server) => Q.May(url, reason, Opened.Add, () => Refused++);
        public void Say(bool yes, bool always = false) => Q.Open.Answer(yes, always);
    }

    const string Page = "https://guide.example/a";

    [Test]
    public void NothingOpensBeforeTheYesAndThenOnce([Values] WebReason reason)
    {
        var t = new Table();
        t.May(Page, reason);
        Assert.That((t.Opened.Count, t.Asked.Count, t.Asked[0].Reason), Is.EqualTo((0, 1, reason)));
        var ask = t.Q.Open;
        ask.Answer(true, false);
        ask.Answer(true, false);
        ask.Answer(false, false);
        Assert.That(t.Opened, Is.EqualTo(new[] { Page }));
        Assert.That((t.Refused, t.Q.Open), Is.EqualTo((0, (WebAsk)null)));
    }

    [Test]
    public void AnAddressThatComesWhileOneIsOpenIsDroppedAndNotQueued()
    {
        var t = new Table();
        t.May(Page);
        for (int i = 0; i < 50; i++) t.May("https://other.example/" + i, i % 2 == 0 ? WebReason.Server : WebReason.Press);
        Assert.That((t.Asked.Count, t.Refused, t.Log.Count), Is.EqualTo((1, 50, 1)), "one question, one log line");
        t.Say(true);
        Assert.That(t.Opened, Is.EqualTo(new[] { Page }));
        Assert.That(t.Asked, Has.Count.EqualTo(1), "nothing waited");
    }

    [Test]
    public void ANoDropsTheServersAddressesForAMinuteAndThenForFive()
    {
        var t = new Table();
        t.May(Page);
        t.Say(false);
        t.Now += WebQuestions.FirstPauseMs - 1;
        for (int i = 0; i < 20; i++) t.May("https://other.example/" + i, i % 2 == 0 ? WebReason.Server : WebReason.Player);
        Assert.That((t.Asked.Count, t.Log.Count), Is.EqualTo((1, 1)), "one log line for the pause");
        t.Now++;
        t.May(Page);
        Assert.That(t.Asked, Has.Count.EqualTo(2));
        t.Say(false);
        t.Now += WebQuestions.LongPauseMs - 1;
        t.May(Page);
        Assert.That(t.Asked, Has.Count.EqualTo(2));
        t.Now++;
        t.May(Page);
        Assert.That(t.Asked, Has.Count.EqualTo(3));
        t.Say(true);
        // a yes begins the count anew
        t.May(Page);
        t.Say(false);
        t.Now += WebQuestions.FirstPauseMs;
        t.May(Page);
        Assert.That(t.Asked, Has.Count.EqualTo(5));
        Assert.That(string.Concat(t.Log), Does.Not.Contain("example"), "the server's text is not in the log");
    }

    [Test]
    public void ThePauseIsThatServersAlone()
    {
        var t = new Table();
        t.May(Page);
        t.Say(false);
        t.Server = "second.example:6000";
        t.May(Page);
        Assert.That(t.Asked, Has.Count.EqualTo(2));
    }

    /// <summary>A button of ours never looks dead, and its answers change nothing for the server.</summary>
    [Test]
    public void APressIsAskedAlsoInThePauseAndDoesNotEndIt([Values(WebReason.Press, WebReason.ServerPage, WebReason.ChatLink)] WebReason press, [Values] bool yes)
    {
        var t = new Table();
        t.May(Page);
        t.Say(false);
        t.May(Page, press);
        Assert.That(t.Asked, Has.Count.EqualTo(2));
        t.Say(yes);
        t.May(Page, press);
        Assert.That(t.Asked, Has.Count.EqualTo(3), "a no to a press starts no pause for presses");
        t.Say(yes);
        t.May(Page);
        Assert.That(t.Asked, Has.Count.EqualTo(3), "the server's pause goes on");
        t.Now += WebQuestions.FirstPauseMs;
        t.May(Page);
        Assert.That(t.Asked, Has.Count.EqualTo(4), "and has not become longer");
    }

    [Test]
    public void ARememberedSiteOpensUnaskedOnceInHalfAMinute()
    {
        var t = new Table();
        t.May(Page);
        Assert.That(t.Q.Open.CanRemember);
        t.Say(true, always: true);
        t.Now += WebQuestions.RememberedEveryMs;
        t.May("https://guide.example/b");
        Assert.That((t.Opened.Count, t.Asked.Count), Is.EqualTo((2, 1)));
        t.May("https://guide.example/c");
        Assert.That((t.Opened.Count, t.Asked.Count), Is.EqualTo((2, 2)), "the next one asks");
        t.Say(false);
        t.Now += WebQuestions.RememberedEveryMs;
        t.May("https://guide.example/d");
        Assert.That(t.Opened, Has.Count.EqualTo(2), "a no goes before the list");
        t.Now += WebQuestions.FirstPauseMs;
        t.May("https://guide.example/d");
        Assert.That(t.Opened, Has.Count.EqualTo(3));
        t.Q.Sites.Clear();
        t.Now += WebQuestions.RememberedEveryMs;
        t.May("https://guide.example/d");
        Assert.That(t.Opened, Has.Count.EqualTo(3), "a forgotten site asks");
    }

    [TestCase("https://guide.example:444/a")]
    [TestCase("https://www.guide.example/a")]
    [TestCase("https://guide.example.evil.example/a")]
    [TestCase("http://guide.example/a")]
    [TestCase("http://guide.example:443/a")]
    [TestCase("https://guide.example@evil.example/a")]
    [TestCase("https://name@guide.example/a")]
    public void ARememberedSiteIsThatHostAndPortAndEncrypted(string other)
    {
        var t = new Table { Kept = ["play.example:6000 guide.example:443"] };
        t.May(Page);
        Assert.That(t.Opened, Has.Count.EqualTo(1));
        t.Now += WebQuestions.RememberedEveryMs;
        t.May(other);
        Assert.That((t.Opened.Count, t.Asked.Count), Is.EqualTo((1, 1)));
    }

    [Test]
    public void ARememberedSiteIsOneServersAndNotForOtherPlayersLinks()
    {
        var t = new Table { Kept = ["play.example:6000 guide.example:443"] };
        t.May(Page, WebReason.Player);
        t.Say(true, always: true);
        t.May(Page, WebReason.ChatLink);
        t.Say(true, always: true);
        Assert.That((t.Asked.Count, t.Asked.Any(a => a.CanRemember)), Is.EqualTo((2, false)));
        t.Server = "play.example:6001";
        t.May(Page);
        Assert.That(t.Asked, Has.Count.EqualTo(3));
        Assert.That(t.Kept, Has.Length.EqualTo(1));
    }

    [TestCase("http://guide.example/")]
    [TestCase("https://name@guide.example/")]
    public void APlainOrDisguisedAddressIsNeverRemembered(string url)
    {
        var t = new Table();
        t.May(url);
        Assert.That(t.Q.Open.CanRemember, Is.False);
        t.Say(true, always: true);
        Assert.That((t.Kept.Length, t.Opened.Count), Is.EqualTo((0, 1)));
    }

    [Test]
    public void WhatCannotBeShownDoesNotOpen()
    {
        var t = new Table();
        t.Q.Show = _ => false;
        t.May(Page);
        Assert.That((t.Opened.Count, t.Refused, t.Q.Open), Is.EqualTo((0, 1, (WebAsk)null)));
        t.Q.Show = _ => throw new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => t.May(Page));
        t.Q.Show = a => { t.Asked.Add(a); return true; };
        t.May(Page);
        Assert.That(t.Asked, Has.Count.EqualTo(1), "the failed one does not stand in the way");
        t.Say(true);
        t.May("file:///etc/passwd");
        t.May(null);
        Assert.That((t.Opened.Count, t.Refused), Is.EqualTo((1, 3)));
    }

    // ---- the list

    [Test]
    public void TheListKeepsWholeEntriesAndDropsTheOldest()
    {
        var t = new Table { Kept = ["", "x", "a ", "a b c", "a b:1", "a b:1", null] };
        Assert.That(t.Q.Sites.All, Is.EqualTo(new[] { ("a", "b:1") }));
        for (int i = 0; i < WebSites.Max; i++) t.Q.Sites.Add("My Server", $"h{i}:443");
        Assert.That((t.Q.Sites.Count, t.Kept.Length, t.Q.Sites.Has("a", "b:1")), Is.EqualTo((WebSites.Max, WebSites.Max, false)));
        Assert.That(t.Kept[0], Is.EqualTo("myserver h0:443"), "a gap in the server's name is none before the site");
        t.Q.Sites.Remove("My Server", "h0:443");
        Assert.That(t.Kept, Has.Length.EqualTo(WebSites.Max - 1));
    }

    // ---- who asks

    [Test]
    public void OnlyAPressInOurWindowIsOneAndAMovieEndsIt()
    {
        Assert.That(OwnPress.Reason, Is.EqualTo(WebReason.Server));
        using (OwnPress.Begin())
        {
            Assert.That(OwnPress.Reason, Is.EqualTo(WebReason.Press));
            using (OwnPress.Suspend()) Assert.That(OwnPress.Now, Is.False);
            Assert.That(OwnPress.Now);
            bool elsewhere = true;
            var other = new Thread(() => elsewhere = OwnPress.Now);
            other.Start();
            other.Join();
            Assert.That(elsewhere, Is.False);
        }
        Assert.That(OwnPress.Now, Is.False);
    }

    [Test]
    public void TheClientsOwnPagesAreAddressesOfThePublisher()
    {
        foreach (var p in new[] { OwnPage.Certify, OwnPage.Identification, OwnPage.Founders })
            Assert.That(WebAddress.Read(p.Url).Host, Is.EqualTo("maplestory2.nexon.com").Or.EqualTo("maplestory2.nexon.net"));
        Assert.That(typeof(OwnPage).GetConstructors(), Is.Empty);
    }

    // ---- the address

    static readonly string Cyrillic = "https://\u0430pple.example/";

    static IEnumerable<TestCaseData> Addresses()
    {
        yield return new("https://guide.example/a?b=1#c", "https://guide.example/a?b=1#c", "guide.example", "");
        yield return new("  HTTPS://Guide.Example  ", "https://guide.example/", "guide.example", "");
        yield return new("http://guide.example:80/", "http://guide.example/", "guide.example", "plain");
        yield return new("https://guide.example:8443/", "https://guide.example:8443/", "guide.example:8443", "port");
        yield return new("https://www.google.com@evil.example/", "https://www.google.com@evil.example/", "evil.example", "user");
        yield return new("https://www.google.com%2F@evil.example/", "https://www.google.com%2F@evil.example/", "evil.example", "user");
        yield return new("http://192.168.0.1/admin", "http://192.168.0.1/admin", "192.168.0.1", "plain own");
        yield return new("http://localhost:8080/", "http://localhost:8080/", "localhost:8080", "plain own port");
        yield return new("http://0x7f.1/", "http://127.0.0.1/", "127.0.0.1", "plain own");
        yield return new("http://2130706433/", "http://127.0.0.1/", "127.0.0.1", "plain own");
        yield return new("https://[2001:db8::1]:444/", "https://[2001:db8::1]:444/", "[2001:db8::1]:444", "port");
        yield return new("https://xn--pple-43d.example/", "https://xn--pple-43d.example/", "xn--pple-43d.example", "alphabet");
        yield return new(Cyrillic, "https://xn--pple-43d.example/", "xn--pple-43d.example", "alphabet");
        yield return new("https://guide.example/%2e%2e/%252e%zz%PATH%", "https://guide.example/%252e%25zz%25PATH%25", "guide.example", "");
        yield return new("https://guide.example:443@evil.example/", "https://guide.example:443@evil.example/", "evil.example", "user");
        yield return new("https://guide.example/?a=https://evil.example#@evil.example", "https://guide.example/?a=https://evil.example#@evil.example", "guide.example", "");
        yield return new("https://guide.example/a b<i>", "https://guide.example/a%20b%3Ci%3E", "guide.example", "");
    }

    [TestCaseSource(nameof(Addresses))]
    public void TheQuestionShowsWhatTheBrowserGets(string url, string target, string site, string special)
    {
        var a = WebAddress.Read(url);
        Assert.That((a.Target, a.Site), Is.EqualTo((target, site)));
        string said = string.Join(" ", new[] { a.Https ? null : "plain", a.OwnNetwork ? "own" : null, a.OddPort ? "port" : null, a.HasUser ? "user" : null, a.OtherAlphabet ? "alphabet" : null }.Where(s => s != null));
        Assert.That(said, Is.EqualTo(special));
        Assert.That(WebAddress.Read(a.Target), Is.EqualTo(a), "read again it is the same");
        Assert.That(WebQuestionBox.Notes(a).Count(), Is.EqualTo(special.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length));
    }

    [TestCase("")]
    [TestCase("guide.example")]
    [TestCase("file:///etc/passwd")]
    [TestCase("javascript:alert(1)")]
    [TestCase("steam://run/1")]
    [TestCase("ms-settings:")]
    [TestCase("ftp://guide.example/")]
    [TestCase("http://")]
    [TestCase("https:///a")]
    [TestCase("\\\\host\\share")]
    [TestCase("https://guide.example:99999/")]
    [TestCase("https://guide.example./")]
    [TestCase("https://guide.example%2eevil.example/")]
    [TestCase("https://guide.example%00.evil.example/")]
    [TestCase("https://guide.example;evil.example/")]
    [TestCase("http://1.2.3.4.5/")]
    [TestCase("http://[fe80::1%25eth0]/")]
    [TestCase("--help")]
    [TestCase("//\u202E")]
    public void WhatIsNoWebAddressDoesNotOpen(string url) => Assert.That(WebAddress.Read(url), Is.Null);

    /// <summary>.NET's own reader throws on "//" and a direction mark on Linux: an address of a server must not end a packet half way.</summary>
    [TestCase("//\u202E")]
    [TestCase("\n//\u202E")]
    public void AnAddressThatBreaksTheReaderIsNone(string url)
    {
        Assert.That(WebPage.Target(url), Is.Null);
        Assert.That(WebHostPages.WebScheme(url), Is.False);
        Assert.That(Ms2.Ui.Shop.BannerImages.IsAllowedUrl(url), Is.False);
        Assert.That(Ms2.Net.ServerDataPlace.Of(url, "play.example", System.Net.IPAddress.Parse("192.0.2.1")), Is.Null);
    }

    /// <summary>Nobody reads two sites in one address: either it does not open, or the site shown is the one of the finished form, which has
    /// no backslash, no space and nothing outside ASCII.</summary>
    [TestCase("https://evil.example\\@good.example/")]
    [TestCase("https://evil.example\\.good.example/")]
    [TestCase("https://good.example#@evil.example/")]
    [TestCase("https://good.example?@evil.example/")]
    [TestCase("https://good.example\t.evil.example/")]
    [TestCase("https://good.example\n/")]
    [TestCase("https://a@b@evil.example/")]
    [TestCase("https://good.example\u3002evil.example/")]
    [TestCase("https://good.example\u2044evil.example/")]
    [TestCase("https://good.example/\u202Egnp.exe")]
    public void AnAddressWithTwoReadingsIsShownInOne(string url)
    {
        if (WebAddress.Read(url) is not { } a) return;
        Assert.That(a.Target, Does.Match("^[!-~]+$").And.Not.Contain("\\"));
        string after = a.Target[(a.Target.IndexOf("//") + 2)..];
        string authority = after[..after.IndexOfAny(['/', '?', '#'])];
        Assert.That(authority[(authority.LastIndexOf('@') + 1)..], Is.EqualTo(a.Site));
        Assert.That(authority.Count(c => c == '@'), Is.EqualTo(a.HasUser ? 1 : 0));
    }

    [Test]
    public void ALongerAddressThanTheLimitDoesNotOpen()
    {
        string start = "https://guide.example/";
        Assert.That(WebAddress.Read(start + new string('a', WebAddress.MaxLength - start.Length)).Target, Has.Length.EqualTo(WebAddress.MaxLength));
        Assert.That(WebAddress.Read(start + new string('a', WebAddress.MaxLength - start.Length + 1)), Is.Null);
        Assert.That(WebAddress.Read(start + new string('\u00e9', 1000)), Is.Null, "it is the finished form that counts");
    }
}
