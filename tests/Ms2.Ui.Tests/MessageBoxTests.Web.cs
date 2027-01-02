using System.Text.RegularExpressions;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The question before a web address opens, and what a guarded box does for it.</summary>
public partial class MessageBoxTests
{
    const string Page = "https://guide.example/a", PageKey = "guide.example:443";

    sealed class Web
    {
        public readonly Shown S;
        public readonly List<string> Urls = new();
        public readonly WebQuestions Q = new();
        public MessageBoxData Box;
        public int Refused;

        public Web(Shown s, string url = Page, WebReason reason = WebReason.Server, int percent = 100)
        {
            S = s;
            Q.Show = ask =>
            {
                Box = WebQuestionBox.Make(ask, percent);
                MessageBoxQueue.Show(Box);
                return MessageBoxQueue.Current() == Box;
            };
            Q.May(url, reason, Urls.Add, () => Refused++);
        }

        /// <summary>Time passes in frames of a screen with the box in them.</summary>
        public void Wait(double seconds = WebQuestionBox.WaitSeconds + 0.05)
        {
            for (int i = (int)Math.Ceiling(seconds * 60); i >= 0; i--) { S.Boxes.GuardFrame(1 / 60.0, true); S.Run(1 / 60.0); }
        }
    }

    [Test, GameData]
    public void OpenGivesTheAddressOnceAndTheBoxIsGoneBefore([Values] bool phone)
    {
        var w = new Web(Drawn(phone ? Pixel : null));
        Assert.That(w.S.Boxes.DrawnNative);
        w.Wait();
        bool idle = false;
        w.Box.Ended += () => idle = MessageBoxQueue.Current() != w.Box;
        w.S.Click(BoxItem.Button, 0);
        Assert.That((string.Join(",", w.Urls), idle, MessageBoxQueue.Current()), Is.EqualTo((Page, true, (MessageBoxData)null)));
        w.S.Run(0.6);
        Assert.That((w.Urls.Count, w.Q.Open, w.Refused), Is.EqualTo((1, (WebAsk)null, 0)));
    }

    /// <summary>A click that was on its way to the game when the box came up opens nothing, ticks nothing and answers nothing.</summary>
    [Test, GameData]
    public void AWebQuestionTakesNoPressInTheFirstMoment([Values] bool phone)
    {
        var w = new Web(Drawn(phone ? Pixel : null));
        w.Wait(0.5);
        Assert.That(w.Box.Waiting);
        foreach (int button in new[] { 0, 1 }) w.S.Click(BoxItem.Button, button);
        w.S.Click(BoxItem.Check);
        Assert.That((w.Urls.Count, MessageBoxQueue.Current(), w.Box.Check0Selected), Is.EqualTo((0, w.Box, false)));
        w.Wait(0.3);
        Assert.That(w.Box.Waiting, Is.False);
        w.S.Click(BoxItem.Button, 0);
        Assert.That(w.Urls, Has.Count.EqualTo(1));
    }

    /// <summary>A press that began during the wait counts for nothing when it ends after it.</summary>
    [Test, GameData]
    public void APressBegunInTheWaitDoesNotAnswerAfterIt()
    {
        var w = new Web(Drawn());
        w.Wait(0.5);
        var (x, y) = w.S.Middle(BoxItem.Button, 0);
        w.S.Down(x, y);
        w.Wait(0.4);
        w.S.Up(x, y);
        Assert.That((w.Urls.Count, w.Box.Waiting, MessageBoxQueue.Current()), Is.EqualTo((0, false, w.Box)));
        w.S.Click(x, y);
        Assert.That(w.Urls, Has.Count.EqualTo(1));
    }

    /// <summary>A frame that took seconds (a field that loads) is no time in which the box could be seen, nor is one without it.</summary>
    [Test, GameData]
    public void OneLongFrameIsNotTheWait()
    {
        var w = new Web(Drawn());
        w.S.Boxes.GuardFrame(5, true);
        Assert.That(w.Box.GuardLeft, Is.EqualTo(WebQuestionBox.WaitSeconds), "the first frame only brings the box");
        w.S.Boxes.GuardFrame(5, true);
        for (int i = 0; i < 100; i++) w.S.Boxes.GuardFrame(0.1, false);
        Assert.That(w.Box.GuardLeft, Is.EqualTo(WebQuestionBox.WaitSeconds - MessageBoxController.LongestGuardFrame).Within(1e-9));
        w.S.Run(0.6);
        w.S.Click(BoxItem.Button, 0);
        Assert.That(w.Urls, Is.Empty);
        w.Wait();
        w.S.Click(BoxItem.Button, 0);
        Assert.That(w.Urls, Has.Count.EqualTo(1));
    }

    /// <summary>The pad begins on the no, and "Open" takes its press only after the mark has stood on it as long again.</summary>
    [Test, GameData]
    public void ThePadReachesOpenOnlyOnPurpose()
    {
        var w = new Web(Drawn());
        w.Wait();
        var f = PadOn(w.S);
        Assert.That(((BoxSpot)f.At.Kind, f.At.Index), Is.EqualTo((BoxSpot.Button, 1)));
        f.Move(-1, 0);
        Assert.That(((BoxSpot)f.At.Kind, f.At.Index), Is.EqualTo((BoxSpot.Button, 0)));
        f.Act(PadAct.Confirm);
        Assert.That((w.Urls.Count, MessageBoxQueue.Current()), Is.EqualTo((0, w.Box)), "at once after the move");
        w.Wait();
        f.Act(PadAct.Confirm);
        Assert.That(w.Urls, Has.Count.EqualTo(1));
    }

    [Test, GameData]
    public void ThePadsFirstPressIsANo()
    {
        var w = new Web(Drawn());
        w.Wait();
        PadOn(w.S).Act(PadAct.Confirm);
        Assert.That((w.Urls.Count, w.Refused, MessageBoxQueue.Current()), Is.EqualTo((0, 1, (MessageBoxData)null)));
    }

    [Test, GameData]
    public void EveryOtherWayOutOfAWebQuestionIsANo([Values("no", "enter", "escape", "clear", "withdraw", "layer")] string way)
    {
        var w = new Web(Drawn());
        w.Wait();
        switch (way)
        {
            case "no": w.S.Click(BoxItem.Button, 1); break;
            case "clear": MessageBoxQueue.Clear(0); break;
            case "withdraw": MessageBoxQueue.Withdraw(w.Box); break;
            case "layer": MessageBoxQueue.LayerGone(w.S.Boxes); break;
            default: w.S.Boxes.ProcessKey(way); break;
        }
        w.S.Run(0.6);
        Assert.That((w.Urls.Count, w.Refused, w.Q.Open), Is.EqualTo((0, 1, (WebAsk)null)));
    }

    /// <summary>A box that takes the question's place for a while does not answer it, and when the question is back it waits again.</summary>
    [Test, GameData]
    public void AQuestionThatComesBackWaitsAgain()
    {
        var w = new Web(Drawn());
        w.Wait();
        Ask(msg: "Something else");
        Assert.That(MessageBoxQueue.Current(), Is.Not.SameAs(w.Box));
        Assert.That(w.Q.Open, Is.Not.Null);
        w.S.Run(0.6);
        w.S.Click(BoxItem.Button, 1);
        Assert.That(MessageBoxQueue.Current(), Is.SameAs(w.Box));
        Assert.That(w.Box.Waiting);
        w.S.Run(0.6);
        w.S.Click(BoxItem.Button, 0);
        Assert.That(w.Urls, Is.Empty);
        w.Wait();
        w.S.Click(BoxItem.Button, 0);
        Assert.That(w.Urls, Has.Count.EqualTo(1));
    }

    [Test, GameData]
    public void AlwaysIsOfferedOnlyWhereItCounts()
    {
        foreach (var (url, reason) in new[] { ("http://guide.example/a", WebReason.Server), (Page, WebReason.ChatLink), (Page, WebReason.Player), ("https://me@guide.example/a", WebReason.Server) })
        {
            var none = new Web(Drawn(), url, reason);
            Assert.That(none.S.Window.Laid.Find(BoxItem.Check), Is.Null, url + " " + reason);
            Drop();
        }
        var w = new Web(Drawn());
        w.Wait();
        w.S.Click(BoxItem.Check);
        w.S.Click(BoxItem.Button, 0);
        Assert.That((w.Urls.Count, w.Q.Sites.Has("", PageKey)), Is.EqualTo((1, true)));
    }

    [Test, GameData]
    public void AlwaysWithANoRemembersNothing()
    {
        var w = new Web(Drawn());
        w.Wait();
        w.S.Click(BoxItem.Check);
        w.S.Click(BoxItem.Button, 1);
        Assert.That((w.Urls.Count, w.Q.Sites.Count), Is.EqualTo((0, 0)));
    }

    static IEnumerable<string> OddAddresses()
    {
        yield return Page;
        yield return "http://www.google.com@xn--pple-43d.example:8080/<b>x</b>&lt;";
        yield return "https://guide.example/'><font size='1'>\"&#60;br&#62;";
        yield return "https://" + string.Concat(Enumerable.Repeat(new string('w', 60) + ".", 4)) + "example/";
        yield return "https://guide.example/" + new string('W', 300);
        yield return "https://guide.example/" + new string('W', WebAddress.MaxLength - 22);
    }

    /// <summary>Letters that fill lines in their own size.</summary>
    static (double Height, double Line) Lettered(BoxElement e, string text, double width, double by)
    {
        if (e.Item != BoxItem.Message) return Large(e, text, width);
        double high = 0;
        var (plain, formats) = HtmlText.Parse(text, perChar: true);
        int at = 0;
        foreach (string line in plain.Split('\n'))
        {
            double size = line.Length > 0 && formats[at].Size is { } own ? own : 14 * by;
            high += size * 1.4 * Math.Max(1, Math.Ceiling(line.Length * size * 0.9 / width));
            at += line.Length + 1;
        }
        return (high, 14 * by * 1.4);
    }

    /// <summary>The address stands in the message as letters and never as markup, the message is seen whole or scrolls to its end, and
    /// what opens is the whole address.</summary>
    [Test, GameData]
    public void TheAddressIsReadBeforeTheYesAndOpensWhole([ValueSource(nameof(OddAddresses))] string url, [Values] bool phone, [Values(100, 150)] int percent)
    {
        var s = Drawn(phone ? Pixel : null);
        s.Window.Measure = (e, text, width) => Lettered(e, text, width, percent / 100.0);
        var w = new Web(s, url, percent: percent);
        w.Wait();
        var a = w.Q.Open.Address;
        string[] lines = HtmlText.Parse(w.Box.Msg).Text.Split('\n');
        Assert.That((lines[1], lines[2]), Is.EqualTo((WebQuestionBox.Site(a), WebQuestionBox.Address(a))));
        Assert.That(lines, Has.Length.EqualTo(3 + WebQuestionBox.Notes(a).Count()));
        Assert.That(HtmlText.Parse(w.Box.Msg).Formats.Any(f => f.Bold || f.Url != null || f.Image != null), Is.False);
        Assert.That(Regex.Matches(w.Box.Msg, "<[^>]*>").Select(m => m.Value).Distinct().All(t => t == "</font>" || Regex.IsMatch(t, @"\A<font color='#[0-9A-F]{6}'(?: size='\d+')?>\z")));

        var laid = s.Window.Laid;
        Assert.That(laid.Height * s.Window.Scale, Is.LessThanOrEqualTo(s.Shell.Player.StageH), "the box is on the screen");
        foreach (int button in new[] { 0, 1 })
        {
            var b = laid.Find(BoxItem.Button, button);
            Assert.That((b.Y >= laid.Message.Y + laid.Message.Height - 1, b.Y + b.Height <= laid.Height), Is.EqualTo((true, true)), "button " + button);
        }
        // large text on a phone and every warning at once: only that scrolls, and to its end
        if (!phone || percent < 150) Assert.That(s.Window.HasScroll, Is.False);
        s.Window.Scroll.MoveTo(100000);
        Assert.That(s.Window.Offset + laid.Message.Height, Is.GreaterThanOrEqualTo(laid.Message.Content - 0.01), "its end can be seen");
        s.Click(BoxItem.Button, 0);
        Assert.That(w.Urls, Is.EqualTo(new[] { a.Target }));
    }

    static WebAddress Long(string user, string host, string rest) => WebAddress.Read("https://" + user + host + rest);
    static readonly string LongHost = "www.google.com." + string.Concat(Enumerable.Repeat(new string('w', 50) + ".", 4)) + "owner.example";

    [Test]
    public void ALongSiteLosesItsFrontAndALongAddressItsEnd([Values("", "www.google.com@", "long")] string user, [Values] bool longHost, [Values("/a", "W", "w", "i")] string path)
    {
        if (user == "long") user = new string('M', 300) + "@";
        string host = longHost ? LongHost : "guide.example";
        var a = Long(user, host, path == "/a" ? path : "/" + string.Concat(Enumerable.Repeat(path, 600)));
        string site = WebQuestionBox.Site(a), address = WebQuestionBox.Address(a);
        Assert.That((a.Site, WebQuestionBox.Wide(site) <= WebQuestionBox.MostSite, WebQuestionBox.Wide(address) <= WebQuestionBox.MostAddress), Is.EqualTo((host, true, true)));
        if (longHost) Assert.That((site[..3], site.Length > 40, host.EndsWith(site[3..])), Is.EqualTo(("...", true, true)), site);
        else Assert.That(site, Is.EqualTo(host));
        Assert.That(address, Does.StartWith("https://").And.Contain((user.Length > 0 ? "@" : "//") + site + "/"), "the site is never cut out of it");
        Assert.That(address.EndsWith("..."), Is.EqualTo(path != "/a"));
        if (!longHost && user.Length < 20 && path == "/a") Assert.That(address, Is.EqualTo(a.Target));
    }

    /// <summary>The question on the page before the game's art is there says the same.</summary>
    [Test]
    public void TheWordsWithoutMarkupAreShortenedToo()
    {
        WebAsk asked = null;
        var q = new WebQuestions { Show = a => { asked = a; return true; } };
        q.May("https://" + LongHost + "/" + new string('w', 400), WebReason.Server, _ => { });
        string[] lines = WebQuestionBox.Plain(asked).Split('\n');
        Assert.That(lines[1..], Is.EqualTo(new[] { WebQuestionBox.Site(asked.Address), WebQuestionBox.Address(asked.Address) }));
        Assert.That(HtmlText.Parse(WebQuestionBox.Make(asked).Msg).Text.Split('\n'), Is.EqualTo(lines));
    }

    /// <summary>A name before the '@' is repeated only when it could be taken for the site.</summary>
    [TestCase("https://www.google.com@guide.example/", "www.google.com")]
    [TestCase("https://www.google.com:443@guide.example/", "www.google.com")]
    [TestCase("https://me@guide.example/", null)]
    [TestCase("https://www.google.com%2Fa@guide.example/", null)]
    public void TheNameBeforeTheAtIsSaid(string url, string name)
    {
        string first = WebQuestionBox.Notes(WebAddress.Read(url)).First();
        Assert.That(first, Is.EqualTo(name == null ? "The text before the @ is not the site." : $"This is not {name}."));
    }

    /// <summary>A box that is not guarded answers at once, Enter says yes, and it never asks for frames.</summary>
    [Test, GameData]
    public void OtherBoxesDoNotWait()
    {
        var s = Drawn();
        int started = 0;
        s.Boxes.GuardStarted += () => started++;
        var l = Ask();
        var box = MessageBoxQueue.Current();
        Assert.That((box.Guarded, box.Waiting, s.Boxes.GuardFrame(1, true), started), Is.EqualTo((false, false, false, 0)));
        s.Boxes.ProcessKey("enter");
        Assert.That(l.Answers, Is.EqualTo(new[] { (0, "tag") }));
    }
}
