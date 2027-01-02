using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>When a button of a server's window takes a press (<see cref="PressGate"/>), with the mouse and with a finger on a phone's page.</summary>
public partial class ServerWindowTests
{
    sealed partial class Rig
    {
        public GameAsks Asks;
        /// <summary>A box of the game, a trade or a purchase is on the screen.</summary>
        public bool GameBox;
        public bool OnScreen = true;

        void TakeGate()
        {
            Asks = new() { Open = () => GameBox };
            C.Gate = new(Asks);
            C.Drawn = () => OnScreen;
        }

        /// <summary>Time goes by in frames, as the player sees it.</summary>
        public void Wait(double seconds) => Hand.Run(seconds);

        /// <summary>A press on a button where it is, without waiting for anything; what it sent.</summary>
        public int Try(string of, string button)
        {
            int had = Sent.OfType<ServerWindowPress>().Count() + Boxes.Count;
            On($"button {of}/{button}", of, ServerPieceKind.Button, ServerSpot.Button, button: button);
            Tick();
            return Sent.OfType<ServerWindowPress>().Count() + Boxes.Count - had;
        }

        /// <summary>The server answers every press that is out, so that the same button takes another.</summary>
        public void AnswerAll()
        {
            foreach (var p in Sent.OfType<ServerWindowPress>().ToArray()) Answer(p.Act, true, "{}");
            Sent.Clear();
        }

        public int TryFoot(int i, string button)
        {
            int had = Sent.Count;
            Foot(i, button);
            return Sent.Count - had;
        }

        /// <summary>The press on its way down, something happens, and it goes up.</summary>
        public void While(string of, string button, Action what)
        {
            int index = 0;
            if (Pc != null) { var (row, piece) = Find(of, ServerPieceKind.Button, -1, button); index = ServerWindow.HitOf(ServerSpot.Button, row, piece).Index; }
            Hand.HoldWhile($"button {of}/{button}", ServerSpot.Button, index, what);
            Tick();
        }
    }

    const double Early = 0.4, Late = 0.6;

    const string Three = """
        {"title":"Board","parts":[{"part":"text","id":"t","text":"One line"},{"part":"list","id":"l","rows":[
          {"id":"a","title":"First","text":"Some text","value":1,"of":9,"button":{"id":"go","text":"Go"}},
          {"id":"b","title":"Second","button":{"id":"go","text":"Go"}},
          {"id":"c","title":"Third","button":{"id":"go","text":"Go","cost":{"mesos":5}}}]}],
         "foot":[{"id":"next","text":"Next"}]}
        """;

    static Rig Gated(bool phone, string json = Three)
    {
        var r = new Rig(phone, json, gated: true);
        r.Wait(1);
        return r;
    }

    [Test, GameData]
    public void AButtonThatJustCameTakesNoPress([Values] bool phone)
    {
        var r = new Rig(phone, Three, gated: true);
        Assert.That((r.Try("l/a", "go"), r.TryFoot(0, "next")), Is.EqualTo((0, 0)), "the window just opened");
        r.Wait(Late);
        Assert.That((r.Try("l/a", "go"), r.Try("l/b", "go"), r.TryFoot(0, "next")), Is.EqualTo((1, 1, 1)));
    }

    /// <summary>The pad's button is a press like any other: the half second after the window came, after a change, and a box of the game.</summary>
    [Test, GameData]
    public void ThePadWaitsAsTheMouseDoes()
    {
        var r = Gated(false);
        var (row, piece) = r.Find("l/a", ServerPieceKind.Button, -1, "go");
        var f = PadWalk.On((IPadWindow) r.Hand.PcHost);
        int Confirm(int kind, int index)
        {
            Assert.That(f.StandOn(kind, index), Is.True);
            f.Act(PadAct.Confirm);
            r.Tick();
            int sent = r.Sent.OfType<ServerWindowPress>().Count();
            r.AnswerAll();
            return sent;
        }
        int Button() => Confirm((int) ServerSpot.Button, ServerWindow.HitOf(ServerSpot.Button, row, piece).Index);
        int Foot() => Confirm((int) ServerSpot.Foot, 0);
        Assert.That((Button(), Foot()), Is.EqualTo((1, 1)));
        r.Wait(2);
        r.Change(2, """{"set":[{"id":"l/a","button":{"id":"go","text":"Give"}}]}""");
        r.Wait(Early);
        Assert.That((Button(), Foot()), Is.EqualTo((0, 1)), "the one that changed waits, the other stands as it did");
        r.Wait(Late);
        Assert.That(Button(), Is.EqualTo(1));
        r.GameBox = true;
        r.Wait(2);
        Assert.That((Button(), Foot()), Is.EqualTo((0, 0)), "a box of the game asks");
        r.GameBox = false;
        r.Wait(Early);
        Assert.That((Button(), Foot()), Is.EqualTo((0, 0)), "and has just gone");
        r.Wait(Late);
        Assert.That((Button(), Foot()), Is.EqualTo((1, 1)));
    }

    /// <summary>A pad's button held or hammered: five a second at most, as by every other way.</summary>
    [Test, GameData]
    public void ThePadSendsFiveASecondAtMost()
    {
        var r = Gated(false);
        var f = PadWalk.On((IPadWindow) r.Hand.PcHost);
        int sent = 0;
        for (int i = 0; i < 40; i++)
        {
            Assert.That(f.StandOn((int) ServerSpot.Foot, 0), Is.True);
            f.Act(PadAct.Confirm);
            r.Tick();
            sent += r.Sent.OfType<ServerWindowPress>().Count();
            r.AnswerAll();
        }
        Assert.That(sent, Is.EqualTo(ServerBlockLimits.PressesPerSecond));
    }

    static readonly string[] Changes =
    [
        """{"set":[{"id":"l/a","button":{"id":"go","text":"Give"}}]}""",
        """{"set":[{"id":"l/a","button":{"id":"go","text":"Go","cost":{"mesos":5}}}]}""",
        """{"set":[{"id":"l/a","button":{"id":"go","text":"Go","ask":"Really?"}}]}""",
        """{"set":[{"id":"l/a","title":"Another"}]}""",
        """{"set":[{"id":"l/a","picture":{"sign":"quest"}}]}""",
        """{"add":[{"to":"l","at":0,"row":{"id":"n","title":"New","button":{"id":"go","text":"Go"}}}]}""",
    ];

    /// <summary>The text, the price, the question, the row's title and picture, and the place: each is another button to the player.</summary>
    [Test, GameData]
    public void AButtonThatChangedOrMovedTakesNoPress([Values] bool phone, [Range(0, 5)] int change)
    {
        var r = Gated(phone);
        r.Change(2, Changes[change]);
        r.Wait(Early);
        Assert.That(r.Try("l/a", "go"), Is.Zero);
        r.Wait(Late);
        Assert.That(r.Try("l/a", "go"), Is.EqualTo(1));
    }

    /// <summary>Another item, or another number of it, in the same place: nothing moves, but what the button gives is another thing.</summary>
    [Test, GameData]
    public void AButtonWhoseRowShowsOtherItemsTakesNoPress([Values] bool phone, [Values("20000027,\"rank\":1,\"count\":3", "20000028,\"rank\":1,\"count\":2")] string other)
    {
        static string Items(string item) => $$"""{"set":[{"id":"l/a","items":[{"item":{{item}}}]}]}""";
        var r = Gated(phone);
        r.Change(2, Items("20000027,\"rank\":1,\"count\":2"));
        r.Hand.Page?.Settle();
        r.Wait(2);
        r.Change(3, Items(other));
        r.Wait(Early);
        Assert.That(r.Try("l/a", "go"), Is.Zero);
        r.Wait(Late);
        Assert.That(r.Try("l/a", "go"), Is.EqualTo(1));
    }

    [Test, GameData]
    public void ARowThatOnlyCountsKeepsItsButton([Values] bool phone)
    {
        var r = Gated(phone);
        r.Change(2, """{"set":[{"id":"l/a","value":2}]}""");
        Assert.That(r.Try("l/a", "go"), Is.EqualTo(1));
    }

    [Test, GameData]
    public void OnlyWhatChangedWaits([Values] bool phone)
    {
        var r = Gated(phone);
        r.Change(2, """{"set":[{"id":"l/b","button":{"id":"go","text":"Give"}}]}""");
        Assert.That((r.Try("l/a", "go"), r.Try("l/b", "go")), Is.EqualTo((1, 0)));
    }

    [Test, GameData]
    public void APressThatBeganBeforeTheChangeIsNone([Values] bool phone)
    {
        var r = Gated(phone);
        r.While("l/a", "go", () => { r.Change(2, Changes[1]); r.Wait(0.3); });
        r.Wait(Late);
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 0)));
        if (phone) return;      // a finger that rests so long is no tap at all
        r.While("l/b", "go", () => { r.Change(3, """{"set":[{"id":"l/b","button":{"id":"go","text":"Give"}}]}"""); r.Wait(2); });
        Assert.That(r.Sent, Is.Empty, "however long it is held");
    }

    /// <summary>The window was there first and is old; then the game asks over it. What is pressed while it asks, or in the half second after, is
    /// none, nor what began then.</summary>
    [Test, GameData]
    public void TheWindowFirstTheQuestionAfter([Values] bool phone)
    {
        var r = Gated(phone);
        r.Wait(5);
        r.While("l/a", "go", () => { r.GameBox = true; r.Wait(0.1); });
        Assert.That(r.Sent, Is.Empty, "it came while the press was on its way");
        r.Wait(2);
        Assert.That((r.Try("l/a", "go"), r.TryFoot(0, "next"), r.Try("l/c", "go")), Is.EqualTo((0, 0, 0)), "nothing while it stands");
        r.While("l/b", "go", () => { r.GameBox = false; r.Wait(0.1); });
        Assert.That(r.Sent, Is.Empty, "the press began while it stood");
        r.Wait(Early - 0.1);
        Assert.That((r.Try("l/a", "go"), r.TryFoot(0, "next")), Is.EqualTo((0, 0)), "it went just now");
        r.Wait(Late);
        Assert.That((r.Try("l/a", "go"), r.TryFoot(0, "next")), Is.EqualTo((1, 1)));
    }

    /// <summary>The question before a web address is a message box of the game, and so holds a server's window still as every other does.</summary>
    [Test, GameData, NonParallelizable]
    public void TheQuestionBeforeAWebAddressIsTheGameAsking([Values] bool phone)
    {
        var common = MessageBoxData.CommonByKey;
        var (h, _) = MessageBoxTests.Load();
        try
        {
            var r = Gated(phone);
            r.Asks.Open = () => !MessageBoxQueue.IsIdle && !r.C.Asks(MessageBoxQueue.Current());
            r.Wait(Late);
            MessageBoxData box = null;
            var urls = new List<string>();
            var questions = new WebQuestions
            {
                Show = ask =>
                {
                    MessageBoxQueue.Show(box = WebQuestionBox.Make(ask));
                    return MessageBoxQueue.Current() == box;
                },
            };
            questions.May("https://guide.example/a", WebReason.Server, urls.Add);
            Assert.That((MessageBoxQueue.Current(), MessageBoxQueue.IsIdle), Is.EqualTo((box, false)));
            r.Wait(2);
            Assert.That((r.Try("l/a", "go"), r.TryFoot(0, "next"), r.Try("l/c", "go")), Is.EqualTo((0, 0, 0)), "nothing while it stands");
            MessageBoxQueue.Withdraw(box);
            for (int i = 0; i < 60 && !MessageBoxQueue.IsIdle; i++) h.Player.Tick();
            Assert.That((MessageBoxQueue.IsIdle, urls.Count), Is.EqualTo((true, 0)));
            r.Wait(Early);
            Assert.That((r.Try("l/a", "go"), r.TryFoot(0, "next")), Is.EqualTo((0, 0)), "it went just now");
            r.Wait(Late);
            Assert.That((r.Try("l/a", "go"), r.TryFoot(0, "next")), Is.EqualTo((1, 1)));
        }
        finally
        {
            MessageBoxQueue.Clear(0);
            MessageBoxQueue.Layer = null;   // parallel-ok: the test is [NonParallelizable]
            MessageBoxData.CommonByKey = common;   // parallel-ok: the test is [NonParallelizable]
            MessageBoxData.ClearModalessPosition();
            KeyInput.ReleaseAll();
        }
    }

    [Test, GameData]
    public void AWindowThatWasPutAwayIsNewAgain([Values] bool phone)
    {
        var r = Gated(phone);
        r.OnScreen = false;
        r.Wait(1);
        Assert.That(r.Try("l/a", "go"), Is.Zero, "behind a scene");
        r.OnScreen = true;
        r.Wait(Early);
        Assert.That(r.Try("l/a", "go"), Is.Zero);
        r.Wait(Late);
        Assert.That(r.Try("l/a", "go"), Is.EqualTo(1));
    }

    [Test, GameData]
    public void AnotherTabIsNew([Values] bool phone)
    {
        var r = Gated(phone, Full);
        r.Tab(1);
        r.Wait(Early);
        Assert.That(r.Try("shop/tea", "buy"), Is.Zero);
        r.Wait(Late + 1);
        Assert.That(r.Try("shop/tea", "buy"), Is.EqualTo(1));
    }

    [Test, GameData]
    public void AListThatScrolledMovedItsButtons([Values] bool phone)
    {
        string rows = string.Join(",", Enumerable.Range(0, 40).Select(i => $$"""{"id":"r{{i}}","title":"Row {{i}}","button":{"id":"go","text":"Go"} }"""));
        var r = Gated(phone, $$"""{"title":"Long","parts":[{"part":"list","id":"l","rows":[{{rows}}]}]}""");
        Assert.That(r.Try("l/r39", "go"), Is.Zero, "the list goes to the row and the press comes with it");
        r.Wait(Late + 1);
        Assert.That(r.Try("l/r39", "go"), Is.EqualTo(1));
        Assert.That(r.Try("l/r0", "go"), Is.Zero);
    }

    [Test, GameData]
    public void AtMostFivePressesASecond([Values] bool phone)
    {
        string rows = string.Join(",", Enumerable.Range(0, 7).Select(i => $$"""{"id":"r{{i}}","title":"R","button":{"id":"go","text":"Go"} }"""));
        var r = Gated(phone, $$"""{"title":"Many","parts":[{"part":"list","id":"l","rows":[{{rows}}]}]}""");
        var where = Enumerable.Range(0, r.Column.Blocks.Count).Where(i => r.Column.Blocks[i].Row is { Length: > 0 }).Select(i => r.Column.Blocks[i].Row).Distinct().ToList();
        Assert.That(where, Has.Count.EqualTo(7));
        Assert.That(where.Sum(row => r.Try("l/" + row, "go")), Is.EqualTo(5));
        r.Wait(1.1);
        Assert.That(where.Sum(row => r.Try("l/" + row, "go")), Is.EqualTo(2), "the two that did not go");
    }

    /// <summary>The second half of a double click does not say yes to a question its first half brought, and no is always taken.</summary>
    [Test, GameData]
    public void AYesIsAPressToo([Values] bool phone)
    {
        var r = Gated(phone);
        Assert.That(r.Try("l/c", "go"), Is.EqualTo(1), "the price asks");
        Assert.That(r.Boxes[0].Callback(0, r.Boxes[0]), Is.False, "the box stays");
        r.Wait(Early);
        Assert.That(r.Boxes[0].Callback(0, r.Boxes[0]), Is.False);
        r.Wait(Late);
        r.GameBox = true;
        Assert.That(r.Boxes[0].Callback(0, r.Boxes[0]), Is.False, "the game asks something itself");
        r.GameBox = false;
        r.Wait(Late);
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.Boxes[0].Callback(0, r.Boxes[0]), Is.True);
        Assert.That(r.Pressed().Row, Is.EqualTo("c"));
    }

    [Test, GameData]
    public void ANoIsTakenAtOnce([Values] bool phone)
    {
        var r = Gated(phone);
        r.Try("l/c", "go");
        Assert.That(r.Boxes[0].Callback(1, r.Boxes[0]), Is.True);
        r.Tick();
        Assert.That((r.Sent.Count, r.State.Shown.Question), Is.EqualTo((0, (ServerQuestion) null)));
    }

    /// <summary>The client puts a window higher when it grew past the stage's end: its foot stands somewhere else now.</summary>
    [Test, GameData]
    public void AWindowOnAnotherStageIsNew()
    {
        var r = Gated(false);
        r.Hand.Stage(1280, 720);
        Assert.That(r.TryFoot(0, "next"), Is.Zero);
        r.Wait(Late);
        Assert.That(r.TryFoot(0, "next"), Is.EqualTo(1));
    }

    /// <summary>The line of an answer lies over the last rows of the drawn window; what it covered is new when it goes.</summary>
    [Test, GameData]
    public void WhatTheAnswersLineCoveredIsNew()
    {
        string rows = string.Join(",", Enumerable.Range(0, 40).Select(i => $$"""{"id":"r{{i}}","title":"Row {{i}}","button":{"id":"go","text":"Go"} }"""));
        var r = Gated(false, $$"""{"title":"Long","parts":[{"part":"list","id":"l","rows":[{{rows}}]}]}""");
        r.Try("l/r0", "go");
        r.Answer(r.Pressed().Act, true, $$"""{"text":"{{string.Join(' ', Enumerable.Repeat("Good.", 40))}}"}""");
        r.Wait(1);
        var (w, line) = (r.Pc, r.Pc.LineBox);
        Assert.That(line.H, Is.Positive);
        int under = Enumerable.Range(w.List.First, w.List.End - w.List.First).Last(i => w.List.YOf(i) + w.Column.Blocks[i].Height <= w.List.Y + w.List.Height);
        string row = "l/" + w.Column.Blocks[under].Row;
        double at = w.List.YOf(under);
        var button = w.Column.Blocks[under].Pieces.Single(p => p.Kind == ServerPieceKind.Button);
        Assert.That(at + button.Y + button.H, Is.GreaterThan(line.Y), "the line lies over its button");
        r.Later(ServerWindowState.LineStands);
        Assert.That((w.LineBox.H, w.List.YOf(under)), Is.EqualTo((0d, at)));
        Assert.That((r.Try(row, "go"), w.List.YOf(under)), Is.EqualTo((0, at)));
        r.Wait(Late);
        Assert.That(r.Try(row, "go"), Is.EqualTo(1));
    }

    [Test, GameData]
    public void TheServersNameStandsBesideTheClientsLine([Values] bool phone)
    {
        string name = "Our server";
        var r = new Rig(phone, Three);
        r.Hand.Words[ServerWindowView.FromKey.TrimStart('$')] = "From the server";
        r.C.Server = () => name;
        r.View.Server = () => name;
        Assert.That(r.View.From, Is.EqualTo("From the server: Our server"));
        r.Press("l/c", "go");
        Assert.That(r.Boxes[0].Msg, Does.StartWith($"<font color='{ServerWindowDialogController.FromColor}'>From the server: Our server</font>"));
        name = "<b>x</b>";
        Assert.That(r.C.QuestionText(r.State.Shown.Question), Does.StartWith($"<font color='{ServerWindowDialogController.FromColor}'>From the server: &lt;b&gt;x&lt;/b&gt;</font>"));
        foreach (string bad in new[] { "", null, "a\u200Bb", "a\nb", "\u202Eabc", "a\uE000" })
        {
            name = bad;
            Assert.That(r.View.From, Is.EqualTo("From the server"), "a name that hides something is not shown");
        }
    }

    /// <summary>Nothing of the rule costs memory while the window rests.</summary>
    [Test, GameData]
    public void TheRuleRestsForNothing([Values] bool phone)
    {
        var r = Gated(phone);
        void Frames() { for (int i = 0; i < 100; i++) { r.Now += 1 / 60.0; r.Asks.Frame(r.Now); r.C.Tick(); } }
        Frames();
        Assert.That(Alloc.Least(Frames), Is.Zero);
    }
}
