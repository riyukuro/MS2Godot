using System.Text;
using System.Text.Json.Nodes;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The window a server describes, with a mouse and for fingers: every kind of part, what a press sends, and what the server changes.</summary>
[DataFixture]
public partial class ServerWindowTests
{
    const int AnItem = 20000021, Another = 13000001, AnNpc = 11003520;

    internal sealed partial class Rig
    {
        public double Now = 100;
        public readonly List<IOutPacket> Sent = [];
        public readonly List<MessageBoxData> Boxes = [];
        public bool BoxStands = true;
        public readonly ServerWindowState State;
        public readonly ServerWindowDialogController C;
        public readonly ProgressHand Hand;
        public ServerWindow Pc => (ServerWindow) Hand.Pc;
        public ServerWindowView View => C.Native;
        public ServerWindowColumn Column => Pc != null ? Pc.Column : ((PhoneServerWindow) Hand.Page).Column;

        public Rig(bool phone, string json, PhoneScreen? screen = null, double text = 1, Func<IReadOnlyList<int>, Task> prefetch = null, IPhoneInk letters = null, bool gated = false)
        {
            State = new(Sent.Add, () => "en", () => Now) { Covered = () => false, Engaged = () => false };
            State.Connected(ExtensionSet.Of(ServerExtension.ServerWindows));
            State.Take(new ServerWindowMessage.Offer(1, Encoding.UTF8.GetBytes("""{"entries":[{"id":"board","title":"Event board"}]}""")));
            State.Ask("board");
            State.Take(new ServerWindowMessage.Open(1, 1, ServerWindowCause.Act, Sent.OfType<ServerWindowAsk>().Last().Act, Encoding.UTF8.GetBytes(json)));
            Assert.That(State.Shown, Is.Not.Null, "the description is good: " + State.TakeTrouble());
            Sent.Clear();
            var data = ProgressData.Of;
            C = new()
            {
                State = State, Names = new ServerWindowNames(data.Tables), ShowBox = Boxes.Add, QuestionStands = _ => BoxStands, Npcs = data.Npcs, Reads = prefetch == null ? null : new(data.Tables, prefetch),
            };
            if (gated) TakeGate();
            Hand = new(C, data.Model(60), phone, () => { var h = new ServerWindowHost(C); ((ServerWindow) h.Window).Measure(new ServerWindowLayoutTests.Ink()); return (h, h.Window); },
                kit => { var page = new PhoneServerWindow(letters == null ? kit : new PhoneKit(kit.M, letters)); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); }, screen, text);
            Hand.Each = Tick;
            Tick();
        }

        public void Tick() { Asks?.Frame(Now + (Hand?.Now ?? 0)); State.Tick(); C.Reads?.Follow(State.Shown, State.Notice); C.Tick(); }
        public void Later(double seconds) { Now += seconds; Tick(); Hand.Page?.Settle(); }
        public void Change(uint revision, string json) { State.Take(new ServerWindowMessage.Change(1, revision, Encoding.UTF8.GetBytes(json))); Tick(); }
        public void Answer(uint act, bool done, string json) { State.Take(new ServerWindowMessage.Answer(1, act, done, Encoding.UTF8.GetBytes(json))); Tick(); }

        public (int Row, int Piece) Find(string of, ServerPieceKind kind, int index, string button)
        {
            var blocks = Column.Blocks;
            for (int i = 0; i < blocks.Count; i++)
                if (blocks[i].Part != null && (kind == ServerPieceKind.Option || blocks[i].Row.Length == 0 ? blocks[i].Part : blocks[i].Part + "/" + blocks[i].Row) == of)
                    for (int j = 0; j < blocks[i].Pieces.Count; j++)
                        if (blocks[i].Pieces[j] is var p && p.Kind == kind && (button == null || p.Button == button) && (index < 0 || p.Index == index)) return (i, j);
            Assert.Fail($"{kind} of {of}");
            return default;
        }

        void On(string phone, string of, ServerPieceKind kind, ServerSpot spot, int index = -1, string button = null)
        {
            if (Pc == null) { Hand.Tap(phone); return; }
            var (row, piece) = Find(of, kind, index, button);
            Pc.List.Show(row, Column.Blocks[row].Height);
            Pc.MarkAll();
            Hand.Click(spot, ServerWindow.HitOf(spot, row, piece).Index);
        }

        /// <summary>A phone takes a second tap at the same place only after a while.</summary>
        void Rested() { if (Pc == null) Hand.Run(1); }

        /// <summary>One press on a button, by the way a player has.</summary>
        public void Press(string of, string button) { Rested(); On($"button {of}/{button}", of, ServerPieceKind.Button, ServerSpot.Button, button: button); Tick(); }
        public void Foot(int i, string button) { if (Pc != null) Hand.Click(ServerSpot.Foot, i); else Hand.Tap("foot " + button); Tick(); }
        public void Tab(int i) { if (Pc != null) Hand.Click(ServerSpot.Tab, i); else Hand.Tap("tab " + i); Tick(); }
        public void Field(string of) { Rested(); On("choice " + of, of, ServerPieceKind.Field, ServerSpot.Field); Tick(); }
        public void Option(string of, int i) { On($"option {of} {i}", of, ServerPieceKind.Option, ServerSpot.Option, i); Tick(); }
        public void Step(string of, bool more) { On((more ? "more " : "less ") + of, of, more ? ServerPieceKind.More : ServerPieceKind.Less, more ? ServerSpot.More : ServerSpot.Less); Tick(); }

        public long Value(string part) => View.Held.Now.Entries.First(e => e.Id == part) switch { ServerPart.Number n => View.Held.ValueOf(n), ServerPart.Choice c => View.Held.ValueOf(c), _ => -1 };

        /// <summary>The one press that was sent since the last time.</summary>
        public ServerWindowPress Pressed()
        {
            Assert.That(Sent, Has.Count.EqualTo(1));
            var p = (ServerWindowPress) Sent[0];
            Sent.Clear();
            return p;
        }

        /// <summary>All that the window says now, in the drawn window's column or on the page.</summary>
        public string Says() => Pc == null ? Hand.Says() : string.Join("\n", Column.Blocks.SelectMany(b => b.Pieces).Select(p => p.Text).Where(t => t != null).Append(View.Line).Append(View.Warning).Append(View.Title));
        public string Clocks() => string.Join(" ", Enumerable.Range(0, Column.Blocks.Count).SelectMany(i => Column.Blocks[i].Pieces.Where(p => p.Kind == ServerPieceKind.Time).Select(p => ServerWindowLayout.Clock(Column.Left(View, i, p)))));
    }

    internal static readonly string Full = $$"""
        {"title":"Event board","tabs":[{"id":"one","title":"Today","parts":[
          {"part":"text","id":"info","text":"Goals of the day","style":"heading"},
          {"part":"picture","id":"face","picture":{"npc":{{AnNpc}} } },
          {"part":"bar","id":"all","text":"All goals","value":1,"of":3},
          {"part":"countdown","id":"ends","text":"Ends in","seconds":90,"over":"It is over"},
          {"part":"items","id":"prizes","items":[{"item":{{AnItem}},"count":3},{"item":{{Another}} }]},
          {"part":"buttons","id":"more","buttons":[{"id":"help","text":"Help"},{"id":"odd","text":"Odd","on":false}]},
          {"part":"list","id":"goals","rows":[
            {"id":"hunt","picture":{"sign":"quest"},"title":"Hunt","text":"Defeat ten","value":3,"of":10,"seconds":60,"items":[{"item":{{AnItem}} }],"button":{"id":"claim","text":"Claim","on":false,"why":"Not done yet"} },
            {"id":"dive","picture":{"sign":"done"},"title":"Dive","value":1,"of":1,"mark":true,"button":{"id":"claim","text":"Claim"} }]},
          {"part":"table","id":"best","columns":[{"title":"Name"},{"title":"Points","side":"right"}],"rows":[
            {"id":"a","cells":["First","90"]},{"id":"b","cells":["A name that is far too long for the column it stands in, whatever its size is on the screen","80"],"mark":true}]}]},
         {"id":"two","title":"Shop","parts":[
          {"part":"number","id":"n","text":"Amount","min":1,"max":99,"value":1},
          {"part":"choice","id":"c","text":"Colour","value":"b","options":[{"id":"a","text":"Red"},{"id":"b","text":"Blue"},{"id":"g","text":"Green"}]},
          {"part":"list","id":"shop","rows":[{"id":"cake","title":"Cake","button":{"id":"buy","text":"Buy","cost":{"mesos":20,"times":"n"} } },
            {"id":"tea","title":"Tea","button":{"id":"buy","text":"Buy","ask":"Really <b>tea</b>?"} }]}]}],
         "foot":[{"id":"next","text":"Next"},{"id":"shut","text":"Shut","on":false,"why":"Later"}]}
        """;

    [Test, GameData]
    public void EveryKindOfPartIsShown([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        string says = r.Says();
        foreach (string s in new[] { "Goals of the day", "All goals", "Hunt", "Defeat ten", "Dive", "First", "90" }) Assert.That(says, Does.Contain(s));
        Assert.That(r.Clocks(), Is.EqualTo("1:30 1:00"));
        Assert.That(r.View.Title, Is.EqualTo("Event board"));
        var pieces = r.Column.Blocks.SelectMany(b => b.Pieces).ToArray();
        Assert.That(pieces.Where(p => p.Kind == ServerPieceKind.Picture).Select(p => r.View.PictureOf(p.Picture)).ToArray(), Has.Length.EqualTo(3).And.All.Not.Null.And.All.Not.Empty);
        var slots = pieces.Where(p => p.Kind == ServerPieceKind.Slot).Select(p => r.View.SlotOf(p.Item)).ToArray();
        Assert.That(slots, Has.Length.EqualTo(3).And.All.Not.Null);
        r.Tab(1);
        Assert.That(r.Says(), Does.Contain("Amount").And.Contain("Blue").And.Contain("Cake"));
        Assert.That(r.Sent, Is.Empty, "looking tells the server nothing");
    }

    [Test, GameData]
    public void OnePressSendsOnce([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.Press("goals/dive", "claim");
        r.Press("goals/dive", "claim");
        var p = r.Pressed();
        Assert.That((p.Window, p.Revision, p.Part, p.Row, p.Button), Is.EqualTo((1u, 1u, "goals", "dive", "claim")));
        r.Answer(p.Act, true, """{"text":"Have fun"}""");
        Assert.That(r.Says(), Does.Contain("Have fun"));
        Assert.That(r.View.LineIsGood, Is.True);
        r.Foot(0, "next");
        p = r.Pressed();
        Assert.That((p.Part, p.Row, p.Button), Is.EqualTo((WindowDescription.FootName, "", "next")));
        r.Later(ServerWindowState.LineStands + 1);
        Assert.That(r.View.Line, Is.Empty);
        r.Later(ServerWindowState.AnswerWait);
        r.Press("more", "help");
        p = r.Pressed();
        Assert.That((p.Part, p.Row, p.Button), Is.EqualTo(("more", "", "help")));
    }

    [Test, GameData]
    public void AButtonThatIsOffSaysWhy([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.Press("goals/hunt", "claim");
        Assert.That(r.Says(), Does.Contain("Not done yet"));
        Assert.That(r.Sent, Is.Empty);
        r.Later(ServerWindowState.LineStands + 1);
        if (phone) r.Hand.Run(4);
        // one without a reason only does nothing: on the drawn window its place takes no press
        if (phone) r.Press("more", "odd");
        Assert.That(r.View.Line, Is.Empty);
        r.Foot(1, "shut");
        Assert.That(r.Says(), Does.Contain("Later"));
        Assert.That(r.Sent, Is.Empty);
    }

    [Test, GameData]
    public void AQuestionComesBeforeThePress([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.Tab(1);
        r.Press("shop/tea", "buy");
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 1)));
        Assert.That(r.Boxes[0].Msg, Does.StartWith($"<font color='{ServerWindowDialogController.FromColor}'>").And.Contain("Really &lt;b&gt;tea&lt;/b&gt;?"), "a server writes no markup");
        r.Boxes[0].Callback(1, r.Boxes[0]);
        r.Tick();
        Assert.That(r.Sent, Is.Empty, "no");
        r.Press("shop/tea", "buy");
        r.Boxes[1].Callback(0, r.Boxes[1]);
        r.Boxes[1].Callback(0, r.Boxes[1]);
        r.Tick();
        Assert.That(r.Pressed().Row, Is.EqualTo("tea"));
    }

    [Test, GameData]
    public void TheQuestionNamesAmountAndTotal([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.Hand.Words["s_ms2godot_server_window_cost_times"] = "{0} x {1} = {2}";
        r.Hand.Words["s_ms2godot_say_n0_mesos"] = "{0} mesos";
        r.Tab(1);
        r.Step("n", true);
        r.Step("n", true);
        Assert.That(r.Value("n"), Is.EqualTo(3));
        r.Press("shop/cake", "buy");
        Assert.That(r.Boxes.Single().Msg.Split('\n')[1], Is.EqualTo("3 x 20 mesos = 60 mesos"));
        r.Boxes[0].Callback(0, r.Boxes[0]);
        Assert.That(r.Pressed().Values, Is.EquivalentTo(new[] { ("n", 3), ("c", 1) }));
    }

    [Test, GameData]
    public void AQuestionThatVanishesIsANo([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.Tab(1);
        r.Press("shop/tea", "buy");
        r.BoxStands = false;
        r.Tick();
        Assert.That(r.State.Shown.Question, Is.Null);
        Assert.That(r.Sent, Is.Empty);
    }

    [Test, GameData]
    public void AChoiceOpensAndTakesOne([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.Tab(1);
        r.Field("c");
        Assert.That(r.View.IsOpen("c"), Is.True);
        r.Option("c", 2);
        Assert.That((r.View.IsOpen("c"), r.Value("c")), Is.EqualTo((false, 2L)));
        r.Field("c");
        Assert.That(r.C.EscapeKey(), Is.True);
        Assert.That((r.View.IsOpen("c"), r.C.IsClosed), Is.EqualTo((false, false)), "back closes the options first");
        r.Field("c");
        r.Field("c");
        Assert.That((r.View.IsOpen("c"), r.Value("c")), Is.EqualTo((false, 2L)), "a second press closes them");
        Assert.That(r.Sent, Is.Empty);
    }

    [Test, GameData]
    public void ANumberStaysInItsBounds([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.Tab(1);
        r.Step("n", false);
        Assert.That(r.Value("n"), Is.EqualTo(1));
        r.View.Slide("n", 1);
        Assert.That(r.Value("n"), Is.EqualTo(99));
        r.Step("n", true);
        Assert.That(r.Value("n"), Is.EqualTo(99));
        r.View.Slide("n", 0);
        Assert.That(r.Value("n"), Is.EqualTo(1));
    }

    [Test, GameData]
    public void TheClocksRunAndEnd([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.Hand.Redraws("a second went by", () => r.Later(1));
        Assert.That(r.Clocks(), Is.EqualTo("1:29 0:59"));
        if (phone) Assert.That(r.Hand.Says(), Does.Contain("1:29").And.Contain("0:59"));
        r.Later(100);
        Assert.That(r.Says(), Does.Contain("It is over").And.Not.Contain("0:59"));
        Assert.That(r.Sent, Is.Empty);
    }

    [Test, GameData]
    public void TheServerChangesTheOpenWindow([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.Hand.Redraws("progress", () => r.Change(2, """{"set":[{"id":"goals/hunt","value":10,"button":{"id":"claim","text":"Claim"}}],"remove":["goals/dive"]}"""));
        Assert.That(r.Says(), Does.Not.Contain("Dive"));
        r.Press("goals/hunt", "claim");
        var p = r.Pressed();
        Assert.That((p.Row, p.Revision), Is.EqualTo(("hunt", 2u)));
    }

    /// <summary>The button under a finger is another one when the finger leaves: nothing is pressed.</summary>
    [Test, GameData]
    public void AChangeUnderAHeldPressPressesNothingElse([Values] bool phone)
    {
        var r = new Rig(phone, """{"title":"T","parts":[{"part":"list","id":"l","rows":[{"id":"a","title":"A","button":{"id":"b","text":"B"}},{"id":"c","title":"C","button":{"id":"d","text":"D"}}]}]}""");
        int piece = r.Column.Blocks[0].Pieces.TakeWhile(p => p.Kind != ServerPieceKind.Button).Count();
        r.Hand.HoldWhile("button l/a/b", ServerSpot.Button, ServerWindow.HitOf(ServerSpot.Button, 0, piece).Index, () => { r.Change(2, """{"remove":["l/a"]}"""); r.Hand.Page?.Settle(); });
        r.Tick();
        Assert.That(r.Sent, Is.Empty);
    }

    [Test, GameData]
    public void ItemsAreReadBesideTheFrame([Values] bool phone)
    {
        var asked = new List<int>();
        var reading = new TaskCompletionSource();
        // an item no other test looks at
        int item = 0;
        var tables = ProgressData.Of.Tables;
        foreach (int id in new[] { 11300000, 11300010, 11400000, 11500000, 11700000, 12200000 }) if (item == 0 && !tables.Items.HasLoaded(id)) item = id;
        if (item == 0) Assert.Ignore("every item was read already");
        var r = new Rig(phone, $$"""{"title":"T","parts":[{"part":"items","id":"i","items":[{"item":{{item}} }]}]}""", prefetch: ids => { asked.AddRange(ids); return reading.Task; });
        r.Hand.Run(0.2);
        Assert.That(r.View.SlotOf(new(item, 0, 1)), Is.Null, "the drawing asks for the cell");
        r.Hand.Run(0.2);
        Assert.That(asked, Is.EqualTo(new[] { item }), "once");
        Assert.That(r.View.SlotOf(new(item, 0, 1)), Is.Null);
        reading.SetResult();
        r.Hand.Redraws("the data came", r.Tick);
        var cell = r.Column.Blocks.SelectMany(b => b.Pieces).First(p => p.Kind == ServerPieceKind.Slot);
        Assert.DoesNotThrow(() => r.View.SlotOf(cell.Item));
        Assert.That(asked, Has.Count.EqualTo(1));
    }

    /// <summary>The items of a window that opens by itself are read while its notice stands, and not once more when it opens.</summary>
    [Test, GameData]
    public void TheItemsOfANoticeAreReadBeforeTheWindowOpens()
    {
        const int none = 1888800001, other = 1777700001;       // no such item, and in files no other test reads: never there
        double now = 100;
        var state = new ServerWindowState(_ => { }, () => "en", () => now) { Covered = () => false, Engaged = () => false };
        ServerWindowFixture.Connect(state);
        void Open(uint window, int item) => state.Take(new ServerWindowMessage.Open(window, 1, ServerWindowCause.None, 0,
            Encoding.UTF8.GetBytes($$"""{"title":"T","notice":"N","parts":[{"part":"list","id":"l","rows":[{"id":"a","title":"A","picture":{"item":{{item}} },"items":[{"item":{{item}} }]}]}]}""")));
        var asked = new List<int[]>();
        var reading = new TaskCompletionSource();
        var reads = new ServerItemReads(ProgressData.Of.Tables, ids => { asked.Add([.. ids]); return reading.Task; });
        void Frame() { now += .1; state.Tick(); reads.Follow(state.Shown, state.Notice); }
        Open(1, none);
        Assert.That((state.Notice != null, state.Shown), Is.EqualTo((true, (HeldWindow) null)), state.TakeTrouble());
        Frame(); Frame();
        Assert.That(asked, Is.EqualTo(new[] { new[] { none } }), "while the notice stands, once");
        Assert.That((reads.Has(none), reads.Ended()), Is.EqualTo((false, false)));
        reading.SetResult();
        state.TakeNotice();
        Frame();
        Assert.That((reads.Has(none), asked.Count), Is.EqualTo((true, 1)), "the window opens with it");
        Assert.That((reads.Ended(), reads.Ended()), Is.EqualTo((true, false)), "said once");
        reading = new();
        Open(2, other);
        Frame(); Frame();
        Assert.That(asked[^1], Is.EqualTo(new[] { other }), "a notice over an open window too");
        Assert.That((asked.Count, state.Shown?.Number, reads.Has(other)), Is.EqualTo((2, 1u, false)));
    }

    [Test, GameData]
    public void WhatDoesNotExistLeavesItsPlaceEmpty([Values] bool phone)
    {
        var r = new Rig(phone, """
            {"title":"T","parts":[{"part":"picture","id":"p","picture":{"npc":1999999999}},{"part":"picture","id":"q","picture":{"item":1999999999}},
             {"part":"items","id":"i","items":[{"item":1999999999}]},{"part":"text","id":"t","text":{"item":1999999999}},{"part":"text","id":"u","text":"last"}]}
            """);
        r.Hand.Run(0.2);
        Assert.That(r.Says(), Does.Contain("last"));
    }

    [Test, GameData]
    public void ClosingTellsTheServerOnce([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.C.Close();
        r.Hand.Close();
        r.Tick();
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { new ServerWindowClosed(1) }));
        Assert.That(r.State.Shown, Is.Null);
    }

    [Test, GameData]
    public void TheServersCloseClosesIt([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.State.Take(new ServerWindowMessage.Close(1));
        r.Hand.Run(1);
        Assert.That(r.C.IsClosed, Is.True);
        Assert.That(r.Sent, Is.Empty, "the server knows");
    }

    [Test, GameData]
    public void TheOtherFormShowsTheSame([Values] bool phone)
    {
        var r = new Rig(phone, Full);
        r.Tab(1);
        r.Step("n", true);
        r.Hand.Switch(!phone, r.C.Keep);
        r.Tick();
        Assert.That((r.View.Tab, r.Value("n")), Is.EqualTo((1, 2L)));
        Assert.That(r.Sent, Is.Empty, "the server is not told of a closing");
        r.C.Close();
        r.Hand.Close();
        Assert.That(r.Sent, Has.Count.EqualTo(1), "this one is a closing");
    }

    static readonly PhoneScreen[] screens = BoardHand.Screens;

    [Test, GameData]
    public void EveryPartOfThePhonesPageFits([Values(0, 1, 2)] int screen, [Values(1, 1.5, 2)] double text)
    {
        var r = new Rig(true, Full, screens[screen], text);
        r.Hand.PartsFit("goals");
        r.Press("goals/hunt", "claim");
        r.Hand.PartsFit("a line");
        r.Tab(1);
        r.Hand.PartsFit("shop");
        r.Field("c");
        r.Hand.PartsFit("options");
    }

    /// <summary>The longest texts and the most things a description may have.</summary>
    static string Absurd()
    {
        string word = new('W', WindowLimits.LongText), few = new('W', WindowLimits.ShortText), many = string.Join(' ', Enumerable.Repeat("mmmm", 90));
        string rows = string.Join(",", Enumerable.Range(0, 45).Select(i => $$"""{"id":"r{{i}}","title":"{{(i % 2 == 0 ? word : many)}}","text":"{{many}}","value":999999999,"of":1000000000,"seconds":9999999,"button":{"id":"b","text":"{{few}}"} }"""));
        string buttons = string.Join(",", Enumerable.Range(0, WindowLimits.ButtonsEach).Select(i => $$"""{"id":"b{{i}}","text":"{{few}}"}"""));
        string columns = string.Join(",", Enumerable.Range(0, WindowLimits.Columns).Select(_ => $$"""{"title":"{{few}}"}""")), cells = string.Join(",", Enumerable.Repeat($"\"{word}\"", WindowLimits.Columns));
        string tabs = string.Join(",", Enumerable.Range(1, WindowLimits.Tabs - 1).Select(i => $$"""{"id":"t{{i}}","title":"{{few}}"}"""));
        string foot = string.Join(",", Enumerable.Range(0, WindowLimits.Foot).Select(i => $$"""{"id":"f{{i}}","text":"{{few}}"}"""));
        return $$"""
            {"title":"{{few}}","tabs":[{"id":"t0","title":"{{few}}","parts":[{"part":"text","id":"t","text":"{{word}}"},{"part":"buttons","id":"bs","buttons":[{{buttons}}]},
             {"part":"choice","id":"c","text":"{{many}}","options":[{"id":"a","text":"{{word}}"},{"id":"b","text":"{{many}}"}]},{"part":"number","id":"n","text":"{{word}}","min":0,"max":2000000000,"value":7},
             {"part":"bar","id":"b","text":"{{word}}","value":5,"of":3},{"part":"countdown","id":"d","text":"{{word}}","seconds":9999999},
             {"part":"table","id":"tb","columns":[{{columns}}],"rows":[{"id":"x","cells":[{{cells}}]}]},{"part":"list","id":"l","rows":[{{rows}}]}]},{{tabs}}],"foot":[{{foot}}]}
            """;
    }

    [Test, GameData]
    public void AbsurdTextsStayInside([Values(0, 1, 2)] int screen, [Values(1, 2)] double text)
    {
        var r = new Rig(true, Absurd(), screens[screen], text);
        r.Hand.PartsFit("absurd");
        r.Hand.DragList(r.Hand.Page.Areas.First(a => a.Name == "main"), 1500, 30);
        r.Hand.PartsFit("further down");
    }

    [Test, GameData]
    public void AbsurdTextsStayInTheDrawnWindow()
    {
        var r = new Rig(false, Absurd());
        foreach (var b in r.Column.Blocks)
            foreach (var p in b.Pieces)
                Assert.That(p.X >= 0 && p.Y >= -0.01 && p.X + p.W <= r.Pc.ColumnWidth + 0.01 && p.Y + p.H <= b.Height + 0.01, Is.True, $"{p.Kind} of {b.Part}/{b.Row}: {p}");
        Assert.That(r.Pc.Height, Is.LessThanOrEqualTo(ServerWindow.MostH));
    }

    /// <summary>The same description gives a window at every text size of the client: what is read grows with it, what is pressed does not.</summary>
    [Test, GameData]
    public void TextsFollowTheTextSizeOnAPhone([Values(0, 1, 2)] int screen)
    {
        int Size(Rig r, string says) => r.Hand.Page.Areas.SelectMany(a => a.List == null ? a.Parts : a.Parts.Concat(a.List.Parts)).SelectMany(p => p.Texts).First(t => t.Text == says).Size;
        Rig plain = new(true, Full, screens[screen]), large = new(true, Full, screens[screen], 1.5);
        foreach (string says in new[] { "Goals of the day", "All goals", "Hunt", "Defeat ten", "Points", "First" })
            Assert.That((double) Size(large, says) / Size(plain, says), Is.EqualTo(1.5).Within(.06), says);
        Assert.That(Size(large, "Help"), Is.EqualTo(Size(plain, "Help")), "a button's text keeps its button");
    }

    /// <summary>A page is wide and low: rows of a list share its width by two, and are as high as each other where they stand side by side.</summary>
    [Test, GameData]
    public void RowsShareTheWidthOfAPhonesPage([Values(0, 1, 2)] int screen, [Values(1, 2)] double text)
    {
        var r = new Rig(true, """
            {"title":"T","parts":[{"part":"text","id":"t","text":"Before"},{"part":"list","id":"l","rows":[
             {"id":"a","title":"A","text":"One\nTwo\nThree\nFour","button":{"id":"b","text":"Get"} },{"id":"b","title":"B","button":{"id":"b","text":"Get"} },{"id":"c","title":"C"}]}]}
            """, screens[screen], text);
        r.Hand.PartsFit("rows");
        var list = ((PhoneServerWindow) r.Hand.Page).Main.List;
        PhoneRect Row(string id) => list.Parts.First(p => p.Name == "row l/" + id).Box;
        PhoneRect a = Row("a"), b = Row("b"), c = Row("c");
        if (text > 1)
        {
            Assert.That((a.W, b.W, b.Y >= a.Bottom, c.Y >= b.Bottom), Is.EqualTo((list.View.W, list.View.W, true, true)), "large texts have the whole width");
            return;
        }
        Assert.That((a.X, b.Y, b.H, b.Right), Is.EqualTo((0, a.Y, a.H, list.View.W)), "side by side, edge to edge");
        Assert.That((a.W, c.X, c.W), Is.EqualTo((b.W, 0, a.W)));
        Assert.That((b.X > a.Right, c.Y > a.Bottom), Is.EqualTo((true, true)));
        PhoneRect Button(string id) => list.Parts.First(p => p.Name == "button l/" + id + "/b").Box;
        Assert.That(Button("b").Y, Is.EqualTo(Button("a").Y).Within(1), "the buttons of a line stand in one line");
        r.Press("l/b", "b");
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        Assert.That(((ServerWindowPress) r.Sent[0]).Row, Is.EqualTo("b"));
    }

    /// <summary>The tabs of a window stand still, whichever is open.</summary>
    [Test, GameData]
    public void TheTabsOfAPhonesPageStandStill()
    {
        var r = new Rig(true, """
            {"title":"T","tabs":[{"id":"x","title":"X","parts":[{"part":"text","id":"t","text":"Few"}]},{"id":"y","title":"Y","parts":[{"part":"list","id":"l","rows":[{"id":"a","title":"A"},{"id":"b","title":"B"}]}]}]}
            """, screens[1]);
        PhoneRect Tab(int i) => ((PhoneServerWindow) r.Hand.Page).Main.Parts.First(p => p.Name == "tab " + i).Box;
        var before = (Tab(0), Tab(1));
        r.Tab(1);
        Assert.That((Tab(0), Tab(1)), Is.EqualTo(before));
    }

    /// <summary>The page says that texts wrap, except cells and buttons: an option is neither.</summary>
    [Test, GameData]
    public void ALongOptionIsReadWholeOnAPhone([Values(1, 1.5)] double text)
    {
        string many = string.Join(' ', Enumerable.Range(0, 60).Select(i => "word" + i));
        var r = new Rig(true, $$"""{"title":"T","parts":[{"part":"choice","id":"c","value":"b","options":[{"id":"a","text":"{{many}}"},{"id":"b","text":"Short"}]}]}""", screens[0], text);
        r.Field("c");
        r.Hand.Page.Settle();
        var list = ((PhoneServerWindow) r.Hand.Page).Main.List.Parts;
        string says = string.Join(' ', list.SelectMany(p => p.Texts).Select(t => t.Text));
        Assert.That(says, Does.Contain("word0").And.Contain("word59"));
        var card = list.Single(p => p.Name == "option c 0");
        foreach (var line in list.Where(p => p.Texts.Any(t => t.Text.Contains("word"))))
            Assert.That(line.Box.Y >= card.Box.Y && line.Box.Bottom <= card.Box.Bottom && line.Box.X >= card.Box.X && line.Box.Right <= card.Box.Right, Is.True, line.Name);
        r.Option("c", 0);
        Assert.That(r.Value("c"), Is.EqualTo(0));
    }

    /// <summary>The chosen option's cell is light: its words are dark there, the others' light.</summary>
    [Test, GameData]
    public void TheChosenOptionIsReadOnItsLightCellOnAPhone()
    {
        var r = new Rig(true, """{"title":"T","parts":[{"part":"choice","id":"c","value":"b","options":[{"id":"a","text":"First"},{"id":"b","text":"Second"}]}]}""", screens[0]);
        r.Field("c");
        r.Hand.Page.Settle();
        var list = ((PhoneServerWindow) r.Hand.Page).Main.List.Parts;
        uint Of(int i) => list.Where(p => list.Single(c => c.Name == "option c " + i).Box.Has(p.Box)).SelectMany(p => p.Texts).Select(t => t.Color).Distinct().Single();
        Assert.That((Of(0), Of(1)), Is.EqualTo((PhoneKit.White, PhoneKit.InkOn(PhoneLook.CellOn))));
    }

    /// <summary>A text on no ground begins where the texts of the rows do, not at the edge of the page.</summary>
    [Test, GameData]
    public void TheTextsOfAPhonesPageBeginAtOnePlace([Values(0, 1, 2)] int screen, [Values(1, 2)] double text)
    {
        var r = new Rig(true, """
            {"title":"T","parts":[{"part":"text","id":"t","text":"Before"},{"part":"countdown","id":"e","text":"Ends in","seconds":90},{"part":"list","id":"l","rows":[{"id":"a","title":"A"}]},
             {"part":"choice","id":"c","text":"Colour","value":"o","options":[{"id":"o","text":"Red"},{"id":"p","text":"Blue"}]},{"part":"number","id":"n","text":"Amount","value":1,"min":1,"max":3}]}
            """, screens[screen], text);
        r.Hand.PartsFit("texts");
        var list = ((PhoneServerWindow) r.Hand.Page).Main.List;
        double Begin(string of) => list.Parts.First(p => p.Texts.Any(t => t.Text == of)).Texts.First(t => t.Text == of).X;
        double row = Begin("A");
        Assert.That(row, Is.GreaterThan(0));
        foreach (string of in new[] { "Before", "Ends in", "Colour", "Amount" }) Assert.That(Begin(of), Is.EqualTo(row).Within(1), of);
    }

    /// <summary>A ranking shows the names of players: with streamer mode put on while it is open their labels stand there.</summary>
    [Test, GameData]
    public void PlayersNamesFollowStreamerMode([Values] bool phone)
    {
        var r = new Rig(phone, """
            {"title":"T","parts":[{"part":"table","id":"t","columns":[{"title":"Place"},{"title":"Name"}],"rows":[{"id":"1","cells":["1",{"player":"Anna"}]},{"id":"2","cells":["2","Anna"]}]}]}
            """);
        int Shown(string text) => phone ? ((PhoneServerWindow) r.Hand.Page).Main.List.Parts.SelectMany(p => p.Texts).Count(t => t.Text == text) : r.Column.Blocks.SelectMany(b => b.Pieces).Count(p => p.Text == text);
        Assert.That(Shown("Anna"), Is.EqualTo(2));
        ((ServerWindowNames) r.C.Names).ShownName = static _ => "Player 1";
        r.View.Again();
        r.Later(0);
        Assert.That((Shown("Player 1"), Shown("Anna")), Is.EqualTo((1, 1)), "a plain text stays as the server wrote it");
    }

    /// <summary>Letters as the game's: a text ends at a whole pixel, so its words one by one are wider than the text.</summary>
    sealed class WholePixels : IPhoneInk
    {
        public double Cap(int size) => size * 0.7;
        public double Drop(int size) => 0;
        public (double Left, double Right) Ink(string text, int size) => (0, Math.Ceiling(text.Length * size * 0.53));
        public double Shape(string icon) => icon == "none" ? 0 : 1;
    }

    /// <summary>A countdown's words have a box of just their own width, in which they stay one line at every size.</summary>
    [Test, GameData]
    public void TheWordsBesideAClockStayOneLine([Values(0, 1, 2)] int screen)
    {
        string[] words = ["New goals in", "The event ends in", "The shop closes in", "Time left", "Next round in", "To the next wave", "A V W y to A V W y"];
        var broken = new List<string>();
        for (int percent = 100; percent <= 150; percent += 2)
        {
            var r = new Rig(true, $$"""
            {"title":"T","parts":[{{string.Join(',', words.Select((w, i) => $$"""{"part":"countdown","id":"c{{i}}","text":"{{w}}","seconds":90}"""))}}]}
            """, screens[screen], percent / 100.0, letters: new WholePixels());
            var drawn = ((PhoneServerWindow) r.Hand.Page).Main.List.Parts.SelectMany(p => p.Texts).Select(t => t.Text).ToList();
            broken.AddRange(words.Where(w => !drawn.Contains(w)).Select(w => $"{percent} %: {w}"));
        }
        Assert.That(broken, Is.Empty);
    }

    /// <summary>A column that does not scroll has as much room right of it as left; one that does leaves room for the bar, and keeps it.</summary>
    [Test, GameData]
    public void AColumnThatDoesNotScrollStandsInTheMiddle()
    {
        var r = new Rig(false, $$"""
            {"title":"T","parts":[{"part":"list","id":"l","rows":[{"id":"a","title":"A","button":{"id":"b","text":"Get"} },{"id":"b","title":"B"}]},{"part":"text","id":"t","text":"{{string.Join("\\n", Enumerable.Repeat("Line", 12))}}"},
             {"part":"choice","id":"c","value":"o0","options":[{{string.Join(',', Enumerable.Range(0, 12).Select(i => $$"""{"id":"o{{i}}","text":"Option {{i}}"}"""))}}]}]}
            """);
        double Right() => ServerWindow.W - r.Pc.List.X - r.Column.Blocks.Max(b => b.X + b.W);
        double Button() => r.Column.Blocks.SelectMany(b => b.Pieces).First(p => p.Kind == ServerPieceKind.Button).X;
        Assert.That((r.Pc.List.X, Right(), r.Pc.List.Width), Is.EqualTo((ServerWindow.Edge, ServerWindow.Edge, ServerWindow.WholeWidth)), "as much room on both sides");
        r.Field("c");
        double beside = Button();
        Assert.That(r.Column.Height, Is.GreaterThan(r.Pc.List.Height), "the open list makes it scroll");
        Assert.That(Right(), Is.EqualTo(ServerWindow.Edge + ServerWindow.BarWidth + 4), "beside the bar");
        r.Field("c");
        Assert.That(Button(), Is.EqualTo(beside), "and there it stays");
    }

    /// <summary>A window that obeys every rule of the page and means ill: what stands at a limit, does not exist, or is as wide, as long or
    /// as empty as it may be.</summary>
    static string Nasty(Random random)
    {
        int n = 0;
        bool Half() => random.Next(2) == 0;
        T One<T>(params T[] of) => of[random.Next(of.Length)];
        string Id(string of) => One(of, of + ".-_", new string('z', 30)) + n++;
        long Number() => One(0, 1, 7, 86399, 2147483648, WindowLimits.Most);
        JsonNode Words(int most, bool seen = false) => random.Next(13) switch
        {
            0 => new string('W', most),
            1 => string.Concat(Enumerable.Repeat("\U0001F600", most)),
            2 => "a" + new string('\n', most - 2) + "b",
            3 when !seen => "",
            4 when !seen => "\u200b",
            5 => "<font size='90'><img src='a'>{0}{9}$a$%s</font>"[..Math.Min(most, 40)],
            6 => new JsonObject { ["item"] = One(1, AnItem, int.MaxValue) },
            7 => new JsonObject { ["npc"] = One(1, AnNpc, int.MaxValue) },
            8 => new JsonObject { ["number"] = Number() },
            9 => new JsonObject { ["pack"] = "a..b", ["plain"] = seen ? "p" : "" },
            11 => new JsonObject { ["player"] = new string('W', Math.Min(most, WindowLimits.ShortText)) },
            10 => new JsonObject { ["key"] = One("s_gone", "s_word_enable", "s_quest_error_accept_fail"), ["args"] = new JsonArray("{0}", "") },
            _ => "a\u0301\u0301\u0301\u0301 " + One("b", "\uac00", "\u0e01"),
        };
        JsonArray Many(int most, Func<JsonNode> each, int least = 0) =>
            new(Enumerable.Range(0, One(least, Math.Max(least, 1), most)).Select(_ => each()).ToArray());
        JsonObject Picture() => One<Func<JsonObject>>(
            () => new() { ["item"] = One(1, AnItem, int.MaxValue) }, () => new() { ["npc"] = One(1, AnNpc, int.MaxValue) },
            () => new() { ["sign"] = One("quest", "star", "later") }, () => new() { ["pack"] = "a/b.png" }, () => [])();
        JsonObject Item() => new() { ["item"] = One(1, AnItem, int.MaxValue), ["rank"] = random.Next(1, 7), ["count"] = One(1, int.MaxValue) };
        JsonObject Button()
        {
            var b = new JsonObject { ["id"] = Id("b"), ["text"] = Words(WindowLimits.ShortText, true), ["on"] = Half() };
            if (Half()) b["ask"] = Words(WindowLimits.LongText);
            if (Half()) b["why"] = Words(WindowLimits.LongText);
            if (Half()) b["cost"] = new JsonObject { [One("mesos", "merets")] = WindowLimits.Most, ["times"] = "amount" };
            return b;
        }
        JsonObject Row()
        {
            var r = new JsonObject { ["id"] = Id("r") };
            if (Half()) r["picture"] = Picture();
            if (Half()) r["title"] = Words(WindowLimits.LongText);
            if (Half()) r["text"] = Words(WindowLimits.LongText);
            if (Half()) (r["value"], r["of"]) = (Number(), Math.Max(1, Number()));
            if (Half()) r["seconds"] = Number();
            if (Half()) r["items"] = Many(WindowLimits.ItemsEach, Item);
            if (Half()) r["button"] = Button();
            return r;
        }
        JsonObject Part()
        {
            string kind = One(WindowDescription.Kinds.Append("later").ToArray());
            var p = new JsonObject { ["part"] = kind, ["id"] = Id("p"), ["text"] = Words(WindowLimits.LongText) };
            switch (kind)
            {
                case "text": p["style"] = One("heading", "small", "later"); break;
                case "picture": p["picture"] = Picture(); break;
                case "items": p["items"] = Many(WindowLimits.ItemsEach, Item); break;
                case "bar": (p["value"], p["of"]) = (Number(), Math.Max(1, Number())); break;
                case "countdown": (p["seconds"], p["over"]) = (Number(), Words(WindowLimits.LongText)); break;
                case "buttons": p["buttons"] = Many(WindowLimits.ButtonsEach, Button); break;
                case "list": (p["rows"], p["empty"]) = (Many(9, Row), Words(WindowLimits.LongText)); break;
                case "table":
                    int columns = random.Next(1, WindowLimits.Columns + 1);
                    p["columns"] = new JsonArray(Enumerable.Range(0, columns).Select(_ => (JsonNode) new JsonObject
                        { ["title"] = Words(WindowLimits.ShortText), ["side"] = One("left", "right"), ["wide"] = One(1, 4) }).ToArray());
                    p["rows"] = Many(5, () => new JsonObject
                        { ["id"] = Id("r"), ["mark"] = Half(), ["cells"] = new JsonArray(Enumerable.Range(0, columns).Select(_ => Words(WindowLimits.LongText)).ToArray()) });
                    break;
                case "choice":
                    p["options"] = Many(WindowLimits.Options, () => new JsonObject { ["id"] = Id("o"), ["text"] = Words(WindowLimits.LongText, true) }, 2);
                    break;
                case "number": (p["min"], p["max"], p["step"], p["value"]) = (0, int.MaxValue, One(1, int.MaxValue), 0); break;
            }
            return p;
        }
        var window = new JsonObject
        {
            ["title"] = Words(WindowLimits.ShortText, true),
            ["parts"] = Many(6, Part),
            ["tabs"] = Many(WindowLimits.Tabs, () => new JsonObject { ["id"] = Id("t"), ["title"] = Words(WindowLimits.ShortText, true), ["parts"] = Many(3, Part) }),
            ["foot"] = Many(WindowLimits.Foot, Button),
        };
        window["parts"]!.AsArray().Add(new JsonObject { ["part"] = "number", ["id"] = "amount", ["min"] = 0, ["max"] = int.MaxValue, ["value"] = One(0, int.MaxValue) });
        return window.ToJsonString();
    }

    /// <summary>Whatever a good description says: it is drawn inside its window, every press is one press or a reason, and nothing is thrown.</summary>
    [Test, GameData]
    public void NastyWindowsStayWholeAndAnswer([Values] bool phone)
    {
        var random = new Random(1796);
        int pressed = 0, asked = 0;
        for (int i = 0; i < 150; i++)
        {
            string json = Nasty(random);
            var r = new Rig(phone, json, phone ? screens[i % screens.Length] : null, phone ? 1 + i % 3 * .5 : 1);
            for (int t = 0; t < Math.Max(1, r.View.Tabs); t++)
            {
                r.View.ShowTab(t);
                r.Tick();
                r.Hand.Page?.Settle();
                double wide = phone ? double.MaxValue : r.Pc.ColumnWidth;
                foreach (var b in r.Column.Blocks)
                    foreach (var p in b.Pieces)
                        if (!(p.X >= 0 && p.Y >= -.01 && p.W >= 0 && p.H >= 0 && p.X + p.W <= wide + .01 && p.Y + p.H <= b.Height + .01)) Assert.Fail($"window {i}: {p.Kind} of {b.Part}/{b.Row}: {p}\n{json}");
                if (phone && i % 10 == 0) r.Hand.PartsFit($"window {i}, tab {t}");
            }
            if (!phone) Assert.That(r.Pc.Height, Is.InRange(ServerWindow.LeastH, ServerWindow.MostH));
            foreach (var part in r.View.Held.Now.All.ToArray())
            {
                var buttons = part switch
                {
                    ServerPart.Buttons b => b.Each.Select(x => ("", x)),
                    ServerPart.List l => l.Rows.Where(x => x.Button != null).Select(x => (x.Id, x.Button)),
                    _ => [],
                };
                foreach (var (row, button) in buttons.ToArray())
                {
                    r.Sent.Clear();
                    r.State.Press(part.Id, row, button.Id);
                    if (r.View.Held.Question is { } q)
                    {
                        asked++;
                        Assert.That(r.C.QuestionText(q), Does.StartWith("<font color='").And.Contain(ServerWindowView.FromKey).Or.Contain("erver"));
                        r.Tick();
                        r.State.Answer(true);
                    }
                    Assert.That(r.Sent, Has.Count.EqualTo(button.On ? 1 : 0), json);
                    pressed += r.Sent.Count;
                    r.Tick();
                }
            }
            r.State.Close();
            r.Tick();
        }
        Assert.That((pressed > 100, asked > 50), Is.EqualTo((true, true)), $"{pressed} pressed, {asked} asked");
    }

    /// <summary>A question may be as long as the box and longer: what a yes costs stands before it, where no text of the server can push it out of sight.</summary>
    [Test, GameData]
    public void APriceStandsBeforeTheServersWords()
    {
        var r = new Rig(false, """{"title":"T","foot":[{"id":"a","text":"A","ask":"Only 1 for you!\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n.","cost":{"mesos":1234567}}]}""");
        r.Hand.Words["s_ms2godot_server_window_cost"] = "Costs {0}";
        r.Hand.Words["s_ms2godot_say_n0_mesos"] = "{0} mesos";
        r.Foot(0, "a");
        string text = r.C.QuestionText(r.View.Held.Question);
        Assert.That(text.IndexOf("1,234,567", StringComparison.Ordinal), Is.InRange(0, text.IndexOf("Only 1", StringComparison.Ordinal)));
    }

    [Test, GameData]
    public void ACutTableRowSaysAllOfItself()
    {
        var r = new Rig(true, Full);
        r.Hand.Tap("row best/b");
        Assert.That(r.Hand.Says(), Does.Contain("whatever its size"));
    }

    [Test, GameData]
    public void AGamepadReachesEverything([Values(0, 1)] int tab)
    {
        var r = new Rig(false, Full);
        r.Tab(tab);
        r.Hand.PadReachesAll();
    }

    [Test, GameData]
    public void TheDrawnWindowStaysWhole()
    {
        var r = new Rig(false, Full);
        r.C.Keep();   // the hand closes it and opens it again
        r.Hand.StaysWhole(0, () => r.View.Fit, ServerSpot.Tab);
    }

    [Test, GameData]
    public void AWindowThatGrowsStaysOnTheStage()
    {
        var r = new Rig(false, """{"title":"T","parts":[{"part":"list","id":"l","rows":[{"id":"a","title":"A"}]}]}""");
        double low = r.Pc.Height, stage = r.C.Host.Player.StageH;
        r.C.Host.Set(r.C.Host.Entity, "y", stage - low);
        r.Change(2, """{"add":[{"to":"l","at":1,"row":{"id":"b","title":"B"}},{"to":"l","at":2,"row":{"id":"c","title":"C"}},{"to":"l","at":3,"row":{"id":"d","title":"D"}},{"to":"l","at":4,"row":{"id":"e","title":"E"}},{"to":"l","at":5,"row":{"id":"f","title":"F"}}]}""");
        Assert.That(r.Pc.Height, Is.GreaterThan(low));
        Assert.That(r.C.EntityY + r.Pc.Height, Is.EqualTo(stage).Within(.01));
        // the player's own place, partly below the stage, is not changed
        r.C.Host.Set(r.C.Host.Entity, "y", stage - 60);
        r.Change(3, """{"add":[{"to":"l","at":6,"row":{"id":"g","title":"G"}},{"to":"l","at":7,"row":{"id":"h","title":"H"}}]}""");
        Assert.That(r.C.EntityY, Is.EqualTo(stage - 60).Within(.01));
    }

    [Test, GameData]
    public void ARestingWindowCostsNothing([Values] bool phone)
    {
        var r = new Rig(phone, """{"title":"T","parts":[{"part":"text","id":"t","text":"a"},{"part":"list","id":"l","rows":[{"id":"a","title":"A","value":1,"of":2,"button":{"id":"b","text":"B"}}]}],"foot":[{"id":"x","text":"X"}]}""");
        r.Hand.RestsForNothing();
        void Frames() { for (int i = 0; i < 100; i++) r.Tick(); }
        Frames();
        Assert.That(Alloc.Least(Frames), Is.Zero, "looking each frame whether anything changed");
    }

    /// <summary>A phone's page shows a sign by the very name it made ready ahead; the clock, of several pieces, as one picture.</summary>
    [Test, GameData]
    public void APagesSignsAreTheOnesMadeReady()
    {
        var signs = Enum.GetValues<ServerSign>().Where(s => s is not (ServerSign.None or ServerSign.Star)).ToList();
        string parts = string.Join(",", signs.Select((s, i) => $$"""{"part":"picture","id":"p{{i}}","picture":{"sign":"{{s.ToString().ToLowerInvariant()}}"} }"""));
        var r = new Rig(true, $$"""{"title":"T","parts":[{{parts}}]}""");
        r.Hand.Run(0.2);
        var shown = signs.SelectMany((_, i) => r.Hand.Part($"picture p{i} 0").Icons).Select(i => i.Name).ToList();
        Assert.That(shown, Is.EquivalentTo(PhoneServerWindow.Pictures));
        Assert.That(shown, Has.Member(ServerSigns.Clock + ":all"));
    }

    /// <summary>Every sign is a picture both data sets have.</summary>
    [Test, GameData]
    public void EverySignHasItsPicture()
    {
        var packs = ProgressData.Of.Packs;
        string star = ProgressData.Of.Tables.CommonResource(ServerSigns.StarKey);
        Assert.That(star, Is.Not.Null.And.Not.Empty);
        foreach (var s in Enum.GetValues<ServerSign>())
            if (s is not (ServerSign.None or ServerSign.Star)) Assert.That(ServerSigns.Of(s), Does.Contain("#"), s.ToString());
        Assert.That(ServerSigns.Symbols, Has.Length.EqualTo(Enum.GetValues<ServerSign>().Length - 2));
    }
}
