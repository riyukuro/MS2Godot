using System.Text;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What the client does with the windows of a server, and what it holds the server to (docs/server-windows.md).</summary>
public class ServerWindowStateTests
{
    sealed class Rig
    {
        public double Now = 100;
        public bool Covered, Engaged;
        public readonly List<IOutPacket> Sent = [];
        public readonly List<ServerWindowSay> Said = [];
        public readonly ServerWindowState State;

        public Rig(bool agreed = true, bool offered = true)
        {
            State = new(Sent.Add, () => "en", () => Now) { Covered = () => Covered, Engaged = () => Engaged };
            State.Says += Said.Add;
            State.Connected(agreed ? ExtensionSet.Of(ServerExtension.ServerWindows) : ExtensionSet.Empty);
            if (offered) Offer("""{"entries":[{"id":"board","title":"Event board"},{"id":"top","title":"Ranking"}]}""");
            Sent.Clear();
        }

        public void Offer(string json) => State.Take(new ServerWindowMessage.Offer(1, Encoding.UTF8.GetBytes(json)));

        public void Open(string json, uint window = 1, uint revision = 1, ServerWindowCause cause = ServerWindowCause.None, uint act = 0) =>
            State.Take(new ServerWindowMessage.Open(window, revision, cause, act, json == null ? null : Encoding.UTF8.GetBytes(json)));

        /// <summary>A window the player asked for.</summary>
        public HeldWindow Asked(string json = Board, uint window = 1)
        {
            State.Ask("board");
            Open(json, window, 1, ServerWindowCause.Act, Sent.OfType<ServerWindowAsk>().Last().Act);
            Sent.Clear();
            Assert.That(State.Shown?.Number, Is.EqualTo(window));
            return State.Shown;
        }

        public void Change(uint revision, string json, uint window = 1) => State.Take(new ServerWindowMessage.Change(window, revision, Encoding.UTF8.GetBytes(json)));
        public void Answer(uint act, bool done = true, string json = "{}", uint window = 1) => State.Take(new ServerWindowMessage.Answer(window, act, done, Encoding.UTF8.GetBytes(json)));

        public void Pass(double seconds)
        {
            for (double end = Now + seconds; Now < end;)
            {
                Now = Math.Min(end, Now + 0.5);
                State.Tick();
            }
        }

        public IOutPacket[] Took()
        {
            var sent = Sent.ToArray();
            Sent.Clear();
            return sent;
        }
    }

    const string Board = """
        {"title":"Event board","parts":[{"part":"text","id":"info","text":"a"},{"part":"number","id":"n","min":1,"max":99,"value":1},
         {"part":"choice","id":"c","value":"b","options":[{"id":"a","text":"A"},{"id":"b","text":"B"}]},
         {"part":"list","id":"goals","rows":[
          {"id":"hunt","title":"Hunt","value":3,"of":10,"seconds":60,"button":{"id":"claim","text":"Claim","on":false,"why":"Not done yet"}},
          {"id":"dive","title":"Dive","value":1,"of":1,"button":{"id":"claim","text":"Claim"}},
          {"id":"shop","button":{"id":"buy","text":"Buy","cost":{"mesos":20,"times":"n"}}}]}],
         "tabs":[{"id":"one","title":"1","parts":[{"part":"text","id":"x","text":"x"}]},{"id":"two","title":"2"}],
         "foot":[{"id":"next","text":"Next"}]}
        """;

    static IOutPacket Closed(uint window) => new ServerWindowClosed(window);

    /// <summary>A window with a broken text does not open, also when the text is in a field this client does not read: else it could fail later, in the middle of a change.</summary>
    [Test]
    public void AWindowWithABrokenTextDoesNotOpen([Values] bool half)
    {
        byte[] broken = half ? "\\ud800"u8.ToArray() : [0x8B];
        var rig = new Rig();
        rig.State.Ask("board");
        uint act = rig.Sent.OfType<ServerWindowAsk>().Last().Act;
        rig.Sent.Clear();
        rig.State.Take(new ServerWindowMessage.Open(1, 1, ServerWindowCause.Act, act, [.. "{\"title\":\"t\",\"parts\":[{\"part\":\"text\",\"id\":\"x\",\"text\":\"a\"}],\"later\":\"a"u8, .. broken, .. "\"}"u8]));
        string opening = rig.State.TakeTrouble();
        bool opened = rig.State.Shown != null;
        string filler = new('a', 30000);
        for (uint revision = 2; revision < 6; revision++) rig.Change(revision, $$"""{"set":[{"id":"x","text":"b{{revision}}","more":"{{filler}}"}]}""");
        Assert.That((opening != null, opened, rig.State.Shown?.Stale), Is.EqualTo((true, false, (bool?) null)), rig.State.TakeTrouble());
        Assert.That(rig.Took(), Is.EqualTo(new[] { Closed(1) }));
    }

    // ---- a window of the client's own

    static System.Text.Json.Nodes.JsonObject Tree(string json) => WindowReader.Tree(Encoding.UTF8.GetBytes(json));
    const string Own = """{"title":"Own","parts":[{"part":"number","id":"n","min":1,"max":99,"value":1},{"part":"buttons","id":"go","buttons":[{"id":"set","text":"Set"},{"id":"ask","text":"Ask","ask":"Sure?"}]}]}""";

    /// <summary>With or without servers' windows: what is done in our own window never goes to the server as a press or a close.</summary>
    [Test]
    public void AWindowOfOursNeverSpeaksToTheServer([Values] bool agreed)
    {
        var r = new Rig(agreed, offered: agreed);
        var pressed = new List<string>();
        var held = r.State.ShowOwn(Tree(Own), (part, row, button, values) => pressed.Add(part + "/" + row + "/" + button + "/" + string.Join(",", values.Select(v => v.Part + v.Value))));
        Assert.That((r.State.Shown == held, held.IsOwn), Is.EqualTo((true, true)));
        held.Enter("n", 7);
        r.State.Press("go", "", "set");
        r.State.Press("go", "", "set");
        Assert.That(pressed, Is.EqualTo(new[] { "go//set/n7" }), "one at a time");
        r.State.AnswerOwn(held, "Done.", true);
        r.State.Press("go", "", "ask");
        r.State.Answer(true);
        Assert.That(pressed, Has.Count.EqualTo(2));
        r.Pass(60);
        Assert.That((held.IsOut("go", "", "ask"), held.Line), Is.EqualTo((false, (ServerLine) null)), "no answer came");
        r.State.Close();
        Assert.That((r.State.Shown, r.Took().Length), Is.EqualTo(((HeldWindow) null, 0)));
    }

    /// <summary>A server cannot reach into our window by its number, and its own window takes the place as another of its would.</summary>
    [Test]
    public void AServerCannotChangeAWindowOfOurs()
    {
        var r = new Rig();
        var held = r.State.ShowOwn(Tree(Own), (_, _, _, _) => { });
        string before = held.Now.Title.ToString();
        r.Change(1, """{"title":"Other"}""", 0);
        r.Answer(0, json: """{"text":"a"}""", window: 0);
        r.State.Take(new ServerWindowMessage.Close(0));
        r.State.TakeTrouble();
        Assert.That((r.State.Shown == held, held.Now.Title.ToString(), held.Line), Is.EqualTo((true, before, (ServerLine) null)));
        r.Sent.Clear();
        r.Asked();
        Assert.That(r.State.Shown.IsOwn, Is.False);
        r.State.ShowOwn(Tree(Own), (_, _, _, _) => { });
        Assert.That(r.Took(), Is.EqualTo(new[] { Closed(1) }), "the server hears that its window is gone");
    }

    [Test]
    public void OurWindowKeepsWhatWasEnteredUnlessItStartsAfresh()
    {
        var r = new Rig();
        var held = r.State.ShowOwn(Tree(Own), (_, _, _, _) => { });
        int Value() => held.ValueOf(held.Now.Entries.OfType<ServerPart.Number>().Single());
        held.Enter("n", 7);
        r.State.RenewOwn(held, Tree(Own), false);
        Assert.That(Value(), Is.EqualTo(7));
        r.State.RenewOwn(held, Tree(Own), true);
        Assert.That(Value(), Is.EqualTo(1));
        r.Covered = true;
        Assert.That(r.State.ShowOwn(Tree(Own), (_, _, _, _) => { }), Is.Null);
    }

    /// <summary>A server that sends only rubbish does not fill the log.</summary>
    [Test]
    public void WhatDoesNotReadIsOneLineASecond()
    {
        var r = new Rig();
        var lines = new List<string>();
        for (int i = 0; i < 3000; i++)
        {
            r.State.Refused(new InvalidDataException("rubbish " + i));
            if (r.State.TakeTrouble() is { } line) lines.Add(line);
            r.Now += .001;
        }
        Assert.That(lines, Has.Count.InRange(2, 4));
        Assert.That(lines[0], Is.EqualTo("rubbish 0"));
        Assert.That(lines[1], Does.StartWith("rubbish ").And.Contain("since the last line"));
        r.Now += 5;
        Assert.That((r.State.TakeTrouble() != null, r.State.TakeTrouble()), Is.EqualTo((true, (string) null)), "the rest is said once");
    }

    [Test]
    public void AHelloAnswersTheFirstOfferOnly()
    {
        var rig = new Rig(offered: false);
        rig.Open(Board);
        Assert.That(rig.Took(), Is.EqualTo(new[] { Closed(1) }), "no window before the hello");
        rig.Offer("""{"entries":[{"id":"board","title":"Event board"}]}""");
        var hello = (ServerWindowHello) rig.Took().Single();
        Assert.That((hello.Format, hello.Language), Is.EqualTo(((byte) 1, "en")));
        Assert.That(hello.Parts, Is.EqualTo(WindowDescription.Kinds));
        rig.Offer("""{"entries":[]}""");
        Assert.That(rig.Took(), Is.Empty);
        Assert.That(rig.State.Menu, Is.Empty);
    }

    [Test]
    public void NothingHappensWithoutTheAgreement()
    {
        var rig = new Rig(agreed: false);
        rig.Open(Board);
        rig.State.Ask("board");
        rig.State.Tick();
        Assert.That((rig.Sent.Count, rig.State.Menu.Count, rig.State.Shown, rig.State.Notice), Is.EqualTo((0, 0, (HeldWindow) null, (HeldWindow) null)));
    }

    [Test]
    public void AnAskSendsOnceAndItsWindowOpensAtOnce()
    {
        var rig = new Rig();
        rig.State.Ask("board");
        rig.State.Ask("board");
        rig.State.Ask("nothing");
        Assert.That(rig.Took(), Is.EqualTo(new[] { new ServerWindowAsk(1, "board") }));
        rig.Open(Board, 1, 1, ServerWindowCause.Act, 1);
        Assert.That(rig.State.Shown?.Number, Is.EqualTo(1u));
        rig.Open(Board, 2, 1, ServerWindowCause.Act, 1);
        Assert.That((rig.State.Shown?.Number, rig.State.Notice?.Number), Is.EqualTo((1u, 2u)), "one ask opens one window");
        rig.State.Ask("board");
        Assert.That(rig.State.Shown, Is.Null, "the entry closes its own window");
        Assert.That(rig.Took(), Is.EqualTo(new[] { Closed(1) }));
    }

    [Test]
    public void AWindowOpensAtOnceOnlyAfterSomethingThePlayerDid()
    {
        var rig = new Rig();
        void Expect(ServerWindowCause cause, bool atOnce, uint window)
        {
            rig.Open(Board, window, 1, cause);
            Assert.That(rig.State.Shown?.Number == window, Is.EqualTo(atOnce), $"{cause} {window}");
            Assert.That(rig.State.Notice?.Number == window, Is.EqualTo(!atOnce));
            rig.State.LeaveNotice();
            rig.Now += 60;
        }
        Expect(ServerWindowCause.None, false, 1);
        Expect(ServerWindowCause.Npc, false, 2);
        rig.State.NpcTalked();
        Expect(ServerWindowCause.Npc, true, 3);
        Expect(ServerWindowCause.Npc, false, 4);
        rig.State.ItemUsed();
        Expect(ServerWindowCause.Item, true, 5);
        rig.State.ItemUsed();
        rig.Now += 10.5;
        Expect(ServerWindowCause.Item, false, 6);
        Expect((ServerWindowCause) 9, false, 7);
        rig.State.NpcTalked();
        rig.Covered = true;
        rig.Open(Board, 8, 1, ServerWindowCause.Npc);
        Assert.That((rig.State.Notice?.Number, rig.State.NoticeVisible), Is.EqualTo((8u, false)), "a trade is on the screen");
    }

    [Test]
    public void ANoticeWaitsForTheFightAndStandsAMinute()
    {
        var rig = new Rig { Engaged = true };
        rig.Open(Board);
        rig.Pass(90);
        Assert.That((rig.State.Notice != null, rig.State.NoticeVisible), Is.EqualTo((true, false)));
        rig.Engaged = false;
        rig.Change(2, """{"set":[{"id":"info","text":"later"}]}""");
        rig.Pass(59);
        Assert.That(rig.State.NoticeVisible, Is.True);
        Assert.That(rig.Took(), Is.Empty);
        rig.Pass(1.5);
        Assert.That(rig.State.Notice, Is.Null);
        Assert.That(rig.Took(), Is.EqualTo(new[] { Closed(1) }));
        rig.Open(Board, 2);
        rig.State.TakeNotice();
        Assert.That((rig.State.Shown?.Number, rig.State.Notice), Is.EqualTo((2u, (HeldWindow) null)));
        Assert.That(rig.Took(), Is.Empty);
    }

    [Test]
    public void AServerHasThreeNoticesAMinute()
    {
        var rig = new Rig();
        for (uint i = 1; i <= 5; i++) rig.Open(Board, i);
        Assert.That(rig.State.Notice?.Number, Is.EqualTo(3u));
        Assert.That(rig.Took(), Is.EqualTo(new[] { Closed(1), Closed(2), Closed(4), Closed(5) }));
        rig.Now += 60;
        rig.Open(Board, 6);
        Assert.That(rig.State.Notice?.Number, Is.EqualTo(6u));
    }

    [Test]
    public void AnotherWindowTakesThePlaceOfTheShownOne()
    {
        var rig = new Rig();
        rig.Asked();
        rig.State.NpcTalked();
        rig.Open(Board, 2, 1, ServerWindowCause.Npc);
        Assert.That(rig.State.Shown?.Number, Is.EqualTo(2u));
        Assert.That(rig.Took(), Is.EqualTo(new[] { Closed(1) }));
        rig.Change(2, "{}", window: 1);
        rig.Open(Board, 1, 5);
        Assert.That(rig.Took(), Is.EqualTo(new[] { Closed(1) }), "a number that was closed does not come back");
        rig.State.Take(new ServerWindowMessage.Close(2));
        Assert.That(rig.State.Shown, Is.Null);
        Assert.That(rig.Took(), Is.Empty);
    }

    [Test]
    public void APressGoesOutOnceUntilItsAnswer()
    {
        var rig = new Rig();
        var w = rig.Asked();
        w.Enter("n", 7);
        w.Enter("c", 0);
        rig.State.Press("goals", "dive", "claim");
        rig.State.Press("goals", "dive", "claim");
        var press = (ServerWindowPress) rig.Took().Single();
        Assert.That((press.Act, press.Window, press.Revision, press.Part, press.Row, press.Button), Is.EqualTo((2u, 1u, 1u, "goals", "dive", "claim")));
        Assert.That(press.Values, Is.EqualTo(new[] { ("n", 7), ("c", 0) }));
        Assert.That(w.IsOut("goals", "dive", "claim"), Is.True);
        rig.State.Press("foot", "", "next");
        Assert.That(((ServerWindowPress) rig.Took().Single()).Act, Is.EqualTo(3u), "another button is free");
        rig.Answer(2, json: """{"text":"Claimed"}""");
        Assert.That(w.IsOut("goals", "dive", "claim"), Is.False);
        Assert.That(w.Line, Is.EqualTo(new ServerLine(new ServerText.Plain("Claimed"), true)));
        rig.Answer(2, json: """{"text":"Again"}""");
        Assert.That(w.Line.Text, Is.EqualTo(new ServerText.Plain("Claimed")), "one answer for one press");
        rig.Pass(4);
        Assert.That(w.IsOut("foot", "", "next"), Is.True);
        rig.Pass(3);
        Assert.That((w.IsOut("foot", "", "next"), w.Line), Is.EqualTo((false, (ServerLine) null)));
        rig.State.Press("foot", "", "next");
        Assert.That(((ServerWindowPress) rig.Took().Single()).Act, Is.EqualTo(4u));
        rig.Answer(4, done: false);
        Assert.That(w.Line, Is.EqualTo(new ServerLine(null, false)));
    }

    [Test]
    public void AButtonThatIsOffSaysWhyAndSendsNothing()
    {
        var rig = new Rig();
        var w = rig.Asked();
        rig.State.Press("goals", "hunt", "claim");
        rig.State.Press("goals", "gone", "claim");
        rig.State.Press("goals", "", "claim");
        rig.State.Press("foot", "x", "next");
        Assert.That(rig.Took(), Is.Empty);
        Assert.That(w.Line, Is.EqualTo(new ServerLine(new ServerText.Plain("Not done yet"), false)));
    }

    [Test]
    public void ACostAsksFirstWithAmountAndTotal()
    {
        var rig = new Rig();
        var w = rig.Asked();
        w.Enter("n", 5);
        rig.State.Press("goals", "shop", "buy");
        Assert.That(rig.Took(), Is.Empty);
        Assert.That((w.Question.Amount, w.Question.Total), Is.EqualTo(((int?) 5, 100m)));
        rig.State.Press("foot", "", "next");
        Assert.That(rig.Took(), Is.Empty, "a question holds the window");
        rig.State.Answer(false);
        Assert.That((rig.Took().Length, w.Question), Is.EqualTo((0, (ServerQuestion) null)));

        rig.State.Press("goals", "shop", "buy");
        rig.Change(2, """{"set":[{"id":"goals/hunt","value":4}]}""");
        Assert.That(w.Question, Is.Not.Null, "progress does not close a question");
        rig.State.Answer(true);
        rig.State.Answer(true);
        var press = (ServerWindowPress) rig.Took().Single();
        Assert.That((press.Revision, press.Button), Is.EqualTo((1u, "buy")), "the revision the price was read in");

        rig.Answer(press.Act);
        rig.State.Press("goals", "shop", "buy");
        rig.Change(3, """{"remove":["goals/shop"]}""");
        Assert.That(w.Question, Is.Null);
        rig.State.Answer(true);
        Assert.That(rig.Took(), Is.Empty);
    }

    /// <summary>A question is about what the player read: when that changes it goes, and nothing is sent. What only counts leaves it.</summary>
    [TestCase("""{"set":[{"id":"shops/a","value":2}]}""", true)]
    [TestCase("""{"set":[{"id":"shops/a","seconds":9}]}""", true)]
    [TestCase("""{"set":[{"id":"shops/a","mark":true}]}""", true)]
    [TestCase("""{"set":[{"id":"shops/b","title":"Other"}]}""", true)]
    [TestCase("""{"set":[{"id":"shops/a","button":{"id":"buy","text":{"key":"s_x","args":["1"]},"ask":{"key":"s_y","args":["A"]},"cost":{"mesos":20}}}]}""", true)]
    [TestCase("""{"set":[{"id":"shops/a","button":{"id":"buy","text":{"key":"s_x","args":["1"]},"ask":{"key":"s_y","args":["A"]},"cost":{"mesos":21}}}]}""", false)]
    [TestCase("""{"set":[{"id":"shops/a","button":{"id":"buy","text":{"key":"s_x","args":["1"]},"ask":{"key":"s_y","args":["A"]},"cost":{"merets":20}}}]}""", false)]
    [TestCase("""{"set":[{"id":"shops/a","button":{"id":"buy","text":{"key":"s_x","args":["1"]},"ask":{"key":"s_y","args":["B"]},"cost":{"mesos":20}}}]}""", false)]
    [TestCase("""{"set":[{"id":"shops/a","button":{"id":"buy","text":{"key":"s_x","args":["2"]},"ask":{"key":"s_y","args":["A"]},"cost":{"mesos":20}}}]}""", false)]
    [TestCase("""{"set":[{"id":"shops/a","button":{"id":"buy","text":"Free"}}]}""", false)]
    [TestCase("""{"set":[{"id":"shops/a","title":"Stone"}]}""", false)]
    [TestCase("""{"set":[{"id":"shops/a","text":"Worn"}]}""", false)]
    [TestCase("""{"set":[{"id":"shops/a","picture":{"sign":"quest"}}]}""", false)]
    [TestCase("""{"set":[{"id":"shops/a","items":[{"item":20000027,"rank":1,"count":4}]}]}""", false)]
    public void AQuestionGoesWhenWhatItAsksAboutChanges(string change, bool stays)
    {
        var rig = new Rig();
        var w = rig.Asked("""
            {"title":"Shop","parts":[{"part":"list","id":"shops","rows":[
              {"id":"a","title":"Sword","text":"New","value":1,"of":9,"seconds":60,"items":[{"item":20000027,"rank":1,"count":5}],
               "button":{"id":"buy","text":{"key":"s_x","args":["1"]},"ask":{"key":"s_y","args":["A"]},"cost":{"mesos":20}}},
              {"id":"b","title":"Shield"}]}]}
            """);
        rig.State.Press("shops", "a", "buy");
        Assert.That(w.Question, Is.Not.Null);
        rig.Change(2, change);
        Assert.That((w.Stale, w.Question != null), Is.EqualTo((false, stays)));
        rig.State.Answer(true);
        Assert.That(rig.Took().Length, Is.EqualTo(stays ? 1 : 0));
    }

    /// <summary>The whole window sent again is held to the same: an equal one keeps the question, another price ends it.</summary>
    [Test]
    public void AWindowSentAgainKeepsOnlyAQuestionItStillHas([Values] bool same)
    {
        var rig = new Rig();
        var w = rig.Asked();
        rig.State.Press("goals", "shop", "buy");
        rig.Open(same ? Board : Board.Replace("\"mesos\":20", "\"mesos\":2000"), 1, 5);
        Assert.That((w.Revision, w.Question != null), Is.EqualTo((5u, same)));
    }

    [Test]
    public void ANumberThatStandsAtNoneCostsNothing()
    {
        var rig = new Rig();
        var w = rig.Asked(Board.Replace("\"min\":1", "\"min\":0").Replace("\"value\":1}", "\"value\":0}"));
        rig.State.Press("goals", "shop", "buy");
        Assert.That((w.Question.Amount, w.Question.Total), Is.EqualTo(((int?) 0, 0m)), "the price of none, not of one");
    }

    [Test]
    public void AYesSendsWhatTheQuestionNamed()
    {
        var rig = new Rig();
        var w = rig.Asked();
        w.Enter("n", 5);
        w.Enter("c", 0);
        rig.State.Press("goals", "shop", "buy");
        rig.Change(2, """{"set":[{"id":"n","value":99},{"id":"c","value":"b"}]}""");
        Assert.That((w.Question.Amount, w.Question.Total), Is.EqualTo(((int?) 5, 100m)));
        rig.State.Answer(true);
        var press = (ServerWindowPress) rig.Took().Single();
        Assert.That(press.Values, Is.EqualTo(new[] { ("n", 5), ("c", 0) }), "five were asked about, and five are bought");
    }

    [Test]
    public void AChangeKeepsWhatThePlayerDid()
    {
        var rig = new Rig();
        var w = rig.Asked();
        w.Enter("n", 7);
        w.Enter("c", 0);
        w.ShowTab(1);
        rig.Now += 10;
        rig.Change(2, """
            {"remove":["info"],"set":[{"id":"goals/hunt","value":4},{"id":"window","title":"New","parts":[]},{"id":"foot","buttons":[]},{"id":"two","title":"Second"},
             {"id":"goals/dive","seconds":30,"button":null}],"add":[{"to":"goals","at":0,"row":{"id":"late","seconds":20}},{"to":"goals","row":{"id":"end"}}]}
            """);
        var list = (ServerPart.List) w.Now.Parts.Single(p => p.Id == "goals");
        Assert.Multiple(() =>
        {
            Assert.That(rig.Took(), Is.Empty);
            Assert.That(w.Revision, Is.EqualTo(2u));
            Assert.That(w.Now.Title, Is.EqualTo(new ServerText.Plain("New")));
            Assert.That(w.Now.Parts.Select(p => p.Id), Is.EqualTo(new[] { "n", "c", "goals" }));
            Assert.That(w.Now.Foot, Is.Empty);
            Assert.That(w.Now.Tabs[1].Title, Is.EqualTo(new ServerText.Plain("Second")));
            Assert.That(list.Rows.Select(r => r.Id), Is.EqualTo(new[] { "late", "hunt", "dive", "shop", "end" }));
            Assert.That((list.Rows[1].Value, list.Rows[1].Title), Is.EqualTo((4L, new ServerText.Plain("Hunt"))));
            Assert.That(list.Rows[2].Button, Is.Null);
            Assert.That(w.Left("goals", "hunt", 60, rig.Now), Is.EqualTo(50), "its seconds were not sent again");
            Assert.That(w.Left("goals", "dive", 30, rig.Now), Is.EqualTo(30));
            Assert.That(w.Left("goals", "late", 20, rig.Now), Is.EqualTo(20));
            Assert.That((w.Tab, w.ValueOf((ServerPart.Number) w.Now.Entries[0]), w.ValueOf((ServerPart.Choice) w.Now.Entries[1])), Is.EqualTo((1, 7, 0)));
        });
        rig.Change(3, """{"set":[{"id":"n","max":5}]}""");
        Assert.That(w.ValueOf((ServerPart.Number) w.Now.Entries[0]), Is.EqualTo(5));
        rig.Change(4, """{"set":[{"id":"n","value":2}],"remove":["two"]}""");
        Assert.That((w.ValueOf((ServerPart.Number) w.Now.Entries[0]), w.Tab), Is.EqualTo((2, 0)), "the server set the number itself");
        rig.Open(Board, 1, 9);
        Assert.That((rig.State.Shown == w, w.Revision, w.Now.Parts.Count), Is.EqualTo((true, 9u, 4)));
        Assert.That(w.Left("goals", "hunt", 60, rig.Now), Is.EqualTo(60));
    }

    static readonly string[] NotFitting =
    [
        """{"set":[{"id":"gone","text":"a"}]}""", """{"set":[{"id":"goals/gone","value":1}]}""", """{"set":[{"text":"a"}]}""", """{"set":[5]}""", """{"set":{}}""",
        """{"set":[{"id":"info","part":"bar"}]}""", """{"set":[{"id":"info","text":null}]}""", """{"set":[{"id":"n","min":9}]}""",
        """{"remove":["gone"]}""", """{"remove":["foot"]}""", """{"remove":["n"]}""", """{"remove":[null]}""",
        """{"add":[{"to":"goals","row":{"id":"hunt"}}]}""", """{"add":[{"to":"info","row":{"id":"a"}}]}""", """{"add":[{"to":"goals","at":9,"row":{"id":"a"}}]}""",
        """{"add":[{"to":"goals","at":-1,"row":{"id":"a"}}]}""", """{"add":[{"to":"goals/hunt","row":{"id":"a"}}]}""", """{"add":[{"to":"goals"}]}""", "[]", "",
    ];

    [TestCaseSource(nameof(NotFitting))]
    public void AChangeThatDoesNotFitLeavesTheWindowAndAsksForItAgain(string change)
    {
        var rig = new Rig();
        var w = rig.Asked();
        var before = w.Now;
        rig.Change(2, change);
        Assert.That(rig.Took(), Is.EqualTo(new[] { new ServerWindowAgain(1) }));
        Assert.That((ReferenceEquals(w.Now, before), w.Revision), Is.EqualTo((true, 1u)));
        rig.Change(3, "{}");
        rig.Change(4, "{}");
        Assert.That(rig.Took(), Is.Empty, "once in two seconds");
        rig.Pass(2);
        Assert.That(rig.Took(), Is.EqualTo(new[] { new ServerWindowAgain(1) }));
        rig.Open(Board, 1, 4);
        rig.Change(5, """{"set":[{"id":"info","text":"b"}]}""");
        rig.Pass(5);
        Assert.That(rig.Took(), Is.Empty);
        Assert.That(((ServerPart.Words) w.Now.Parts[0]).Text, Is.EqualTo(new ServerText.Plain("b")));
    }

    [Test]
    public void ALostChangeIsNoticedByTheRevision()
    {
        var rig = new Rig();
        rig.Asked();
        rig.Change(3, """{"set":[{"id":"info","text":"b"}]}""");
        Assert.That(rig.Took(), Is.EqualTo(new[] { new ServerWindowAgain(1) }));
    }

    [Test]
    public void TooManyBodiesCloseTheWindow()
    {
        var rig = new Rig();
        rig.Asked();
        for (uint i = 2; i <= 200; i++) rig.Change(i, "{}");
        Assert.That(rig.Took(), Is.EqualTo(new[] { Closed(1) }));
        Assert.That(rig.State.Shown, Is.Null);
        rig.Now += 10;
        rig.Asked(window: 2);
    }

    /// <summary>Fields the page does not name are kept in the tree, so they must not make it grow without an end.</summary>
    [Test]
    public void AWindowDoesNotGrowOverItsLimit()
    {
        var rig = new Rig();
        rig.Asked();
        string big = new('a', 20000);
        for (uint i = 2; i <= 4; i++) rig.Change(i, $$"""{"set":[{"id":"info","later{{i}}":"{{big}}"}]}""");
        Assert.That(rig.Took(), Is.Empty);
        for (uint i = 5; i <= 20; i++) rig.Change(i, $$"""{"set":[{"id":"info","later2":"{{big}}"}]}""");
        Assert.That(rig.Took(), Is.Empty, "the same field again is no growth");
        rig.Change(21, $$"""{"set":[{"id":"info","later5":"{{big}}"}]}""");
        Assert.That(rig.Took(), Is.EqualTo(new[] { new ServerWindowAgain(1) }));
    }

    [Test]
    public void AWindowThatDoesNotReadIsAnsweredWithClosed()
    {
        var rig = new Rig();
        rig.Open("{}");
        rig.Open(null, 2);
        rig.Open("""{"title":"t","needs":["wheel"]}""", 3);
        Assert.That(rig.Took(), Is.EqualTo(new[] { Closed(1), Closed(2), Closed(3) }));
        Assert.That(rig.Said, Is.EqualTo(new[] { ServerWindowSay.NeedsNewerClient }));
        rig.Asked(window: 4);
        rig.Open("{}", 4, 2);
        Assert.That(rig.Took(), Is.EqualTo(new[] { Closed(4) }));
        Assert.That(rig.State.Shown, Is.Null);
    }

    [Test]
    public void LeavingTheFieldClosesWithoutAWord()
    {
        var rig = new Rig();
        rig.Asked();
        rig.Open(Board, 2);
        rig.State.Ask("top");
        rig.Took();
        rig.State.FieldLeft();
        Assert.That((rig.State.Shown, rig.State.Notice, rig.Sent.Count), Is.EqualTo(((HeldWindow) null, (HeldWindow) null, 0)));
        rig.State.Ask("top");
        Assert.That(rig.Took(), Is.EqualTo(new[] { new ServerWindowAsk(3, "top") }), "the acts of a connection only count up");
        rig.State.Connected(ExtensionSet.Of(ServerExtension.ServerWindows));
        rig.Offer("""{"entries":[{"id":"top","title":"Ranking"}]}""");
        rig.Took();
        rig.State.Ask("top");
        Assert.That(rig.Took(), Is.EqualTo(new[] { new ServerWindowAsk(1, "top") }));
    }

    /// <summary>Damaged and hostile bodies: whatever comes, nothing is thrown, and what is shown obeys the page.</summary>
    [Test]
    public void DamagedBodiesNeverThrow()
    {
        var random = new Random(1796);
        var windows = ServerWindowReaderTests.PageWindows().Append(Board).Select(Encoding.UTF8.GetBytes).ToArray();
        var changes = NotFitting.Append("""{"set":[{"id":"goals/hunt","value":4,"button":{"id":"claim","text":"Claim"}}],"remove":["info"],"add":[{"to":"goals","at":1,"row":{"id":"z","text":{"item":5}}}]}""").Select(Encoding.UTF8.GetBytes).ToArray();
        var fitting = """{"set":[{"id":"goals/hunt","value":5,"text":"b"},{"id":"foot","buttons":[{"id":"next","text":"On"}]}]}"""u8.ToArray();
        string[] tokens = ["{", "}", "[", "]", ",", ":", "null", "true", "-1", "1e9", "9999999999999999999", "\"id\"", "\"\"", "\"part\"", "\"rows\"", "\\u202e", "\\ud800", "\"foot\"", "\"window\"", "\"goals\""];
        byte[] Damaged(byte[] from)
        {
            var b = from.ToList();
            for (int n = random.Next(4); n > 0 && b.Count > 1; n--)
            {
                int at = random.Next(b.Count);
                switch (random.Next(4))
                {
                    case 0: b[at] = (byte) random.Next(256); break;
                    case 1: b.RemoveRange(at, random.Next(Math.Min(20, b.Count - at))); break;
                    case 2: b.InsertRange(at, Encoding.UTF8.GetBytes(tokens[random.Next(tokens.Length)])); break;
                    default: b.InsertRange(at, b.GetRange(random.Next(b.Count / 2), random.Next(Math.Min(60, b.Count / 2)))); break;
                }
            }
            return b.ToArray();
        }
        var rig = new Rig();
        int shown = 0, changed = 0;
        for (uint i = 1; i <= 20000; i++)
        {
            rig.Now += ServerWindowState.NoticesIn / ServerWindowState.NoticesMost;      // so that no notice is one too many
            rig.State.NpcTalked();
            rig.State.Take(new ServerWindowMessage.Open(i, 1, (ServerWindowCause) random.Next(4), 0, Damaged(random.Next(2) == 0 ? windows[^1] : windows[random.Next(windows.Length)])));
            rig.State.TakeNotice();
            if (rig.State.Shown?.Number == i) shown++;
            for (int n = 0; n < 3 && rig.State.Shown is { } w; n++)
            {
                uint r = w.Revision + 1;
                rig.State.Take(new ServerWindowMessage.Change(w.Number, r, random.Next(2) == 0 ? fitting : Damaged(changes[random.Next(changes.Length)])));
                if (w.Revision == r) changed++;
                foreach (var part in w.Now.All)
                    if (part is ServerPart.List list) foreach (var row in list.Rows) if (row.Button is { } b) rig.State.Press(part.Id, row.Id, b.Id);
                rig.State.Answer(random.Next(2) == 0);
                rig.State.Take(new ServerWindowMessage.Answer(w.Number, (uint) random.Next(9), true, Damaged("{\"text\":\"a\"}"u8.ToArray())));
                Assert.That(w.Now.Parts.Count, Is.LessThanOrEqualTo(WindowLimits.PartsEach));
            }
            rig.State.Tick();
            rig.Sent.Clear();
        }
        Assert.That((shown > 2000, changed > 1000), Is.EqualTo((true, true)), $"{shown} shown, {changed} changed: the damage must leave something to test");
    }
}
