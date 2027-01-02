using System.Text;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Where the parts of a server's window stand (docs/server-windows.md, "How it is laid out"), and what is drawn anew.</summary>
public class ServerWindowLayoutTests
{
    /// <summary>Letters of ten in lines of sixteen.</summary>
    internal sealed class Ink : IServerWindowInk
    {
        public double Width(string text, ServerInk ink) => 10 * text.Split('\n').Max(l => l.Length);
        public double Height(string text, ServerInk ink, double width) => 16 * text.Split('\n').Sum(l => Math.Max(1, (int) Math.Ceiling(10.0 * l.Length / width)));
    }

    /// <summary>A typeface whose 0 is wider than its 8.</summary>
    sealed class WideZero : IServerWindowInk
    {
        public double Width(string text, ServerInk ink) => text.Sum(c => c == '0' ? 13 : 10);
        public double Height(string text, ServerInk ink, double width) => 16;
    }

    internal sealed class Rig
    {
        public double Now = 100;
        public readonly HeldWindow Held;
        public readonly ServerWindowView View = new();
        public readonly ServerWindowColumn Column;
        public readonly List<bool> Moved = [];
        public readonly List<string> Pressed = [];
        public readonly double Width;

        public Rig(string parts, double width = 400, ServerWindowSizes sizes = null, bool own = false, IServerWindowInk ink = null)
        {
            byte[] json = Encoding.UTF8.GetBytes(parts.TrimStart('{', ' ', '\n').StartsWith("\"title\"") ? parts : "{\"title\":\"t\",\"parts\":[" + parts + "]}");
            Held = new(1, 1, WindowReader.Tree(json), json.Length, Now, own ? static (_, _, _, _) => { } : null);
            Width = width;
            Column = new(sizes ?? new(), ink ?? new Ink());
            View.Clock = () => Now;
            View.Pressed = (p, r, b) => Pressed.Add(p + "/" + r + "/" + b);
            View.Moved = other => { Moved.Add(other); Relaid = Column.Place(View, Width); };
            View.Show(Held, new ServerWindowReaderTests.Names());
            Moved.Clear();
        }

        public bool Relaid;
        public List<ServerBlock> Blocks => Column.Blocks;
        public ServerPiece Piece(ServerPieceKind kind, int block = 0) => Blocks[block].Pieces.First(p => p.Kind == kind);
        public void Change(string json) { Held.Change(Held.Revision + 1, Encoding.UTF8.GetBytes(json), Now); View.Follow(); }

        /// <summary>Nothing stands outside of its block or over a neighbour, whatever is in it.</summary>
        public void Fits()
        {
            foreach (var b in Blocks)
                for (int i = 0; i < b.Pieces.Count; i++)
                {
                    var p = b.Pieces[i];
                    Assert.That((p.X >= 0, p.Y >= 0, p.X + p.W <= Width + 0.01, p.Y + p.H <= b.Height + 0.01), Is.EqualTo((true, true, true, true)), $"{b.Part}/{b.Row} {p}");
                    for (int j = 0; j < i; j++)
                    {
                        var q = b.Pieces[j];
                        bool apart = p.X + p.W <= q.X + 0.01 || q.X + q.W <= p.X + 0.01 || p.Y + p.H <= q.Y + 0.01 || q.Y + q.H <= p.Y + 0.01;
                        Assert.That(apart, Is.True, $"{b.Part}/{b.Row} {p} over {q}");
                    }
                }
        }
    }

    [Test]
    public void EveryWindowOfThePageFitsOnBothSurfaces([Values(260, 400, 560)] int width, [Values] bool phone)
    {
        foreach (string json in ServerWindowReaderTests.PageWindows())
        {
            var rig = new Rig(json, width, phone ? new() { Columns = 3 } : null);
            for (int t = 0; t < Math.Max(1, rig.View.Tabs); t++)
            {
                rig.View.ShowTab(t);
                rig.Fits();
                Assert.That(rig.Blocks, Is.Not.Empty);
                foreach (var e in rig.Held.Now.Entries.OfType<ServerPart.Choice>())
                {
                    if (rig.Blocks.FirstOrDefault(b => b.Part == e.Id) is not { } field) continue;
                    rig.View.Press(field, field.Pieces.First(p => p.Kind == ServerPieceKind.Field));
                    rig.Fits();
                    Assert.That(rig.Blocks.Count(b => b.Part == e.Id), Is.EqualTo(1 + e.Options.Count));
                    Assert.That(rig.View.CloseChoice(), Is.True);
                }
            }
            var foot = rig.Column.Layout.Buttons(rig.Held, rig.View.Names, WindowDescription.FootName, rig.View.Foot, width);
            for (int i = 0; i < foot.Count; i++)
                Assert.That((foot[i].X >= (i == 0 ? 0 : foot[i - 1].X + foot[i - 1].W), foot[i].X + foot[i].W <= width + 0.01), Is.EqualTo((true, true)));
        }
    }

    [Test]
    public void AButtonStandsUnderTheTextsWhereItWouldLeaveThemLessThanHalf()
    {
        const string row = """{"part":"list","id":"l","rows":[{"id":"a","title":"Title","text":"A text of the row","picture":{"npc":5},"button":{"id":"b","text":"Get it now"}}]}""";
        var wide = new Rig(row, 480);
        ServerPiece text = wide.Piece(ServerPieceKind.Text), button = wide.Piece(ServerPieceKind.Button);
        Assert.That(button.X, Is.GreaterThan(text.X + text.W));
        Assert.That(button.X + button.W, Is.EqualTo(480 - wide.Column.Sizes.Pad));
        var narrow = new Rig(row, 260);
        (text, button) = (narrow.Piece(ServerPieceKind.Text), narrow.Piece(ServerPieceKind.Button));
        Assert.That(button.Y, Is.GreaterThan(text.Y + text.H));
        Assert.That(narrow.Blocks[0].Height, Is.GreaterThan(wide.Blocks[0].Height));
    }

    /// <summary>A header that ends right and one that begins left behind it do not read as one ("Rank Name").</summary>
    [Test]
    public void AColumnThatEndsRightStandsApartFromTheNext([Values] bool phone)
    {
        var rig = new Rig("""
            {"part":"table","id":"t","columns":[{"title":"Rank","side":"right"},{"title":"Name","wide":3},{"title":"Points","side":"right"}],
             "rows":[{"id":"1","cells":["1000","Ann","60"]}]}
            """, 400, phone ? new() { Columns = 3 } : null);
        rig.Fits();
        foreach (var b in rig.Blocks)
        {
            double Between(int i) => b.Pieces[i].X - b.Pieces[i - 1].X - b.Pieces[i - 1].W;
            Assert.That((Between(1), Between(2)), Is.EqualTo((rig.Column.Sizes.Space * 3, rig.Column.Sizes.Space)).Within(.01));
            Assert.That(b.Pieces[^1].X + b.Pieces[^1].W, Is.EqualTo(400 - rig.Column.Sizes.Pad).Within(.01), "the last column still ends at the edge");
        }
    }

    [Test]
    public void ATableOfManyColumnsIsCardsOnAPhone()
    {
        const string table = """
            {"part":"table","id":"t","columns":[{"title":"Name"},{"title":"Level","side":"right"},{"title":"Map"},{"title":"Time","side":"right"}],
             "rows":[{"id":"1","cells":["Ann","60","Tria","1:20"]},{"id":"2","cells":["Bo","","Ellinia","2:20"],"mark":true}]}
            """;
        var pc = new Rig(table);
        Assert.That(pc.Blocks.Select(b => b.Row), Is.EqualTo(new[] { "", "1", "2" }));
        Assert.That(pc.Blocks[1].Pieces.Select(p => p.Text), Is.EqualTo(new[] { "Ann", "60", "Tria", "1:20" }));
        Assert.That(pc.Blocks[1].Pieces[1].Side, Is.EqualTo(ServerSide.Right));
        Assert.That(pc.Blocks[1].Pieces.Select(p => p.X), Is.EqualTo(pc.Blocks[0].Pieces.Select(p => p.X)));
        var phone = new Rig(table, 400, new() { Columns = 3 });
        Assert.That(phone.Blocks.Select(b => b.Row), Is.EqualTo(new[] { "1", "2" }));
        Assert.That(phone.Blocks[0].Pieces.Select(p => p.Text), Is.EqualTo(new[] { "Ann", "Level: 60", "Map: Tria", "Time: 1:20" }));
        Assert.That(phone.Blocks[1].Pieces.Select(p => p.Text), Is.EqualTo(new[] { "Bo", "Map: Ellinia", "Time: 2:20" }));
        Assert.That(phone.Blocks[1].Mark, Is.True);
    }

    [Test]
    public void AChoiceOpensUnderItsLineAndClosesWithTheOption()
    {
        var rig = new Rig("""{"part":"choice","id":"c","text":"Pick","value":"b","options":[{"id":"a","text":"First"},{"id":"b","text":"Second"}]},{"part":"text","text":"after"}""");
        Assert.That(rig.Piece(ServerPieceKind.Field).Text, Is.EqualTo("Second"));
        Assert.That(rig.Blocks, Has.Count.EqualTo(2));
        rig.View.Press(rig.Blocks[0], rig.Piece(ServerPieceKind.Field));
        Assert.That(rig.Blocks.Select(b => b.Row), Is.EqualTo(new[] { "", "a", "b", "" }));
        Assert.That((rig.Piece(ServerPieceKind.Option, 1).Chosen, rig.Piece(ServerPieceKind.Option, 2).Chosen), Is.EqualTo((false, true)));
        rig.View.Press(rig.Blocks[1], rig.Piece(ServerPieceKind.Option, 1));
        Assert.That((rig.Blocks.Count, rig.Piece(ServerPieceKind.Field).Text), Is.EqualTo((2, "First")));
        // the option that is chosen already closes them as well
        rig.View.Press(rig.Blocks[0], rig.Piece(ServerPieceKind.Field));
        rig.View.Press(rig.Blocks[1], rig.Piece(ServerPieceKind.Option, 1));
        Assert.That(rig.Blocks, Has.Count.EqualTo(2));
        // a choice that is gone does not open the next one with its name
        rig.View.Press(rig.Blocks[0], rig.Piece(ServerPieceKind.Field));
        rig.Change("""{"remove":["c"]}""");
        Assert.That((rig.Blocks.Count, rig.View.IsOpen("c")), Is.EqualTo((1, false)));
        Assert.That(rig.Pressed, Is.Empty);
    }

    [Test]
    public void ANumberStepsAndSlides()
    {
        var rig = new Rig("""{"part":"number","id":"n","text":"Amount","min":1,"max":99,"step":2,"value":3},{"part":"number","id":"few","min":1,"max":5,"value":1}""");
        string Value() => rig.Piece(ServerPieceKind.Value).Text;
        rig.View.Press(rig.Blocks[0], rig.Piece(ServerPieceKind.More));
        Assert.That(Value(), Is.EqualTo("5"));
        Assert.That((rig.Relaid, rig.Column.Changed), Is.EqualTo((false, new List<int> { 0 })).Using<(bool, List<int>)>((a, b) => a.Item1 == b.Item1 && a.Item2.SequenceEqual(b.Item2)));
        rig.View.Press(rig.Blocks[0], rig.Piece(ServerPieceKind.Less), 10);
        Assert.That((Value(), rig.Piece(ServerPieceKind.Less).Off), Is.EqualTo(("1", true)));
        rig.View.Slide("n", 1);
        Assert.That((Value(), rig.Piece(ServerPieceKind.More).Off, rig.Piece(ServerPieceKind.Track).Share), Is.EqualTo(("99", true, 1.0)));
        rig.View.Slide("n", 0.5);
        Assert.That(int.Parse(Value()) % 2, Is.EqualTo(1));
        Assert.That(rig.Blocks[1].Pieces.Any(p => p.Kind == ServerPieceKind.Track), Is.False, "few steps need no track");
        Assert.That(rig.View.Warning, Is.EqualTo(ServerWindowView.PasswordKey));
        Assert.That(new Rig("""{"part":"text","text":"a"}""").View.Warning, Is.Empty);
    }

    // number n put into each '#' of a piece, the pieces in a row
    static string Each(int count, string piece) => string.Join(",", Enumerable.Range(0, count).Select(n => piece.Replace("#", n.ToString())));
    static string Keys(int buttons) => string.Join(",", Enumerable.Range(0, buttons).Chunk(3).Select((row, i) =>
        "{\"part\":\"buttons\",\"id\":\"k" + i + "\",\"buttons\":[" + string.Join(",", row.Select(n => """{"id":"b#","text":"#"}""".Replace("#", n.ToString()))) + "]}"));
    static string Rows(int rows) => """{"part":"list","id":"l","rows":[""" + Each(rows, """{"id":"r#","title":"Row","button":{"id":"b","text":"#","on":false,"why":"Later"}}""") + "]}";
    static string Answers(int answers) => """{"part":"choice","id":"c","options":[""" + Each(answers, """{"id":"o#","text":"#"}""") + "]}";

    static IEnumerable<TestCaseData> Pads()
    {
        yield return new(Keys(9), false);
        yield return new(Keys(10), true);
        yield return new(Rows(9), false);
        yield return new(Rows(10), true);
        yield return new(Answers(9), false);
        yield return new(Answers(10), true);
        yield return new(Keys(4) + "," + Rows(3) + "," + Answers(2), false);
        yield return new(Keys(4) + "," + Rows(3) + "," + Answers(3), true);
        yield return new("""{"title":"t","parts":[""" + Keys(6) + """],"foot":[{"id":"x","text":"0"},{"id":"y","text":"9"},{"id":"z","text":"8"}]}""", false);
        yield return new("""{"title":"t","parts":[""" + Keys(7) + """],"foot":[{"id":"x","text":"0"},{"id":"y","text":"9"},{"id":"z","text":"8"}]}""", true);
        yield return new("""{"title":"t","tabs":[{"id":"a","title":"A","parts":[""" + Keys(5) + """]},{"id":"b","title":"B","parts":[""" + Rows(5) + """]}]}""", true);
    }

    /// <summary>Ten buttons are a number pad as well as a number part is.</summary>
    [TestCaseSource(nameof(Pads))]
    public void WhatCouldBeANumberPadHasThePasswordLine(string parts, bool has)
    {
        var rig = new Rig(parts);
        Assert.That(rig.View.Warning, Is.EqualTo(has ? ServerWindowView.PasswordKey : ""));
    }

    /// <summary>A server cannot take the line away from under a player, nor by sending the window anew.</summary>
    [Test]
    public void ThePasswordLineStaysUntilTheWindowCloses([Values("number", "keys")] string what)
    {
        var rig = new Rig(what == "keys" ? Rows(10) : """{"part":"number","id":"l","text":"Amount","min":1,"max":9,"value":3},{"part":"text","text":"a"}""");
        Assert.That(rig.View.Warning, Is.EqualTo(ServerWindowView.PasswordKey));
        rig.Change(what == "keys" ? """{"remove":["l/r9","l/r8"]}""" : """{"remove":["l"]}""");
        Assert.That(rig.Held.Now.CouldTakeAPin, Is.False);
        Assert.That(rig.View.Warning, Is.EqualTo(ServerWindowView.PasswordKey));
        byte[] json = Encoding.UTF8.GetBytes("""{"title":"t","parts":[{"part":"text","text":"a"}]}""");
        var tree = WindowReader.Tree(json);
        rig.Held.Renew(7, tree, WindowReader.Window(tree), json.Length, rig.Now);
        rig.View.Follow();
        Assert.That(rig.View.Warning, Is.EqualTo(ServerWindowView.PasswordKey));
        Assert.That(new Rig("""{"part":"text","text":"a"}""").View.Warning, Is.Empty, "the next window has its own");
    }

    [Test]
    public void ACountdownTicksItsOwnBlockAndItsEndTakesThePlace()
    {
        var rig = new Rig("""{"part":"text","text":"a"},{"part":"countdown","id":"c","text":"Ends in","seconds":3,"over":"It is over"}""");
        var ticked = rig.Column.Ran;
        bool Tick(double seconds) { rig.Now += seconds; return rig.Column.Tick(rig.View); }
        Assert.That((Tick(0.2), ticked.Count), Is.EqualTo((false, 0)), "2.8 seconds still say 3");
        Assert.That((Tick(1), ticked.Single()), Is.EqualTo((false, 1)));
        Assert.That((Tick(0), ticked.Count), Is.EqualTo((false, 0)));
        Assert.That(Tick(2), Is.True);
        rig.View.Again();
        Assert.That(rig.Blocks[1].Pieces.Select(p => (p.Kind, p.Text)), Is.EqualTo(new[] { (ServerPieceKind.Text, "It is over") }));
        Assert.That(rig.Column.Counts, Is.False);
    }

    [TestCase(0, "0:00")]
    [TestCase(-5, "0:00")]
    [TestCase(59.2, "1:00")]
    [TestCase(3599, "59:59")]
    [TestCase(3600, "1:00:00")]
    [TestCase(90061, "25:01:01")]
    public void AClockSaysHoursOnlyWhereThereAreSome(double left, string text)
    {
        Assert.That(ServerWindowLayout.Clock(left), Is.EqualTo(text));
    }

    /// <summary>The room beside the text holds every time the clock runs through, whichever digit is the widest.</summary>
    [Test]
    public void AClockHasRoomForItsWidestTime()
    {
        var ink = new WideZero();
        var rig = new Rig("""{"part":"countdown","id":"c","text":"Ends in","seconds":172800}""", ink: ink);
        var time = rig.Piece(ServerPieceKind.Time);
        foreach (double left in new[] { 172800, 172799, 108000, 72000, 36000, 0.0 })
            Assert.That(ink.Width(ServerWindowLayout.Clock(left), time.Ink), Is.LessThanOrEqualTo(time.W), ServerWindowLayout.Clock(left));
    }

    /// <summary>A change of the server draws only what looks different.</summary>
    [Test]
    public void AChangeOfOneRowDrawsOneRow()
    {
        string rows = string.Join(',', Enumerable.Range(0, 50).Select(i => $$"""{"id":"r{{i}}","title":"Row {{i}}","value":1,"of":9}"""));
        var rig = new Rig($$"""{"part":"list","id":"l","rows":[{{rows}}]}""");
        rig.Change("""{"set":[{"id":"l/r7","value":2}]}""");
        Assert.That((rig.Relaid, string.Join(',', rig.Column.Changed)), Is.EqualTo((false, "7")));
        Assert.That(rig.Moved, Is.EqualTo(new[] { false }));
        rig.Change("""{"remove":["l/r7"]}""");
        Assert.That((rig.Relaid, rig.Blocks.Count), Is.EqualTo((true, 49)));
    }

    [Test]
    public void AButtonThatIsOffSaysWhyAndSendsNothing()
    {
        var rig = new Rig("""{"part":"buttons","id":"b","buttons":[{"id":"on","text":"On"},{"id":"why","text":"Off","on":false,"why":"Not yet"},{"id":"off","text":"Off","on":false}]}""");
        foreach (var p in rig.Blocks[0].Pieces) rig.View.Press(rig.Blocks[0], p);
        Assert.That(rig.Pressed, Is.EqualTo(new[] { "b//on" }));
        Assert.That((rig.View.Line, rig.View.LineIsGood), Is.EqualTo(("Not yet", false)));
        Assert.That(rig.View.WhyOff("b", "", "off"), Is.Null);
    }

    [Test]
    public void AnotherWindowOrTabBeginsAtItsTopAndAChangeDoesNot()
    {
        var rig = new Rig("""{"title":"t","tabs":[{"id":"a","title":"A","parts":[{"part":"text","id":"x","text":"1"}]},{"id":"b","title":"B","parts":[{"part":"text","text":"2"}]}]}""");
        rig.Change("""{"set":[{"id":"x","text":"3"}]}""");
        rig.View.ShowTab(1);
        rig.View.Follow();
        Assert.That(rig.Moved, Is.EqualTo(new[] { false, true }));
        Assert.That(rig.Piece(ServerPieceKind.Text).Text, Is.EqualTo("2"));
    }
}
