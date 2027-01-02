using System.Text;
using Ms2.Net.Packets;
using Ms2.Tests.Shared;
using Ms2.Ui.ServerBlocks;
using Ms2.Ui.ServerWindows;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What the client keeps of the panels, marks and words of a server, and what it holds the server to (docs/server-blocks.md).</summary>
public class ServerBlockStateTests
{
    internal static ServerBlockTable Table()
    {
        var table = new ServerBlockTable().Place("hud").Place("salon", hands: "colour").Place("salon", 2).Place("words.only", takes: ["text"])
            .Spot("world").Spot("tag").Sign("star")
            .Word("number", 1, false, o => o is null ? null : (object) (int) o).Word("weather", 1, true, o => o?.ToJsonString());
        foreach (string kind in WindowDescription.Kinds) table.Part(kind, 1, (reading, o) => reading.Part(o));
        for (int i = 0; i < 12; i++) table.Place($"p{i}");
        return table;
    }

    sealed class Rig
    {
        public double Now = 100;
        public bool Busy;
        public int Map = 1;
        public readonly List<ServerBlockOut> Sent = [], FromPack = [];
        readonly GameAsks asks;
        public readonly PressGate Gate;
        public readonly ServerBlockState State;
        public readonly ServerBlockSource Wire, Pack;

        public Rig()
        {
            asks = new() { Open = () => Busy };
            Gate = new(asks);
            State = new(Table(), Gate, () => Now) { Map = () => Map };
            Wire = new("server", Sent.Add) { PackPanel = name => name == "meter" ? Encoding.UTF8.GetBytes(Hud("meter")) : null };
            Pack = new("pack", FromPack.Add);
            State.Opens(Wire);
        }

        public void Show(uint panel, string json, uint state = 1, bool map = false, ServerBlockSource source = null) =>
            State.Take(source ?? Wire, new ServerBlockMessage.Show(panel, state, map, Encoding.UTF8.GetBytes(json), null) { Bytes = json.Length + 20 });

        public void Values(uint panel, ServerBlockValue[] each, uint state = 1, int bytes = 30, ServerBlockSource source = null) =>
            State.Take(source ?? Wire, new ServerBlockMessage.Values(panel, state, each) { Bytes = bytes });

        public void Marks(ServerBlockMark[] each, int bytes = 30, ServerBlockSource source = null) =>
            State.Take(source ?? Wire, new ServerBlockMessage.Marks(each) { Bytes = bytes });

        public void Put(uint id, string more = "", string show = "world", ServerBlockSource source = null) => Marks([new(ServerBlockMark.Act.Put, id, Encoding.UTF8.GetBytes(
            $$"""{"at":{{(show == "tag" ? """{"object":7}""" : $$"""{"map":{{Map}},"x":1,"y":2,"z":3}""")}},"show":["{{show}}"],"picture":{"sign":"star"}{{more}}}"""), 0, 0, 0)], source: source);

        public void Word(string name, string json, ServerBlockSource source = null) =>
            State.Take(source ?? Wire, new ServerBlockMessage.Word(name, json == null, json == null ? null : Encoding.UTF8.GetBytes(json)));

        public HeldPanel Panel(uint number, ServerBlockSource source = null) => State.Panels.SingleOrDefault(p => p.Number == number && p.Source == (source ?? Wire));

        /// <summary>All buttons as the game draws them: each at its own spot.</summary>
        public void Draw(float y = 0)
        {
            State.Looks.Begin();
            foreach (var panel in State.Panels)
                foreach (var (part, row, button) in panel.Now.Buttons)
                    State.Looks.Drawn(new(panel.Id, part, row, button.Id), new(0, y, 50, 20, ((ServerText.Plain) button.Text).Value, button.On), Gate.Now);
            State.Looks.End();
        }

        public void Pass(double seconds)
        {
            for (double end = Now + seconds; Now < end;)
            {
                double from = Now;
                Now = Math.Min(end, Now + 0.5);
                for (int i = 0; i <= 10; i++) asks.Frame(from + (Now - from) * i / 10);
                State.Tick();
            }
        }
    }

    static string Hud(string id, string parts = """{"part":"text","text":"Hello"}""", string more = "") => $$"""{"id":"{{id}}","where":"hud","parts":[{{parts}}]{{more}}}""";
    static string At(string place, string parts = """{"part":"text","text":"Hello"}""", string more = "") => $$"""{"id":"x","where":"place:{{place}}","parts":[{{parts}}]{{more}}}""";
    const string Go = """{"part":"buttons","id":"do","buttons":[{"id":"go","text":"Go"},{"id":"no","text":"No","on":false}]}""";
    static string Long(string json, int bytes) => json + new string(' ', bytes - json.Length);
    static ServerBlockValue[] One(int value, int number = 0) => [new((ushort) number, value)];

    [Test]
    public void WhatTheClientShipsNamesNothingYet() => Assert.That(ServerBlockTable.Client.Names, Is.Empty);

    [Test]
    public void APanelComesChangesAndGoes()
    {
        var r = new Rig();
        int version = r.State.PanelsVersion;
        r.Show(5, Hud("a"));
        var first = r.Panel(5);
        Assert.That(first?.Now.Id, Is.EqualTo("a"));
        Assert.That(r.State.PanelsVersion, Is.GreaterThan(version));
        r.Show(5, Hud("b"), state: 2);
        Assert.That((r.Panel(5).Now.Id, r.Panel(5).State, r.Panel(5).Id), Is.EqualTo(("b", 2u, first.Id)), "the same panel with another body");
        Assert.That(r.State.Panels, Has.Count.EqualTo(1));
        r.State.Take(r.Wire, new ServerBlockMessage.Hide(5));
        Assert.That(r.State.Panels, Is.Empty);
        Assert.That(r.State.Any, Is.False);
    }

    [Test]
    public void APanelOfThePackIsReadFromIt()
    {
        var r = new Rig();
        r.State.Take(r.Wire, new ServerBlockMessage.Show(1, 1, false, null, "meter"));
        r.State.Take(r.Wire, new ServerBlockMessage.Show(2, 1, false, null, "nothing"));
        Assert.That(r.State.Panels.Select(p => p.Now.Id), Is.EqualTo(new[] { "meter" }));
        Assert.That(r.State.TakeTrouble(), Does.Contain("nothing"));
    }

    // One broken body costs that one panel: the old state of it is no more what the server goes on with.
    [Test]
    public void ABrokenBodyClosesItsPanelAlone()
    {
        var r = new Rig();
        r.Show(1, Hud("a"));
        r.Show(2, Hud("b"));
        r.Show(1, "{");
        Assert.That(r.State.Panels.Select(p => p.Number), Is.EqualTo(new[] { 2u }));
        Assert.That(r.State.TakeTrouble(), Is.Not.Null);
        r.State.Take(r.Wire, new ServerBlockMessage.Show(2, 1, false, null, null));
        Assert.That(r.State.Panels, Is.Empty, "a body that did not unpack");
    }

    [Test]
    public void TheHudTakesThreePanelsAndTheWindowsTen()
    {
        var r = new Rig();
        for (uint i = 1; i <= ServerBlockLimits.HudPanels + 1; i++) r.Show(i, Hud("a"));
        Assert.That(r.State.Panels, Has.Count.EqualTo(ServerBlockLimits.HudPanels));
        for (uint i = 0; i <= ServerBlockLimits.Places; i++) r.Show(100 + i, At($"p{i}"));
        Assert.That(r.State.Panels, Has.Count.EqualTo(ServerBlockLimits.HudPanels + ServerBlockLimits.Places));
        Assert.That(r.Panel(100 + ServerBlockLimits.Places), Is.Null);
        r.Show(200, At("p0"));
        Assert.That(r.Panel(100), Is.Null, "a place has one filling: the new one");
        Assert.That(r.State.Filling("p0").Number, Is.EqualTo(200u));
        r.Show(3, Hud("again"), state: 2);
        Assert.That(r.Panel(3).State, Is.EqualTo(2u), "one that is there can change");
    }

    [Test]
    public void TwentyPanelsInTenSecondsAreTheMost()
    {
        var r = new Rig();
        for (uint i = 1; i <= ServerBlockLimits.Shows + 1; i++) r.Show(1, Hud("a"), state: i);
        Assert.That(r.Panel(1).State, Is.EqualTo((uint) ServerBlockLimits.Shows));
        r.Pass(ServerBlockLimits.ShowsIn);
        r.Show(1, Hud("a"), state: 50);
        Assert.That(r.Panel(1).State, Is.EqualTo(50u));
    }

    [Test]
    public void TheBodiesHaveTheirSizes()
    {
        var r = new Rig();
        r.Show(1, Long(Hud("a"), ServerBlockLimits.HudBody));
        Assert.That(r.Panel(1), Is.Not.Null);
        r.Show(1, Long(Hud("a"), ServerBlockLimits.HudBody + 1));
        Assert.That(r.Panel(1), Is.Null);
        for (uint i = 0; i < 4; i++) r.Show(10 + i, Long(At($"p{i}"), ServerBlockLimits.PlaceBody));
        Assert.That(r.State.Panels, Has.Count.EqualTo(4), "256 KB together");
        r.Show(20, At("p9"));
        Assert.That(r.Panel(20), Is.Null, "and not one more byte");
        r.Show(13, At("p3"), state: 2);
        r.Show(20, At("p9"));
        Assert.That(r.Panel(20), Is.Not.Null, "one of them is smaller now");
    }

    [Test]
    public void DeclaredValuesAreCountedOverAllPanels()
    {
        var r = new Rig();
        static string Several(string id, int count) => Hud(id, more: $$""","values":[{"id":"first","count":1},{"id":"v","count":{{count}}}]""");
        r.Show(1, Several("a", ServerBlockLimits.ValueNumbers - 1));
        Assert.That(r.Panel(1).Now.Count, Is.EqualTo(ServerBlockLimits.ValueNumbers));
        r.Show(2, Hud("b", more: ""","values":[{"id":"one"}]"""));
        Assert.That(r.Panel(2), Is.Null);
        r.Show(1, Several("a", ServerBlockLimits.ValueNumbers));
        Assert.That(r.Panel(1), Is.Null);
    }

    [Test]
    public void ValuesGoToTheStateTheyAreFor()
    {
        var r = new Rig();
        r.Show(1, Hud("a", more: ""","values":[{"id":"left"},{"id":"each","count":2}]"""));
        var panel = r.Panel(1);
        Assert.That(panel.Value("left", 0, out _), Is.False, "none came yet");
        r.Values(1, [new(0, 7), new(2, 0, "ab")]);
        Assert.That(panel.Value("left", 0, out var left) && left.Whole == 7);
        Assert.That(panel.Value("each", 1, out var each) && each.Text == "ab");
        Assert.That(panel.Value("each", 2, out _) || panel.Value("each", -1, out _) || panel.Value("none", 0, out _) || panel.Value(99, out _), Is.False);
        r.Values(1, One(8), state: 2);
        Assert.That(panel.Value("left", 0, out left) && left.Whole == 7, "they belong to another state of it");
        r.Values(1, One(9, number: 3));
        Assert.That(r.State.TakeTrouble(), Is.Not.Null, "one it does not declare");
        r.Values(77, One(1));
        r.Show(1, Hud("a", more: ""","values":[{"id":"left"}]"""), state: 2);
        Assert.That(r.Panel(1).Value("left", 0, out _), Is.False, "a new body starts without");
    }

    [Test]
    public void ValuesAreDrawnFourTimesASecondAndTheLastOneAlways()
    {
        var r = new Rig();
        r.Show(1, Hud("a", more: ""","values":[{"id":"left"}]"""));
        int drawn = 0, version = r.Panel(1).ValuesVersion;
        for (int i = 0; i < 40; i++)
        {
            if (i % 4 == 0) r.Values(1, One(i));
            r.Now += 0.025;
            r.State.Tick();
            if (r.Panel(1).ValuesVersion != version) (version, drawn) = (r.Panel(1).ValuesVersion, drawn + 1);
        }
        Assert.That(drawn, Is.InRange(3, 5), "ten packets in a second");
        r.Values(1, One(99));
        r.Pass(1);
        Assert.That(r.Panel(1).ValuesVersion, Is.GreaterThan(version));
        Assert.That(r.Panel(1).Value(0, out var last) && last.Whole == 99);
    }

    [Test]
    public void AFloodOfValuesClosesItsPanelAlone()
    {
        var r = new Rig();
        string with = ""","values":[{"id":"left"}]""";
        r.Show(1, Hud("a", more: with));
        r.Show(2, Hud("b", more: with));
        int packets = (int) (ServerBlockLimits.FloodTimes * ServerBlockLimits.FloodIn / ServerBlockLimits.ValuesEvery);
        for (int i = 0; i < packets; i++) { r.Values(1, One(i)); r.Now += 4.0 / packets; }
        Assert.That(r.Panel(1), Is.Not.Null, "as many as four times the rate");
        r.Values(1, One(1));
        Assert.That(r.State.Panels.Select(p => p.Number), Is.EqualTo(new[] { 2u }));
        for (int i = 0; r.Panel(2) != null && i < 200; i++) r.Values(2, One(i), bytes: ServerBlockLimits.ValuesPacket);
        Assert.That(r.Panel(2), Is.Null, "a flood by bytes");
    }

    [Test]
    public void MarksComeMoveAndGo()
    {
        var r = new Rig();
        r.Put(1);
        r.Put(2, ""","text":{"pack":"a.b","plain":"Here"},"near":200,"radius":300,"through":true""");
        var two = r.State.Marks.Single(m => m.Id == 2);
        Assert.That((two.X, two.Y, two.Z, two.Now.Near, two.Now.Radius, two.Through), Is.EqualTo((1, 2, 3, 200, 300, true)));
        r.Marks([new(ServerBlockMark.Act.Move, 2, null, 10, 20, 30), new(ServerBlockMark.Act.Move, 9, null, 1, 1, 1)]);
        Assert.That((two.X, two.Y, two.Z), Is.EqualTo((10, 20, 30)));
        r.State.Reached(two);
        Assert.That(r.State.Marks.Select(m => m.Id), Is.EqualTo(new[] { 1u }));
        r.Marks([new(ServerBlockMark.Act.Remove, 1, null, 0, 0, 0)]);
        Assert.That(r.State.Marks, Is.Empty);
        r.Put(1);
        r.Put(2);
        r.Marks([new(ServerBlockMark.Act.RemoveAll, 0, null, 0, 0, 0), new(ServerBlockMark.Act.Move, 1, null, 0, 0, 0)]);
        Assert.That(r.State.Marks, Is.Empty);
        r.Put(1, ""","seconds":3""");
        r.Pass(2.5);
        Assert.That(r.State.Marks, Has.Count.EqualTo(1));
        r.Pass(1);
        Assert.That(r.State.Marks, Is.Empty, "its seconds are over");
    }

    [Test]
    public void AMarkOfAnotherMapOrThatDoesNotReadIsLeftOut()
    {
        var r = new Rig();
        r.Put(1);
        foreach (string json in new[]
        {
            """{"at":{"map":2,"x":1,"y":2,"z":3},"show":["world"],"picture":{"sign":"star"}}""",
            """{"at":{"map":1,"x":1000001,"y":2,"z":3},"show":["world"],"picture":{"sign":"star"}}""",
            """{"at":{"map":1,"x":1,"y":2,"z":3},"show":["world"],"picture":{"sign":"moon"}}""",
            """{"at":{"map":1,"x":1,"y":2,"z":3},"show":["edge"],"picture":{"sign":"star"}}""",
            """{"at":{"map":1,"x":1,"y":2,"z":3},"show":[],"picture":{"sign":"star"}}""",
            """{"at":{"map":1,"x":1,"y":2,"z":3},"show":["world"]}""",
            """{"at":{"map":1,"x":1,"y":2,"z":3},"show":["tag"],"picture":{"sign":"star"}}""",
            """{"at":{"map":1,"x":1,"y":2,"z":3},"show":["world"],"picture":{"pack":"../a.png"}}""",
            """{"id":5,"at":{"map":1,"x":1,"y":2,"z":3},"show":["world"],"picture":{"sign":"star"}}""",
            """{"at":{"map":1,"x":1,"y":2,"z":3},"show":["world"],"text":"a text of five and twenty"}""",
            """{"at":{"map":1,"x":1,"y":2,"z":3},"show":["world"],"picture":{"sign":"star"},"near":5001}""",
            "[]", "{", "null",
        })
        {
            r.Marks([new(ServerBlockMark.Act.Put, 2, Encoding.UTF8.GetBytes(json), 0, 0, 0)]);
            Assert.That(r.State.Marks.Select(m => m.Id), Is.EqualTo(new[] { 1u }), json);
        }
        r.Marks([new(ServerBlockMark.Act.Put, 1, "{"u8.ToArray(), 0, 0, 0)]);
        Assert.That(r.State.Marks, Is.Empty, "the old one of its number goes too");
    }

    // One that does not read costs far more than one that does, and a packet has room for thousands.
    [Test]
    public void APacketOfBrokenMarksIsLeftAtTheSixtyFourth([Values(63, 64)] int broken)
    {
        var r = new Rig();
        r.Put(1);
        r.Put(2);
        byte[] good = Encoding.UTF8.GetBytes("""{"at":{"map":1,"x":1,"y":2,"z":3},"show":["world"],"text":"Here"}""");
        r.Marks([.. Enumerable.Range(0, broken).Select(i => new ServerBlockMark(ServerBlockMark.Act.Put, (uint) i + 100, "{}"u8.ToArray(), 0, 0, 0)),
            new(ServerBlockMark.Act.Put, 1, good, 0, 0, 0), new(ServerBlockMark.Act.Put, 3, good, 0, 0, 0), new(ServerBlockMark.Act.Move, 2, null, 7, 0, 0)]);
        Assert.That(r.State.Marks.Select(m => m.Id), Is.EquivalentTo(broken < 64 ? new[] { 1u, 2u, 3u } : [2u]), "the old one of its number goes too");
        Assert.That(r.State.Marks.Single(m => m.Id == 2).X, Is.EqualTo(7));
    }

    [Test]
    public void MarksHaveTheirNumbers()
    {
        var r = new Rig();
        for (uint i = 1; i <= ServerBlockLimits.MarksAtPlaces + 1; i++) { r.Put(i, ""","through":true"""); r.Now += 0.1; }
        Assert.That(r.State.Marks, Has.Count.EqualTo(ServerBlockLimits.MarksAtPlaces));
        Assert.That(r.State.Marks.Count(m => m.Through), Is.EqualTo(ServerBlockLimits.MarksThrough));
        for (uint i = 1001; i <= 1001 + ServerBlockLimits.MarksOnTags; i++) { r.Put(i, show: "tag"); r.Now += 0.1; }
        Assert.That(r.State.Marks, Has.Count.EqualTo(ServerBlockLimits.MarksAtPlaces + ServerBlockLimits.MarksOnTags));
        r.Put(1);
        Assert.That(r.State.Marks.Any(m => m.Id == 1), "one that is there can change");
    }

    [Test]
    public void AFloodOfMarksTurnsThemOffUntilTheNextMap()
    {
        var r = new Rig();
        r.Show(1, Hud("a"));
        r.Put(1);
        int packets = (int) Math.Round(ServerBlockLimits.FloodTimes * ServerBlockLimits.FloodIn / ServerBlockLimits.MarksEvery);
        for (int i = 0; i < packets; i++) r.Marks([new(ServerBlockMark.Act.Move, 1, null, i, 0, 0)]);
        Assert.That(r.State.Marks, Is.Empty);
        r.Pass(20);
        r.Put(1);
        Assert.That(r.State.Marks, Is.Empty);
        Assert.That(r.Panel(1), Is.Not.Null, "nothing else of the server went");
        r.State.FieldLeft();
        r.Put(1);
        Assert.That(r.State.Marks, Has.Count.EqualTo(1));
    }

    [Test]
    public void MarksAreDrawnTenTimesASecondAtMost()
    {
        var r = new Rig();
        r.Put(1);
        int drawn = 0, version = r.State.MarksVersion;
        for (int i = 0; i < 50; i++)
        {
            r.Marks([new(ServerBlockMark.Act.Move, 1, null, i, 0, 0)]);
            r.Now += 0.02;
            r.State.Tick();
            if (r.State.MarksVersion != version) (version, drawn) = (r.State.MarksVersion, drawn + 1);
        }
        Assert.That(drawn, Is.InRange(8, 11));
    }

    [Test]
    public void AWordIsSetAndGoesBack()
    {
        var r = new Rig();
        Assert.That(r.State.Word("number"), Is.Null);
        r.Word("number", "5");
        Assert.That(r.State.Word("number"), Is.EqualTo(5));
        r.Word("number", "6");
        Assert.That(r.State.Word("number"), Is.EqualTo(6));
        r.Word("number", "\"x\"");
        Assert.That(r.State.Word("number"), Is.Null, "one that does not read leaves the game as it is");
        Assert.That(r.State.TakeTrouble(), Is.Not.Null);
        r.Pass(2);
        r.Word("number", "7");
        r.Word("number", null);
        r.Word("nothing", "1");
        Assert.That(r.State.Word("number"), Is.Null);
        Assert.That(r.State.Any, Is.False);
    }

    [Test]
    public void WordsHaveTheirRateAndSize()
    {
        var r = new Rig();
        for (int i = 1; i <= ServerBlockLimits.WordsAtOnce + 1; i++) r.Word("number", i.ToString());
        Assert.That(r.State.Word("number"), Is.EqualTo(ServerBlockLimits.WordsAtOnce));
        r.Pass(3);
        string big = $"\"{new string('x', ServerBlockLimits.WordBodies - 2)}\"";
        r.Word("number", null);
        r.Word("weather", big);
        Assert.That(r.State.Word("weather"), Is.Not.Null);
        r.Word("number", "1");
        Assert.That(r.State.Word("number"), Is.Null, "all words together");
        r.Word("weather", "1");
        r.Word("number", "1");
        Assert.That(r.State.Word("number"), Is.EqualTo(1));
    }

    Rig WithAll()
    {
        var r = new Rig();
        r.Show(1, Hud("a"));
        r.Show(2, Hud("b"), map: true);
        r.Put(1);
        r.Word("number", "1");
        r.Word("weather", "1");
        return r;
    }

    [Test]
    public void AtAChangeOfTheMapWhatBelongsToItGoes()
    {
        var r = WithAll();
        r.State.FieldLeft();
        Assert.That(r.State.Panels.Select(p => p.Number), Is.EqualTo(new[] { 1u }));
        Assert.That(r.State.Marks, Is.Empty);
        Assert.That((r.State.Word("number"), r.State.Word("weather")), Is.EqualTo(((object) 1, (object) null)));
    }

    [Test]
    public void AtTheEndOfAConnectionEverythingGoes([Values] bool another)
    {
        var r = WithAll();
        if (another) r.State.Connected(); else r.State.Reset();
        Assert.That(r.State.Any, Is.False);
        Assert.That(r.State.Open, Is.Empty);
        r.Show(1, Hud("a"));
        r.Word("number", "1");
        Assert.That(r.State.Any, Is.False, "a packet of it that comes late is not read");
        r.State.Opens(r.Wire);
        r.Show(1, Hud("a"));
        Assert.That(r.Panel(1), Is.Not.Null);
    }

    // Between the two servers of a change without a loading screen nothing is read and nothing goes out; what stands is only a picture.
    [Test]
    public void AfterAChangeOfChannelTheOldStandsUntilTheNewServerShowsItsOwn()
    {
        var r = WithAll();
        r.Show(3, Hud("c", Go));
        r.Draw();
        r.Pass(1);
        r.State.Connected(held: true);
        Assert.That(r.State.Panels, Has.Count.EqualTo(3));
        Assert.That(r.State.Word("number"), Is.EqualTo(1));
        r.Show(1, Hud("late"));
        Assert.That(r.Panel(1).Now.Id, Is.EqualTo("a"), "the old connection's");
        Assert.That(r.State.Press(r.Panel(3), "do", "", "go", r.Gate.Now), Is.False);

        r.State.Connected(held: true);      // the new connection stands
        r.State.Opens(r.Wire);
        Assert.That(r.State.Press(r.Panel(3), "do", "", "go", r.Gate.Now), Is.False, "its server does not know the panel");
        r.Values(1, One(1));
        r.Show(1, Hud("new"));
        r.Word("number", "2");
        r.Pass(ServerBlockState.HoldOver);
        Assert.That(r.State.Panels.Select(p => p.Now.Id), Is.EqualTo(new[] { "new" }));
        Assert.That(r.State.Marks, Is.Empty);
        Assert.That((r.State.Word("number"), r.State.Word("weather")), Is.EqualTo(((object) 2, (object) null)));
        Assert.That(r.Sent, Is.Empty);
    }

    [Test]
    public void APressGoesOutWithThePanelsOwnNumbersAndWhatThePlaceHands()
    {
        var r = new Rig();
        r.Show(5, At("salon", Go + """,{"part":"number","id":"much","min":0,"max":100,"step":10,"value":20},{"part":"choice","id":"one","options":[{"id":"a","text":"A"},{"id":"b","text":"B"}]}"""), state: 3);
        var panel = r.Panel(5);
        r.Draw();
        r.Pass(1);
        Dictionary<string, ServerBlockHanded> Given(params ServerBlockHanded[] each) => each.ToDictionary(h => h.Name);
        Assert.That(r.State.Press(panel, "do", "", "go", r.Gate.Now), Is.False, "without what the place owes");
        Assert.That(r.State.Press(panel, "do", "", "go", r.Gate.Now, Given(new("colour", 9), new("much", 47), new("one", 1), new("account", 1234))), Is.True);
        var press = (ServerBlockPress) r.Sent.Single();
        Assert.That((press.Panel, press.State, press.Part, press.Row, press.Button), Is.EqualTo((5u, 3u, "do", "", "go")));
        Assert.That(press.Handed, Is.EqualTo(new ServerBlockHanded[] { new("much", 40), new("one", 1), new("colour", 9) }), "on a step, and nothing it did not ask for");
        r.State.Press(panel, "do", "", "go", r.Gate.Now, Given(new("colour", 9), new("one", 7)));
        Assert.That(((ServerBlockPress) r.Sent[1]).Handed, Is.EqualTo(new ServerBlockHanded[] { new("much", 20), new("one", 0), new("colour", 9) }));
    }

    [Test]
    public void OnlyAButtonThatIsThereAndOnTakesAPress()
    {
        var r = new Rig();
        r.Show(1, Hud("a", Go));
        Assert.That(r.State.Press(r.Panel(1), "do", "", "go", r.Gate.Now), Is.False, "it is not drawn");
        r.Draw();
        Assert.That(r.State.Press(r.Panel(1), "do", "", "go", r.Gate.Now), Is.False, "it came just now");
        r.Pass(1);
        Assert.That(r.State.Press(r.Panel(1), "do", "", "no", r.Gate.Now), Is.False, "off");
        Assert.That(r.State.Press(r.Panel(1), "do", "row", "go", r.Gate.Now), Is.False);
        Assert.That(r.State.Press(r.Panel(1), "foot", "", "go", r.Gate.Now), Is.False);
        r.Busy = true;
        Assert.That(r.State.Press(r.Panel(1), "do", "", "go", r.Gate.Now), Is.False, "the game asks something");
        r.Pass(0.1);
        r.Busy = false;
        r.Pass(1);
        Assert.That(r.State.Press(r.Panel(1), "do", "", "go", r.Gate.Now), Is.True);
        r.Draw(y: 30);
        Assert.That(r.State.Press(r.Panel(1), "do", "", "go", r.Gate.Now), Is.False, "it moved");
        r.Pass(1);
        var old = r.Panel(1);
        r.Show(1, Hud("a", Go), state: 2);
        r.Draw(y: 30);
        Assert.That(r.State.Press(old, "do", "", "go", r.Gate.Now), Is.False, "the panel of a state that is gone");
        Assert.That(r.State.Press(r.Panel(1), "do", "", "go", r.Gate.Now), Is.True, "a new body with the same button is no new button");
        Assert.That(r.Sent, Has.Count.EqualTo(2));
    }

    [Test]
    public void TheServerHearsWhatIsSeenAtMostEveryTwoSeconds()
    {
        var r = new Rig();
        r.Show(1, Hud("a"));
        r.Show(2, At("salon"));
        r.State.Sight(r.Panel(1), false);
        r.State.Sight(r.Panel(1), false);
        Assert.That(r.Sent, Is.EqualTo(new ServerBlockOut[] { new ServerBlockAsked(ServerBlockSight.Hidden, 1) }));
        for (int i = 0; i < 9; i++) { r.Now += 0.1; r.State.Sight(r.Panel(1), i % 2 == 0); }
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        r.Pass(2);
        Assert.That(r.Sent.Skip(1), Is.EqualTo(new ServerBlockOut[] { new ServerBlockAsked(ServerBlockSight.Shown, 1) }), "only how it ended");
        r.Sent.Clear();
        r.State.Opened("salon");
        r.State.Opened("salon");
        r.State.Opened("p1");
        Assert.That(r.Sent, Is.EqualTo(new ServerBlockOut[] { new ServerBlockAsked(ServerBlockSight.Opened, 2) }));
        r.Pass(2);
        r.State.Opened("salon");
        Assert.That(r.Sent, Has.Count.EqualTo(2));
    }

    // A second source: its numbers are its own, the room and the rates are one.
    [Test]
    public void TwoSourcesShareTheScreenAndNotTheirNumbers()
    {
        var r = new Rig();
        r.Show(1, Hud("early"), source: r.Pack);
        Assert.That(r.State.Panels, Is.Empty, "a source that is not open");
        r.State.Opens(r.Pack);
        r.Show(1, Hud("a", Go));
        r.Show(1, Hud("b", Go), source: r.Pack);
        r.Put(1);
        r.Put(1, source: r.Pack);
        Assert.That((r.Panel(1).Now.Id, r.Panel(1, r.Pack).Now.Id, r.State.Marks.Count), Is.EqualTo(("a", "b", 2)));
        r.Draw();
        r.Pass(1);
        Assert.That(r.State.Press(r.Panel(1, r.Pack), "do", "", "go", r.Gate.Now), Is.True);
        Assert.That((r.Sent.Count, r.FromPack.Count), Is.EqualTo((0, 1)), "the press goes to where the panel came from");
        int went = 1;
        for (int i = 0; i < 10; i++) if (r.State.Press(r.Panel(1, i % 2 == 0 ? r.Pack : r.Wire), "do", "", "go", r.Gate.Now)) went++;
        Assert.That(went, Is.EqualTo(PressGate.PerSecond));
        r.Show(2, Hud("c"));
        r.Show(2, Hud("d"), source: r.Pack);
        Assert.That(r.Panel(2, r.Pack), Is.Null, "three on the HUD from both");

        r.State.Closes(r.Pack);
        Assert.That(r.State.Panels.Select(p => p.Source), Is.All.SameAs(r.Wire));
        Assert.That(r.State.Marks.Select(m => m.Source), Is.All.SameAs(r.Wire));
    }

    [Test]
    public void ASourceThePlayerSwitchedOffShowsNothingAndMakesRoom()
    {
        var r = new Rig();
        r.State.Opens(r.Pack);
        r.Word("number", "1");
        r.Word("number", "2", source: r.Pack);
        r.Show(1, At("p0", Go), source: r.Pack);
        for (uint i = 1; i <= ServerBlockLimits.HudPanels - 1; i++) r.Show(10 + i, Hud("x"), source: r.Pack);
        Assert.That((r.State.Word("number"), r.State.Filling("p0")?.Number), Is.EqualTo(((object) 2, (uint?) 1)), "the newest");
        r.Draw();
        r.Pass(1);
        r.State.Switch(r.Pack, false);
        Assert.That((r.State.Word("number"), r.State.Filling("p0")), Is.EqualTo(((object) 1, (HeldPanel) null)));
        Assert.That(r.State.Press(r.Panel(1, r.Pack), "do", "", "go", r.Gate.Now), Is.False);
        Assert.That(r.FromPack, Is.Empty, "the server is not told");
        r.State.Switch(r.Pack, true);
        Assert.That(r.State.Filling("p0")?.Number, Is.EqualTo(1u), "what it gave is still there");
        r.State.Switch(r.Pack, false);
        r.Show(1, Hud("a"));
        r.Show(2, Hud("b"));
        r.Show(3, Hud("c"));
        Assert.That(r.State.Panels.Count(p => p.Source == r.Wire), Is.EqualTo(3), "what is not seen keeps nobody out");
    }

    [TestCase(true, true, true)]
    [TestCase(true, false, false)]
    [TestCase(false, false, true)]
    [TestCase(false, true, false)]
    public void ThePlayersSwitchesHideAKindAndKeepIt(bool hideAll, bool panels, bool marks)
    {
        var r = new Rig();
        r.Word("number", "1");
        r.Show(1, Hud("a", Go));
        r.Show(2, At("p0", Go));
        r.Put(1);
        var (panel, mark) = (r.Panel(1), r.State.Marks.Single());
        r.Draw();
        r.Pass(1);
        Assert.That((r.State.Shows(panel), r.State.Shows(mark)), Is.EqualTo((true, true)));
        var (panelsBefore, marksBefore) = (r.State.PanelsVersion, r.State.MarksVersion);
        var wishes = new ServerBlockWishes(hideAll, panels, marks);
        r.State.Wishes = wishes;
        bool seesPanels = panels && !hideAll, seesMarks = marks && !hideAll;
        Assert.That((r.State.Shows(panel), r.State.Shows(mark)), Is.EqualTo((seesPanels, seesMarks)));
        Assert.That((r.State.PanelsVersion != panelsBefore, r.State.MarksVersion != marksBefore), Is.EqualTo((!seesPanels, !seesMarks)), "only what changed is drawn again");
        Assert.That(r.State.Filling("p0")?.Number, Is.EqualTo(seesPanels ? 2u : (uint?) null));
        Assert.That(r.State.Word("number"), Is.EqualTo(1), "a word is part of the game's text and stays");
        Assert.That((r.State.Panels.Count, r.State.Marks.Count), Is.EqualTo((2, 1)), "kept");
        r.Draw();
        r.Pass(1);
        r.Sent.Clear();
        Assert.That(r.State.Press(panel, "do", "", "go", r.Gate.Now), Is.EqualTo(seesPanels));
        Assert.That(r.Sent, Has.Count.EqualTo(seesPanels ? 1 : 0));
        (panelsBefore, marksBefore) = (r.State.PanelsVersion, r.State.MarksVersion);
        r.State.Wishes = wishes;
        Assert.That((r.State.PanelsVersion, r.State.MarksVersion), Is.EqualTo((panelsBefore, marksBefore)), "the same again is nothing");
        r.State.Wishes = ServerBlockWishes.All;
        Assert.That((r.State.Shows(panel), r.State.Shows(mark), r.State.Filling("p0")?.Number), Is.EqualTo((true, true, (uint?) 2)));
    }

    /// <summary>The server learns of a hidden panel what it learns of a covered one, and no faster; of the switch itself it learns nothing.</summary>
    [Test]
    public void HideAllIsToldAsNotShown()
    {
        var r = new Rig();
        r.Show(1, Hud("a"));
        r.State.Sight(r.Panel(1), true);
        r.Pass(3);
        r.Sent.Clear();
        for (int i = 0; i < 9; i++)
        {
            r.State.Wishes = ServerBlockWishes.All with { HideAll = i % 2 == 0 };
            r.State.Tick();
        }
        Assert.That(r.Sent, Is.EqualTo(new ServerBlockOut[] { new ServerBlockAsked(ServerBlockSight.Hidden, 1) }));
        r.Pass(3);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        r.State.Wishes = ServerBlockWishes.All;
        r.Pass(3);
        Assert.That(r.Sent.Skip(1), Is.EqualTo(new ServerBlockOut[] { new ServerBlockAsked(ServerBlockSight.Shown, 1) }));
        r.State.Wishes = new(false, true, false);
        r.Pass(3);
        Assert.That(r.Sent, Has.Count.EqualTo(2), "marks are not told of");
    }

    [Test]
    public void HideAllIsThereWhileSomethingCanBeHidden()
    {
        var r = new Rig();
        r.Word("number", "1");
        Assert.That(r.State.CanHide, Is.False, "words alone");
        r.Put(1);
        Assert.That(r.State.CanHide, Is.True);
        r.State.Wishes = ServerBlockWishes.All with { HideAll = true };
        Assert.That(r.State.CanHide, Is.True, "and to bring it back");
        r.Marks([new(ServerBlockMark.Act.RemoveAll, 0, null, 0, 0, 0)]);
        Assert.That(r.State.CanHide, Is.False);
        r.Show(1, Hud("a"));
        Assert.That((r.State.CanHide, r.State.Shows(r.Panel(1))), Is.EqualTo((true, false)), "what comes later is hidden too");
        r.State.Closes(r.Wire);
        Assert.That(r.State.CanHide, Is.False);
    }

    [Test]
    public void AFloodCountsAgainstTheSourceItComesFrom()
    {
        var r = new Rig();
        r.State.Opens(r.Pack);
        r.Show(1, Hud("a"), source: r.Pack);
        r.Put(1);
        for (int i = 0; i < 300; i++) r.Marks([new(ServerBlockMark.Act.Remove, 9, null, 0, 0, 0)], source: r.Pack);
        r.Put(2, source: r.Pack);
        Assert.That(r.State.Marks.Select(m => m.Source), Is.EqualTo(new[] { r.Wire }));
        r.Put(2);
        Assert.That(r.State.Marks, Has.Count.EqualTo(2));
    }

    [Test]
    public void TheNameOfASourceIsOnePlainLine()
    {
        var source = new ServerBlockSource("x", _ => { });
        Assert.That(source.Name, Is.Empty);
        source.Name = "My server";
        Assert.That(source.Name, Is.EqualTo("My server"));
        foreach (string bad in new[] { null, "a\nb", "a\u202Eb", "a\u200Bb" })
        {
            source.Name = bad;
            Assert.That(source.Name, Is.Empty);
        }
    }

    // Everything at its limit at once: nothing throws, and what is held is what the limits say.
    [Test]
    public void AtAllLimitsAtOnceTheStateHolds()
    {
        var r = new Rig();
        for (uint i = 0; i < 3; i++) r.Show(1 + i, Hud("a", more: ""","values":[{"id":"v","count":1000}]"""));
        for (uint i = 0; i < 3; i++) r.Show(10 + i, Long(At($"p{i}"), ServerBlockLimits.PlaceBody));
        for (uint i = 1; i <= 256; i++) { r.Put(i); r.Put(1000 + i, show: "tag"); r.Now += 0.1; }
        for (int i = 0; i < 300; i++) { r.Values(1 + (uint) (i % 3), One(i, number: i % 1000)); r.Now += 0.1; r.State.Tick(); }
        r.Word("number", "1");
        Assert.That((r.State.Panels.Count, r.State.Marks.Count, r.State.Word("number")), Is.EqualTo((6, 512, (object) 1)));
        Assert.That(r.State.TakeTrouble(), Is.Null);
    }

    [Test]
    public void AFrameAllocatesNothing()
    {
        var r = new Rig();
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 100; i++) r.State.Tick(); }), Is.Zero, "with nothing there");
        for (uint i = 1; i <= 3; i++) r.Show(i, Hud("a", more: ""","values":[{"id":"v","count":100}]"""));
        for (uint i = 1; i <= 50; i++) { r.Put(i, ""","seconds":80000"""); r.Now += 0.1; }
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 100; i++) { r.Now += 0.016; r.State.Tick(); } }), Is.Zero);
    }

    [Test]
    public void ManyBadBodiesCostNothingButThemselves()
    {
        byte[][] real =
        [
            Encoding.UTF8.GetBytes(Hud("a", Go + """,{"part":"list","id":"l","rows":[{"id":"r","title":"T","button":{"id":"b","text":"B"}}]}""", ""","values":[{"id":"v","count":5}],"foot":[{"id":"f","text":"F"}]""")),
            Encoding.UTF8.GetBytes(At("salon/2", """{"part":"table","v":1,"columns":[{"title":"A"}],"rows":[{"id":"r","cells":["1"]}]},{"part":"bar","value":1,"of":2}""")),
            Encoding.UTF8.GetBytes("""{"id":1,"at":{"map":1,"x":1,"y":2,"z":3},"show":["world"],"picture":{"sign":"star"},"text":"Here","seconds":5}"""),
            Encoding.UTF8.GetBytes("""{"at":{"object":7},"show":["tag"],"picture":{"pack":"a/b.png"}}"""),
            "5"u8.ToArray(),
        ];
        var r = new Rig();
        int shown = 0, put = 0, words = 0;
        var cost = HostileBytes.Try(real, 350_000, body =>
        {
            r.State.Take(r.Wire, new ServerBlockMessage.Show(1, 1, false, body, null) { Bytes = body.Length });
            if (r.Panel(1) != null) shown++;
            r.State.Take(r.Wire, new ServerBlockMessage.Marks([new(ServerBlockMark.Act.Put, 1, body, 0, 0, 0)]) { Bytes = body.Length });
            if (r.State.Marks.Count > 0) put++;
            r.State.Take(r.Wire, new ServerBlockMessage.Word("number", false, body));
            if (r.State.Word("number") != null) words++;
            r.Now += 10;
            r.State.Tick();
            r.State.Connected();
            r.State.Opens(r.Wire);
        });
        TestContext.Out.WriteLine($"{cost}, {shown} panels, {put} marks, {words} words");
        Assert.That(new[] { shown, put, words }, Is.All.GreaterThan(200), "some changed bytes still are a body");
        Assert.That(cost.Longest, Is.LessThan(TimeSpan.FromMilliseconds(50)));
        Assert.That(cost.MostBytes, Is.LessThan(1 << 20));
    }
}
