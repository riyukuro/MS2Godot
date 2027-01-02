using System.Globalization;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The window of the question before a web address, and the window of the sites that open without one.</summary>
public class WebQuestionViewTests
{
    static PhoneKit Kit(double k = 1, double text = 1) =>
        new(new PhoneMetrics(new PhoneScreen(1 << 20, (int)(1440 * k), 96), 1700, text), new PhonePartsTests.Letters());

    sealed class Opened
    {
        public readonly List<string> Urls = new();
        public readonly WebQuestions Q = new();
        public WebQuestionView View;
        public int Closed;

        public Opened(string url, WebReason reason = WebReason.Server, double k = 1, double text = 1)
        {
            Q.Show = a =>
            {
                View = new WebQuestionView(a) { Closed = () => { Closed++; View.Leaving(); } };
                View.Lay(Kit(k, text));
                return true;
            };
            Q.May(url, reason, Urls.Add);
        }

        /// <summary>Time passes in frames of a screen.</summary>
        public void Wait(double seconds = WebQuestionView.WaitSeconds + 0.05)
        {
            for (double t = 0; t < seconds; t += 1 / 60.0) if (View.Ticks) View.Tick(1 / 60.0);
            if (View.Stale) View.Lay(Kit());
        }
    }

    static void Tap(SmallWindow v, string name)
    {
        var p = v.Find(name);
        Assert.That(p, Is.Not.Null, name);
        v.Press(p);
        if (v.Stale) v.Lay(Kit());
    }

    static string Drawn(SmallWindow v, string name) =>
        string.Concat(v.List.Parts.Where(p => p.Name.StartsWith(name + " ")).OrderBy(p => int.Parse(p.Name[(name.Length + 1)..], CultureInfo.InvariantCulture)).SelectMany(p => p.Texts).Select(t => t.Text));

    [Test]
    public void OpenGivesTheAddressOnceAndTheWindowIsGoneBefore()
    {
        var o = new Opened("https://guide.example/a");
        o.Wait();
        Tap(o.View, "yes");
        Assert.That((string.Join(",", o.Urls), o.Closed), Is.EqualTo(("https://guide.example/a", 1)));
    }

    /// <summary>A click that was on its way to the game when the window came up opens nothing.</summary>
    [Test]
    public void OpenTakesNoPressInTheFirstMoment()
    {
        var o = new Opened("https://guide.example/a");
        Tap(o.View, "yes");
        Assert.That((o.Urls.Count, o.Closed), Is.EqualTo((0, 0)));
        Assert.That(o.View.Default?.Name, Is.EqualTo("no"), "Enter and the pad's A alone are a no");
        Assert.That(o.View.Ticks);
        o.Wait();
        Assert.That(o.View.Ticks, Is.False);
        Tap(o.View, "yes");
        Assert.That(o.Urls, Has.Count.EqualTo(1));
    }

    /// <summary>A frame that took seconds (a field that loads) is no time in which the window could be seen.</summary>
    [Test]
    public void OneLongFrameIsNotTheWait()
    {
        var o = new Opened("https://guide.example/a");
        o.View.Tick(5);
        o.View.Lay(Kit());
        Tap(o.View, "yes");
        Assert.That(o.Urls, Is.Empty);
        o.Wait();
        Tap(o.View, "yes");
        Assert.That(o.Urls, Has.Count.EqualTo(1));
    }

    /// <summary>Keys and pad: nothing moves during the wait, and "Open" takes a press only after the frame has stood on it as long
    /// again. Somebody who walks to the left and jumps opens nothing.</summary>
    [Test]
    public void TheKeysReachOpenOnlyOnPurpose()
    {
        var o = new Opened("https://guide.example/a");
        Assert.That((o.View.Listens, o.View.HeldKeys), Is.EqualTo((false, false)));
        o.Wait();
        Assert.That(o.View.Listens);
        o.View.MoveFocus(-1, 0);
        Assert.That(o.View.Focus.Name, Is.EqualTo("no"));
        o.View.MoveFocus(-1, 0);
        Assert.That((o.View.Focus.Name, o.View.Ticks), Is.EqualTo(("yes", true)));
        o.View.Press(o.View.Focus);
        Assert.That((o.Urls.Count, o.Closed), Is.EqualTo((0, 0)), "at once after the move");
        o.Wait();
        o.View.Press(o.View.Focus);
        Assert.That(o.Urls, Has.Count.EqualTo(1));
    }

    /// <summary>The button that stands out is the one Enter and the pad's A press.</summary>
    [Test]
    public void TheNoStandsOutAndOpenIsPlain()
    {
        var o = new Opened("https://guide.example/a");
        o.Wait();
        Assert.That((o.View.Find("no").Look, o.View.Find("yes").Look), Is.EqualTo((PhoneLook.Yellow, PhoneLook.Grey)));
        Assert.That(o.View.Default?.Name, Is.EqualTo("no"));
    }

    [Test]
    public void EveryOtherWayOutIsANo([Values("no", "close", "back", "leaving")] string way)
    {
        var o = new Opened("https://guide.example/a");
        o.Wait();
        if (way == "back") o.View.Back();
        else if (way == "leaving") o.View.Leaving();
        else Tap(o.View, way);
        Assert.That((o.Urls.Count, o.Q.Open), Is.EqualTo((0, (WebAsk)null)));
    }

    [Test]
    public void AlwaysIsOfferedOnlyWhereItCounts()
    {
        Assert.That(new Opened("http://guide.example/a").View.Find("always"), Is.Null);
        Assert.That(new Opened("https://guide.example/a", WebReason.ChatLink).View.Find("always"), Is.Null);
        var o = new Opened("https://guide.example/a");
        o.Wait();
        Tap(o.View, "always");
        Tap(o.View, "yes");
        Assert.That(o.Q.Sites.Has("", "guide.example:443"));
    }

    /// <summary>The press that was on its way when the window came up does not tick "always" either.</summary>
    [Test]
    public void AlwaysIsNotTickedByTheSamePress()
    {
        var o = new Opened("https://guide.example/a");
        Tap(o.View, "always");
        o.Wait();
        Tap(o.View, "yes");
        Assert.That((o.Urls.Count, o.Q.Sites.Has("", "guide.example:443")), Is.EqualTo((1, false)));
    }

    static IEnumerable<string> Odd()
    {
        yield return "https://guide.example/a";
        yield return "http://www.google.com@xn--pple-43d.example:8080/<b>x</b>&lt;";
        yield return "https://" + string.Concat(Enumerable.Repeat(new string('w', 60) + ".", 4)) + "example/";
        string start = "https://guide.example/";
        yield return start + new string('W', 300);
        yield return start + new string('W', WebAddress.MaxLength - start.Length);
    }

    /// <summary>All of the address is drawn, as letters, in the window; what does not fit scrolls and says so.</summary>
    [Test]
    public void TheWholeAddressIsDrawnAndStaysInside([ValueSource(nameof(Odd))] string url, [Values(0.25, 0.375, 0.5, 1)] double k, [Values(1, 1.5)] double text)
    {
        var o = new Opened(url, k: k, text: text);
        var v = o.View;
        var a = o.Q.Open.Address;
        Assert.That(Drawn(v, "address"), Is.EqualTo(a.Target));
        Assert.That(Drawn(v, "site"), Is.EqualTo(a.Site));
        var ink = new PhonePartsTests.Letters();
        foreach (var t in v.List.Parts.SelectMany(p => p.Texts)) Assert.That(ink.Ink(t.Text, t.Size).Right, Is.LessThanOrEqualTo(v.List.View.W + 1), t.Text);
        var words = v.Find("words").Box;
        Assert.That(words.Has(v.List.View));
        bool scrolls = v.List.Content > v.List.View.H;
        Assert.That(v.Parts.Any(p => p.Name.StartsWith("long ")), Is.EqualTo(scrolls));
        foreach (var p in v.Parts.Where(p => p.Row == "buttons")) Assert.That((p.Box.Y > words.Bottom, p.Box.Bottom < v.Box.H), Is.EqualTo((true, true)), p.Name);
        var last = v.List.Parts.Last();
        Assert.That(last.Box.Bottom, Is.LessThanOrEqualTo(v.List.Content), "the last line can be scrolled to");
    }

    // ---- the remembered sites

    static WebSites Sites(int n)
    {
        var s = new WebSites();
        for (int i = 0; i < n; i++) s.Add("home.example:6000", $"site{i}.example:443");
        s.Add("second.example:6000", "site0.example:443");
        return s;
    }

    static WebSitesView Lay(WebSites s, double k = 1, double text = 1) { var v = new WebSitesView(s); v.Lay(Kit(k, text)); return v; }

    [Test]
    public void AChosenSiteIsForgottenForAllServersAndTheOthersStay()
    {
        var s = Sites(3);
        var v = Lay(s);
        Assert.That(v.Parts.Count(p => p.Name.StartsWith("site ")), Is.EqualTo(3), "a site of two servers is one line");
        Assert.That(v.Parts.SelectMany(p => p.Texts).Any(t => t.Text.Contains("6000")), Is.False, "no server's address");
        Tap(v, "remove");
        Assert.That((v.Note, s.Count), Is.EqualTo((WebSitesView.NoChoice, 4)));
        Tap(v, "site 0");
        Tap(v, "remove");
        Assert.That(s.All.Select(e => e.Site), Is.EqualTo(new[] { "site1.example:443", "site2.example:443" }));
    }

    [Test]
    public void ForgetAllAsksFirstAndBackIsANo()
    {
        var s = Sites(12);
        var v = Lay(s);
        Assert.That(v.Pages, Is.EqualTo(3));
        Tap(v, "next");
        Tap(v, "next");
        Assert.That(v.Parts.Count(p => p.Name.StartsWith("site ")), Is.EqualTo(2));
        Tap(v, "all");
        v.Back();
        v.Lay(Kit());
        Assert.That((s.Count, v.Find("yes")), Is.EqualTo((13, (PhonePart)null)));
        Tap(v, "all");
        Tap(v, "yes");
        Assert.That((s.Count, v.Find("empty") != null), Is.EqualTo((0, true)));
    }

    [Test]
    public void TheListStaysInsideTheFrame([Values(0, 1, 5, 12)] int n, [Values(0.25, 0.5, 1)] double k, [Values(1, 1.5)] double text)
    {
        var v = Lay(n == 0 ? new WebSites() : Sites(n), k, text);
        var m = Kit(k, text).M;
        int side = m.S(8) + m.Gap;
        foreach (var p in v.Parts.Where(p => p.Name != "window"))
            Assert.That((p.Box.X >= side, p.Box.Right <= v.Box.W - side, p.Box.Bottom <= v.Box.H - side + 3), Is.EqualTo((true, true, true)), p.Name);
    }
}
