using System.Text.RegularExpressions;
using Ms2.Avm2.Flash;
using Ms2.Formats.World;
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

        public Web(Shown s, string url = Page, WebReason reason = WebReason.Server)
        {
            S = s;
            Q.Show = ask =>
            {
                Box = WebQuestionBox.Make(ask);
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

    /// <summary>Letters that fill lines in their own size, which the text size option enlarges as it does the box's.</summary>
    static (double Height, double Line) Lettered(BoxElement e, string text, double width, double by)
    {
        if (e.Item != BoxItem.Message) return Large(e, text, width);
        double high = 0;
        var (plain, formats) = HtmlText.Parse(text, perChar: true);
        int at = 0;
        foreach (string line in plain.Split('\n'))
        {
            double size = line.Length > 0 && formats[at].Size is { } own ? own * by : 14 * by;
            high += size * 1.4 * Math.Max(1, Math.Ceiling(WebQuestionBox.Wide(line) * size * 0.55 / width));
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
        var w = new Web(s, url);
        w.Wait();
        var a = w.Q.Open.Address;
        string[] lines = HtmlText.Parse(w.Box.Msg).Text.Split('\n').Where(l => l != " ").ToArray();     // without the gaps
        Assert.That((lines[1], lines[2]), Is.EqualTo((WebQuestionBox.Site(a), WebQuestionBox.Address(a))));
        Assert.That(lines, Has.Length.EqualTo(3 + Math.Min(2, WebQuestionBox.Notes(a).Count())));
        Assert.That(HtmlText.Parse(w.Box.Msg).Formats.Any(f => f.Bold || f.Url != null || f.Image != null), Is.False);
        Assert.That(Regex.Matches(w.Box.Msg, "<[^>]*>").Select(m => m.Value).Distinct().All(t => t == "</font>" || Regex.IsMatch(t, @"\A<font (?:color='#[0-9A-F]{6}'|size='7')>\z")));
        Assert.That(w.Box.Msg.Split('\n').Where(l => l.Contains("<font size")).Distinct(), Is.EqualTo(new[] { "<font size='7'> </font>" }), "one size for every word");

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
        Assert.That(HtmlText.Parse(WebQuestionBox.Make(asked).Msg).Text.Split('\n').Where(l => l != " "), Is.EqualTo(lines));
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

    const string NotIt = "This is not www.google.com.", Imitates = "The name may imitate a site you know.", Open = "The connection is not encrypted.",
        Own = "The site is on your own computer or network.", Port = "The site uses the unusual port 8080.",
        UserText = "The text before the @ is not the site.";

    /// <summary>All there is to say is worked out, the gravest first, and the first two are shown.</summary>
    [TestCase("http://www.google.com@xn--pple-43d.example:8080/", NotIt, Imitates, Open, Port)]
    [TestCase("http://xn--pple-43d.example:8080/", Imitates, Open, Port)]
    [TestCase("http://www.google.com@guide.example:8080/", NotIt, Open, Port)]
    [TestCase("http://192.168.0.1:8080/", Own, Open, Port)]
    [TestCase("http://www.google.com@192.168.0.1:8080/", NotIt, Own, Open, Port)]
    [TestCase("http://admin:admin@192.168.0.1/", UserText, Own, Open)]
    [TestCase("https://192.168.0.1:8080/", Own, Port)]
    [TestCase("http://guide.example:8080/", Open, Port)]
    [TestCase("https://guide.example:8080/", Port)]
    [TestCase(Page)]
    public void TheTwoGravestWarningsAreShown(string url, params string[] all)
    {
        WebAsk asked = null;
        new WebQuestions { Show = a => { asked = a; return true; } }.May(url, WebReason.Server, _ => { });
        Assert.That(WebQuestionBox.Notes(asked.Address), Is.EqualTo(all));
        string[] shown = HtmlText.Parse(WebQuestionBox.Make(asked).Msg).Text.Split('\n').Where(l => l.StartsWith("! ")).Select(l => l[2..]).ToArray();
        Assert.That(shown, Is.EqualTo(all.Take(2)));
    }

    /// <summary>A gap between the question, the site with its address, and the warnings.</summary>
    [TestCase(Page, WebReason.Server, "Q.SA")]
    [TestCase("https://guide.example:8080/", WebReason.Server, "Q.SA.W")]
    [TestCase("http://guide.example:8080/", WebReason.Server, "Q.SA.WW.")]
    [TestCase("https://guide.example:8080/", WebReason.Player, "Q.SA.W.")]
    public void TheThreePartsStandApart(string url, WebReason reason, string parts)
    {
        WebAsk asked = null;
        new WebQuestions { Show = a => { asked = a; return true; } }.May(url, reason, _ => { });
        string[] lines = HtmlText.Parse(WebQuestionBox.Make(asked).Msg).Text.Split('\n');
        Assert.That(string.Concat(lines.Select(l => l == " " ? "." : l[0] == '!' ? "W" : l.EndsWith('?') ? "Q" : l.StartsWith("http") ? "A" : "S")), Is.EqualTo(parts));
    }

    [TestCase(WebReason.Server, "Open this web page from the server?"), TestCase(WebReason.Press, "Open this web page from the server?")]
    [TestCase(WebReason.ServerPage, "Open this server's web page?")]
    [TestCase(WebReason.Player, "Open this link from another player?"), TestCase(WebReason.ChatLink, "Open this link from another player?")]
    public void TheQuestionSaysWhoseItIs(WebReason reason, string words)
    {
        WebAsk asked = null;
        new WebQuestions { Show = a => { asked = a; return true; } }.May(Page, reason, _ => { });
        Assert.That(WebQuestionBox.Plain(asked).Split('\n')[0], Is.EqualTo(words));
        Assert.That(OwnWords.Has(words), "it has a row for the other languages");
    }

    [TestCase("abcdef.ghijkl", 10, false, "abcdef...")]
    [TestCase("abcdef..ghijkl", 11, false, "abcdef...")]
    [TestCase("abcdefg.hijkl", 10, false, "abcdefg...")]
    [TestCase("abcdef.ghijkl", 10, true, "...ghijkl")]
    [TestCase("abcdef.ghijkl", 13, false, "abcdef.ghijkl")]
    public void ACutBesideADotIsThreeDots(string text, int most, bool front, string cut) => Assert.That(WebQuestionBox.Short(text, most, front), Is.EqualTo(cut));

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

    // ---- keys: a yes without a mouse, but only on purpose

    /// <summary>The question in the original movie's box (the screen reader's, and an option).</summary>
    static (UiHost H, MessageBoxController C, WebQuestions Q, MessageBoxData Box, List<string> Urls) Movie(string url = Page)
    {
        var (h, c) = Load();
        MessageBoxQueue.Clear(0);
        var urls = new List<string>();
        var q = new WebQuestions();
        MessageBoxData box = null;
        q.Show = ask => { MessageBoxQueue.Show(box = WebQuestionBox.Make(ask)); return MessageBoxQueue.Current() == box; };
        q.May(url, WebReason.Server, urls.Add, () => { });
        for (int i = 0; i < 20; i++) { h.Player.AdvanceTime(34); h.Player.Tick(); }
        return (h, c, q, box, urls);
    }

    static void Frames(MessageBoxController c, double seconds = WebQuestionBox.WaitSeconds + 0.05)
    {
        for (int i = (int)Math.Ceiling(seconds * 60); i >= 0; i--) c.GuardFrame(1 / 60.0, true);
    }

    static (MessageBoxController C, MessageBoxData Box, List<string> Urls, WebQuestions Q) Asked(bool movie)
    {
        if (movie) { var m = Movie(); return (m.C, m.Box, m.Urls, m.Q); }
        var w = new Web(Drawn());
        return (w.S.Boxes, w.Box, w.Urls, w.Q);
    }

    [Test, GameData]
    public void EnterOpensOnlyAfterAMoveOntoOpenAndTheWait([Values] bool movie, [Values("left", "tab", "pad")] string move)
    {
        var (c, box, urls, _) = Asked(movie);
        void Move()
        {
            if (move == "pad") Assert.That(c.ProcessAction(KeyTable.MoveLeftAction));
            else for (int i = move == "tab" ? 2 : 1; i > 0; i--) Assert.That(c.ProcessKey(move));
        }
        Assert.That(c.ProcessKey("enter"), "at once");
        Move();
        Assert.That((MessageBoxQueue.Current(), box.Focus), Is.EqualTo((box, GuardFocus.None)), "nothing moves before the box was seen");
        Frames(c);
        Assert.That((box.Waiting, box.Focus), Is.EqualTo((false, GuardFocus.None)), "it opens on nothing");
        Move();
        Assert.That(box.Focus, Is.EqualTo(GuardFocus.Yes));
        c.ProcessKey("enter");
        Frames(c, 0.5);
        c.ProcessKey("enter");
        Assert.That((urls.Count, MessageBoxQueue.Current()), Is.EqualTo((0, box)), "too early");
        Frames(c, 0.3);
        c.ProcessKey("enter");
        Assert.That((urls.Count, MessageBoxQueue.Current()), Is.EqualTo((1, (MessageBoxData)null)));
    }

    [Test, GameData]
    public void EnterSetsTheCheckOnlyAfterAMoveOntoItAndTheWait([Values] bool movie, [Values("up", "tab")] string move)
    {
        var (c, box, urls, q) = Asked(movie);
        bool? On() => c.Form.Checked(c.Form.Current, 0);
        Frames(c);
        c.ProcessKey(move);
        Assert.That(box.Focus, Is.EqualTo(GuardFocus.Check));
        c.ProcessKey("enter");
        Assert.That((On(), MessageBoxQueue.Current()), Is.EqualTo(((bool?)false, box)), "too early");
        Frames(c);
        c.ProcessKey("enter");
        Assert.That((On(), MessageBoxQueue.Current()), Is.EqualTo(((bool?)true, box)));
        c.ProcessKey("left");
        Frames(c);
        c.ProcessKey("enter");
        Assert.That((urls.Count, q.Sites.Has("", PageKey)), Is.EqualTo((1, true)));
    }

    [Test, GameData]
    public void EnterOnTheNoAndEscapeEverywhereRefuse([Values] bool movie, [Values("right", "left back", "escape")] string way)
    {
        var (c, _, urls, q) = Asked(movie);
        Frames(c);
        c.ProcessKey(way == "right" ? "right" : "left");
        if (way == "left back") c.ProcessKey("tab");
        Frames(c);
        c.ProcessKey(way == "escape" ? "escape" : "enter");
        Assert.That((urls.Count, q.Open, MessageBoxQueue.Current()), Is.EqualTo((0, (WebAsk)null, (MessageBoxData)null)));
    }

    /// <summary>A letter bound to walking is no step to the yes: who walks jumps next, with Space.</summary>
    [Test, GameData]
    public void WalkingIsNoMove([Values] bool movie)
    {
        var (c, box, urls, _) = Asked(movie);
        Frames(c);
        foreach (string key in new[] { "left", "up", "right", "down" }) c.ProcessKey(key, steps: false);
        c.ProcessKey("left", steps: false);
        Assert.That(box.Focus, Is.EqualTo(GuardFocus.None));
        Frames(c);
        c.ProcessKey("enter");
        Assert.That((urls.Count, MessageBoxQueue.Current()), Is.EqualTo((0, (MessageBoxData)null)));
    }

    [Test, GameData]
    public void TabGoesRoundAndShiftTabBack([Values] bool movie)
    {
        var (c, box, _, _) = Asked(movie);
        Frames(c);
        var seen = new List<GuardFocus>();
        foreach (string key in new[] { "tab", "tab", "tab", "tab", "backtab", "backtab", "backtab", "up", "down" }) { c.ProcessKey(key); seen.Add(box.Focus); }
        Assert.That(seen, Is.EqualTo(new[] { GuardFocus.Check, GuardFocus.Yes, GuardFocus.No, GuardFocus.Check, GuardFocus.No, GuardFocus.Yes, GuardFocus.Check, GuardFocus.Check, GuardFocus.No }));
    }

    /// <summary>The part the keys stand on looks as under the mouse; the mouse taken again, it does not and answers nothing.</summary>
    [Test, GameData]
    public void TheMouseTakesTheFocusFromTheKeys()
    {
        var w = new Web(Drawn());
        w.Wait();
        w.S.Boxes.ProcessKey("left");
        Assert.That(w.S.Window.Hover, Is.EqualTo(new BoxHit(BoxSpot.Button, 0)));
        w.Wait();
        w.S.Window.MouseMove(1, 1);
        Assert.That((w.Box.Focus, w.S.Window.Hover == new BoxHit(BoxSpot.Button, 0)), Is.EqualTo((GuardFocus.None, false)));
        w.S.Boxes.ProcessKey("enter");
        Assert.That((w.Urls.Count, MessageBoxQueue.Current()), Is.EqualTo((0, (MessageBoxData)null)));
    }

    [Test, GameData]
    public void TheMoviesMouseStandsOnTheFocusUntilItIsDropped()
    {
        var (h, c, _, box, urls) = Movie();
        Frames(c);
        c.ProcessKey("left");
        var b = ((AsDisplayObject)h.Child("m_button0", c.Form.Current)).GetBounds(null);
        Assert.That((h.Player.MouseX > b.X && h.Player.MouseX < b.X + b.W, h.Player.MouseY > b.Y && h.Player.MouseY < b.Y + b.H), Is.EqualTo((true, true)));
        Frames(c);
        c.DropFocus();
        Assert.That((h.Player.MouseX, box.Focus), Is.EqualTo((-1.0, GuardFocus.None)));
        c.ProcessKey("enter");
        Assert.That((urls.Count, MessageBoxQueue.Current()), Is.EqualTo((0, (MessageBoxData)null)));
    }

    /// <summary>The pad's mark on the check waits as it does on "Open".</summary>
    [Test, GameData]
    public void ThePadSetsTheCheckOnlyOnPurpose()
    {
        var w = new Web(Drawn());
        w.Wait();
        var f = PadOn(w.S);
        f.Move(0, -1);
        Assert.That((BoxSpot)f.At.Kind, Is.EqualTo(BoxSpot.Check));
        bool? On() => w.S.Boxes.Form.Checked(w.S.Boxes.Form.Current, 0);
        f.Act(PadAct.Confirm);
        Assert.That(On(), Is.False, "at once after the move");
        w.Wait();
        f.Act(PadAct.Confirm);
        Assert.That((On(), w.Urls.Count), Is.EqualTo(((bool?)true, 0)));
    }

    /// <summary>The movie's box does not scroll: the whole question stands above its buttons, whatever the address.</summary>
    [Test, GameData]
    public void TheMoviesBoxHoldsALongAddress([ValueSource(nameof(OddAddresses))] string url)
    {
        var (h, c, _, _, urls) = Movie(url);
        var box = (AsDisplayObject)c.Form.Current;
        var button = ((AsDisplayObject)h.Child("m_button0", box)).GetBounds(null);
        Assert.That((button.Y > 0, button.Y + button.H <= h.Player.StageH), Is.EqualTo((true, true)), $"{button.Y} {button.H}");
        Frames(c);
        Click(h, "m_button0");
        Assert.That(urls, Is.EqualTo(new[] { WebAddress.Read(url).Target }));
    }

    /// <summary>The layer hands over no held key, no walking letter as a step, and tells of the mouse.</summary>
    [Test]
    public void TheLayerKeepsHeldKeysAndLettersFromTheGuardedBox()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MS2Godot.sln"))) dir = dir.Parent;
        string layer = File.ReadAllText(Path.Combine(dir.FullName, "game", "ui", "MessageBoxLayer.cs"));
        string input = layer[layer.IndexOf("public override void _Input(InputEvent e)", StringComparison.Ordinal)..];
        int filter = input.IndexOf("if (e is not InputEventKey { Pressed: true, Echo: false } k) return;", StringComparison.Ordinal);
        Assert.That(filter, Is.GreaterThan(0).And.LessThan(input.IndexOf("controller.ProcessKey(key, steps)", StringComparison.Ordinal)));
        Assert.That(input, Does.Contain("steps = k.Keycode is Key.Up or Key.Down or Key.Left or Key.Right or Key.Tab").And.Contain("controller.DropFocus()"));
        string reader = File.ReadAllText(Path.Combine(dir.FullName, "game", "ui", "ScreenReaderLayer.cs"));
        Assert.That(reader, Does.Contain("Key.Space when !k.Echo => ReaderKey.Activate").And.Contain("focus.Guard = c as IReaderGuard"));
    }
}
