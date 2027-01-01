using System.Text;
using System.Text.RegularExpressions;
using Ms2.Net.Packets;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What a server's description of a window may hold (docs/server-windows.md).</summary>
public class ServerWindowReaderTests
{
    internal sealed class Names : IServerWindowNames
    {
        public string Key(string key, IReadOnlyList<string> args) => key == "s_gone" ? null : key + "(" + string.Join("|", args) + ")";
        public string Item(int id) => id == 1 ? null : "item " + id;
        public string Npc(int id) => "npc " + id;
        public string Map(int id) => "map " + id;
        public string Player(string name) => "player " + name;
        public string Number(long value) => value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        public string Pack(string key) => key == "here" ? "own" : null;
    }

    internal static WindowDescription Read(string json) => WindowReader.Window(WindowReader.Tree(Encoding.UTF8.GetBytes(json)));
    static string Page => File.ReadAllText(Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "docs", "server-windows.md")));

    /// <summary>The windows the page shows to other servers are windows this client opens.</summary>
    internal static List<string> PageWindows() =>
        Regex.Matches(Page, "```json\n(.*?)```", RegexOptions.Singleline).Select(m => m.Groups[1].Value).Where(j => j.Contains("\"title\"")).ToList();

    [Test]
    public void EveryWindowOfThePageReads()
    {
        var windows = PageWindows();
        Assert.That(windows, Has.Count.EqualTo(6));
        foreach (string json in windows)
        {
            var w = Read(json);
            Assert.That((w.Unknown, w.Lacks), Is.EqualTo((false, (string) null)), json);
            Assert.That(w.All.Count(), Is.GreaterThan(0));
        }
        var shop = Read(windows.Single(w => w.Contains("Festival stall")));
        Assert.That(shop.Button("goods", "g1", "buy").Cost, Is.EqualTo(new ServerCost(ServerCostKind.Item, 30000611, 20, "amount")));
        Assert.That(shop.Button("goods", "g2", "buy").On, Is.False);
        Assert.That(shop.Entries.Select(e => e.Id), Is.EqualTo(new[] { "amount" }));
    }

    /// <summary>The kinds the hello names are the kinds of the page's table, and the limits are the page's.</summary>
    [Test]
    public void ThePageAndTheClientNameTheSameKinds()
    {
        string table = Page[Page.IndexOf("| Kind | Fields |", StringComparison.Ordinal)..];
        table = table[..table.IndexOf("\n\n", StringComparison.Ordinal)];
        Assert.That(Regex.Matches(table, "^\\| `(\\w+)` \\|", RegexOptions.Multiline).Select(m => m.Groups[1].Value), Is.EqualTo(WindowDescription.Kinds));
    }

    [Test]
    public void TextsComeInThePlayersLanguage()
    {
        string Shown(string text) => ((ServerPart.Words) Read($$"""{"title":"t","parts":[{"part":"text","text":{{text}}}]}""").Parts[0]).Text.In(new Names());
        Assert.Multiple(() =>
        {
            Assert.That(Shown("\"a\\nb <b>\""), Is.EqualTo("a\nb <b>"));
            Assert.That(Shown("""{"key":"s_x","args":["a",{"item":20},{"number":18250}]}"""), Is.EqualTo("s_x(a|item 20|18,250)"));
            Assert.That(Shown("""{"key":"s_gone"}"""), Is.EqualTo("s_gone"));
            Assert.That(Shown("""{"item":1}"""), Is.EqualTo("1"));
            Assert.That(Shown("""{"npc":3}"""), Is.EqualTo("npc 3"));
            Assert.That(Shown("""{"player":"Anna"}"""), Is.EqualTo("player Anna"));
            Assert.That(Shown("""{"map":4}"""), Is.EqualTo("map 4"));
            Assert.That(Shown("""{"pack":"here","plain":"p"}"""), Is.EqualTo("own"));
            Assert.That(Shown("""{"pack":"there","plain":"p"}"""), Is.EqualTo("p"));
            Assert.That(new ServerText.Plain("a\nb").Line(new Names()), Is.EqualTo("a b"));
        });
        Assert.That(WindowLimits.Cut("abcdef", 4), Is.EqualTo("abc…"));
        Assert.That(WindowLimits.Cut("😀😀😀😀", 4), Is.EqualTo("😀😀😀😀"), "a pair is one character");
        Assert.That(WindowLimits.Cut("😀😀😀😀😀", 4), Is.EqualTo("😀😀😀…"));
    }

    /// <summary>A window with everything the page has, written from the page alone, and a change of it: both are taken as they are.</summary>
    const string Harvest = """
        {
          "title": "Harvest exchange",
          "needs": ["table", "choice"],
          "tab": "give",
          "parts": [
            { "part": "countdown", "id": "end", "text": "Closes in", "seconds": 86400, "over": "The exchange is closed." },
            { "part": "bar", "id": "server.total", "text": "All players together", "value": 41250, "of": 100000 }
          ],
          "tabs": [
            { "id": "give", "title": "Hand in", "parts": [
              { "part": "text", "style": "heading", "text": "Hand in crops" },
              { "part": "text", "id": "have", "text": { "key": "s_harvest_have", "args": [ { "item": 20000027 }, { "number": 1200 } ] } },
              { "part": "choice", "id": "crop", "text": "Crop", "value": "wheat", "options": [
                { "id": "wheat", "text": "Wheat" }, { "id": "corn", "text": "Corn" }, { "id": "item", "text": { "item": 20000028 } } ] },
              { "part": "number", "id": "amount", "text": "Bundles", "min": 0, "max": 500, "value": 10, "step": 10 },
              { "part": "buttons", "id": "do", "buttons": [
                { "id": "give", "text": "Hand in", "cost": { "mesos": 100, "times": "amount" }, "ask": "Handed in crops do not come back." },
                { "id": "all", "text": "Hand in all", "on": false, "why": "Your bag holds no crops." } ] }
            ] },
            { "id": "rank", "title": { "pack": "harvest.rank", "plain": "Best farmers" }, "parts": [
              { "part": "table", "id": "top", "empty": "Nobody yet.", "columns": [
                { "title": "Place", "side": "right" }, { "title": "Name", "wide": 3 }, { "title": "Home", "wide": 2 }, { "title": "Bundles", "side": "right" } ],
                "rows": [
                  { "id": "p1", "cells": [ { "number": 1 }, "Anna", { "map": 2000023 }, { "number": 8100 } ] },
                  { "id": "p2", "cells": [ { "number": 2 }, "Ben", "", { "number": 700 } ], "mark": true } ] },
              { "part": "text", "style": "small", "text": "The list is made anew every hour.\nTies: the earlier one stands first." }
            ] },
            { "id": "prize", "title": "Prizes", "parts": [
              { "part": "picture", "picture": { "pack": "harvest/cart.png" }, "text": "First prize" },
              { "part": "items", "items": [ { "item": 20000027, "rank": 3, "count": 50 }, { "item": 20000028 } ] },
              { "part": "list", "id": "steps", "rows": [
                { "id": "s1", "picture": { "sign": "lock" }, "title": "50 bundles", "text": "Everybody who hands in 50", "value": 10, "of": 50, "seconds": 3600, "items": [ { "item": 20000027 } ],
                  "button": { "id": "take", "text": "Take", "on": false, "why": "40 bundles are missing" } },
                { "id": "s2", "title": "Just being here", "button": { "id": "take", "text": "Take" }, "mark": true } ] }
            ] }
          ],
          "foot": [ { "id": "help", "text": "How it works" } ]
        }
        """;
    const string HarvestChange = """
        { "remove": ["steps/s2"], "set": [ { "id": "steps/s1", "value": 50, "seconds": null, "mark": true, "button": { "id": "take", "text": "Take" } }, { "id": "server.total", "value": 41260 }, { "id": "end", "seconds": 86000 }, { "id": "top/p2", "cells": [ { "number": 2 }, "Ben", "", { "number": 710 } ] }, { "id": "foot", "buttons": [] }, { "id": "window", "title": "Harvest exchange, day 2" }, { "id": "amount", "max": 50, "value": 20 }, { "id": "rank", "title": "Farmers" } ],
          "add": [ { "to": "steps", "at": 1, "row": { "id": "s2", "title": "Again tomorrow" } }, { "to": "top", "row": { "id": "p3", "cells": [ "3", "Cleo", "", "5" ] } } ] }
        """;

    [Test]
    public void AWindowWrittenFromThePageAloneIsTaken()
    {
        var sent = new List<object>();
        var state = new ServerWindowState(sent.Add, () => "en", () => 100) { Covered = () => false, Engaged = () => false };
        ServerWindowFixture.Connect(state);
        state.Take(new ServerWindowMessage.Offer(1, Encoding.UTF8.GetBytes("""{"entries":[{"id":"harvest","title":"Harvest"}]}""")));
        state.Ask("harvest");
        sent.Clear();
        state.Take(new ServerWindowMessage.Open(7, 1, ServerWindowCause.Act, 1, Encoding.UTF8.GetBytes(Harvest)));
        Assert.That(state.Shown, Is.Not.Null, state.TakeTrouble());
        var w = state.Shown.Now;
        Assert.That((w.Unknown, w.Lacks, w.Tabs.Count), Is.EqualTo((false, (string) null, 3)));
        Assert.That(w.Button("do", "", "give").Cost, Is.EqualTo(new ServerCost(ServerCostKind.Mesos, 0, 100, "amount")));
        state.Take(new ServerWindowMessage.Change(7, 2, Encoding.UTF8.GetBytes(HarvestChange)));
        Assert.That(state.TakeTrouble(), Is.Null);
        w = state.Shown.Now;
        Assert.That(w.Title.Line(new Names(), 40), Is.EqualTo("Harvest exchange, day 2"));
        Assert.That(w.Button("steps", "s1", "take").On, Is.True);
        Assert.That(w.All.OfType<ServerPart.List>().Single(l => l.Id == "steps").Rows.Select(r => r.Id), Is.EqualTo(new[] { "s1", "s2" }));
        Assert.That(w.Foot, Is.Empty);
        Assert.That(sent, Is.Empty, "neither Closed nor Again");
    }

    static string Parts(string parts) => $$"""{"title":"t","parts":[{{parts}}]}""";
    static string Many(int n, Func<int, string> each) => string.Join(",", Enumerable.Range(0, n).Select(each));

    static IEnumerable<TestCaseData> Bad()
    {
        static TestCaseData Case(string name, string json) => new TestCaseData(json).SetArgDisplayNames(name);
        yield return Case("no json", "{");
        yield return Case("a list", "[]");
        yield return Case("a comment", """{"title":"t"/**/}""");
        yield return Case("no title", """{"parts":[]}""");
        yield return Case("a title of 41", $$"""{"title":"{{new string('a', 41)}}"}""");
        yield return Case("a name twice", """{"title":"t","title":"u"}""");
        yield return Case("a name twice in an unknown field", """{"title":"t","later":{"a":1,"a":2}}""");
        yield return Case("17 deep", """{"title":"t","later":""" + new string('[', 16) + new string(']', 16) + "}");
        yield return Case("a control character", """{"title":"a\u0007"}""");
        yield return Case("an empty title", """{"title":""}""");
        yield return Case("a title of spaces", """{"title":" \u00a0\u3000\n"}""");
        yield return Case("a title of a character without a width", """{"title":"\u200b"}""");
        yield return Case("a filler for a letter", """{"title":"\u3164"}""");
        yield return Case("an empty pattern", """{"title":"\u2800"}""");
        yield return Case("a blank text of a button", Parts("""{"part":"buttons","id":"b","buttons":[{"id":"a","text":" "}]}"""));
        yield return Case("a blank tab", """{"title":"t","tabs":[{"id":"a","title":"\u200b "}]}""");
        yield return Case("a blank option", Parts("""{"part":"choice","id":"c","options":[{"id":"a","text":"a"},{"id":"b","text":""}]}"""));
        yield return Case("a style that is none", Parts("""{"part":"text","text":"a","style":5}"""));
        yield return Case("a tab character", """{"title":"a\tb"}""");
        yield return Case("a turn of the writing", """{"title":"a\u202eb"}""");
        yield return Case("half a pair", """{"title":"a\ud800"}""");
        yield return Case("a player without a name", """{"title":{"player":"\u200b"}}""");
        yield return Case("a player's name of two lines", """{"title":{"player":"a\nb"}}""");
        yield return Case("a player's name over the limit", $$$"""{"title":{"player":"{{{new string('a', WindowLimits.ShortText + 1)}}}"}}""");
        yield return Case("a tower of marks", """{"title":"a\u0301\u0301\u0301\u0301\u0301"}""");
        yield return Case("a part without a kind", Parts("""{"text":"a"}"""));
        yield return Case("a text of 501", Parts($$"""{"part":"text","text":"{{new string('a', 501)}}"}"""));
        yield return Case("a number as text", Parts("""{"part":"text","text":5}"""));
        yield return Case("a text object of nothing", Parts("""{"part":"text","text":{"url":"a"}}"""));
        yield return Case("a pack's text without plain", Parts("""{"part":"text","text":{"pack":"a"}}"""));
        yield return Case("a key with a dollar", Parts("""{"part":"text","text":{"key":"$a$"}}"""));
        yield return Case("a pack's picture up", Parts("""{"part":"picture","picture":{"pack":"../a.png"}}"""));
        yield return Case("a pack's picture from the root", Parts("""{"part":"picture","picture":{"pack":"/a.png"}}"""));
        yield return Case("a pack's picture with a scheme", Parts("""{"part":"picture","picture":{"pack":"http://a/a.png"}}"""));
        yield return Case("a pack's picture with a backslash", Parts("""{"part":"picture","picture":{"pack":"a\\b.png"}}"""));
        yield return Case("41 parts", Parts(Many(41, _ => """{"part":"text","text":"a"}""")));
        yield return Case("an id with a slash", Parts("""{"part":"text","id":"a/b","text":"a"}"""));
        yield return Case("an id of 41", Parts($$"""{"part":"text","id":"{{new string('a', 41)}}","text":"a"}"""));
        yield return Case("an id twice", Parts("""{"part":"text","id":"a","text":"a"},{"part":"text","id":"a","text":"a"}"""));
        yield return Case("a tab with a part's id", """{"title":"t","parts":[{"part":"text","id":"a","text":"a"}],"tabs":[{"id":"a","title":"a"}]}""");
        yield return Case("the name foot", Parts("""{"part":"text","id":"foot","text":"a"}"""));
        yield return Case("the name window", Parts("""{"part":"text","id":"window","text":"a"}"""));
        yield return Case("buttons without an id", Parts("""{"part":"buttons","buttons":[{"id":"a","text":"a"}]}"""));
        yield return Case("a list with a button without an id", Parts("""{"part":"list","rows":[{"id":"r","button":{"id":"a","text":"a"}}]}"""));
        yield return Case("4 buttons", Parts("""{"part":"buttons","id":"b","buttons":[""" + Many(4, i => $$"""{"id":"a{{i}}","text":"a"}""") + "]}"));
        yield return Case("a button twice", Parts("""{"part":"buttons","id":"b","buttons":[{"id":"a","text":"a"},{"id":"a","text":"a"}]}"""));
        yield return Case("on that is no truth", Parts("""{"part":"buttons","id":"b","buttons":[{"id":"a","text":"a","on":1}]}"""));
        yield return Case("7 tabs", """{"title":"t","tabs":[""" + Many(7, i => $$"""{"id":"a{{i}}","title":"a"}""") + "]}");
        yield return Case("a first tab that is not there", """{"title":"t","tabs":[{"id":"a","title":"a"}],"tab":"b"}""");
        yield return Case("201 rows in two lists", Parts("""{"part":"list","rows":[""" + Many(101, i => $$"""{"id":"a{{i}}"}""") + """]},{"part":"list","rows":[""" + Many(100, i => $$"""{"id":"a{{i}}"}""") + "]}"));
        yield return Case("a row twice", Parts("""{"part":"list","rows":[{"id":"a"},{"id":"a"}]}"""));
        yield return Case("a row without a cell", Parts("""{"part":"table","columns":[{"title":"a"},{"title":"b"}],"rows":[{"id":"a","cells":["a"]}]}"""));
        yield return Case("a column of width 5", Parts("""{"part":"table","columns":[{"title":"a","wide":5}],"rows":[]}"""));
        yield return Case("a choice of one", Parts("""{"part":"choice","id":"c","options":[{"id":"a","text":"a"}]}"""));
        yield return Case("a value under the smallest", Parts("""{"part":"number","id":"n","min":1,"max":5,"value":0}"""));
        yield return Case("a value between two steps", Parts("""{"part":"number","id":"n","min":1,"max":9,"step":5,"value":3}"""));
        yield return Case("a largest under the smallest", Parts("""{"part":"number","id":"n","min":5,"max":1,"value":5}"""));
        yield return Case("a number over 2147483647", Parts("""{"part":"number","id":"n","min":0,"max":2147483648,"value":0}"""));
        yield return Case("21 numbers", Parts(Many(21, i => $$"""{"part":"number","id":"n{{i}}","min":0,"max":1,"value":0}""")));
        yield return Case("a bar of 0", Parts("""{"part":"bar","value":0,"of":0}"""));
        yield return Case("a bar of a half", Parts("""{"part":"bar","value":0.5,"of":1}"""));
        yield return Case("9 items", Parts("""{"part":"items","items":[""" + Many(9, _ => """{"item":1}""") + "]}"));
        yield return Case("an item of rank 7", Parts("""{"part":"items","items":[{"item":1,"rank":7}]}"""));
        static string Cost(string cost) => Parts("""{"part":"text","id":"x","text":"x"},{"part":"buttons","id":"b","buttons":[{"id":"a","text":"a","cost":""" + cost + "}]}");
        yield return Case("a free cost", Cost("""{"mesos":0}"""));
        yield return Case("a cost over what is exact", Cost("""{"mesos":9007199254740992}"""));
        yield return Case("two costs", Cost("""{"mesos":1,"merets":1}"""));
        yield return Case("a cost of another money", Cost("""{"gems":1}"""));
        yield return Case("a cost times a text", Cost("""{"mesos":1,"times":"x"}"""));
        yield return Case("a cost times nothing", Cost("""{"mesos":1,"times":"y"}"""));
    }

    [TestCaseSource(nameof(Bad))]
    public void WhatThePageForbidsDoesNotRead(string json) => Assert.Throws<InvalidDataException>(() => Read(json));

    /// <summary>A text that is no UTF-8, or half a character, is found when the body arrives, also in a field this client does not read.</summary>
    [Test]
    public void ABrokenTextDoesNotRead([Values] bool half)
    {
        byte[] broken = half ? "\\ud800"u8.ToArray() : [0x8B];
        Assert.Throws<InvalidDataException>(() => WindowReader.Tree([.. "{\"title\":\"t\",\"later\":[{\"deep\":\"a"u8, .. broken, .. "\"}]}"u8]));
        Assert.Throws<InvalidDataException>(() => WindowReader.Window(WindowReader.Tree([.. "{\"title\":\"a"u8, .. broken, .. "\"}"u8])));
    }

    /// <summary>What a later page may add: a field is skipped, a part is left out, a needed part closes the window.</summary>
    /// <summary>Only what a player must see to know what a window or a press is needs something to see: a player's name in a table may be anything.</summary>
    [Test]
    public void ABlankCellReads() =>
        Assert.That(Read(Parts("""{"part":"table","columns":[{"title":""}],"rows":[{"id":"a","cells":[""]},{"id":"b","cells":["\u200b"]}]}""")).Parts, Has.Count.EqualTo(1));

    [Test]
    public void ALaterServerStillOpensAWindow()
    {
        var w = Read(Parts("""{"part":"text","text":"a","glow":[1,{"x":2}]},{"part":"other:wheel","id":"w"},{"part":"picture","picture":{"sign":"later"}},{"part":"picture","picture":{"film":1}}"""));
        Assert.That(w.Unknown, Is.True);
        Assert.That(w.Lacks, Is.Null);
        Assert.That(w.Parts, Has.Count.EqualTo(3));
        Assert.That(((ServerPart.Image) w.Parts[1]).Picture, Is.EqualTo(new ServerPicture()));
        Assert.That(((ServerPart.Image) w.Parts[2]).Picture, Is.EqualTo(new ServerPicture()));
        Assert.That(Read("""{"title":"t","needs":["list","other:wheel"]}""").Lacks, Is.EqualTo("other:wheel"));
    }

    [Test]
    public void AnOfferHoldsEightEntries()
    {
        static byte[] Offer(int n) => Encoding.UTF8.GetBytes("""{"entries":[""" + Many(n, i => $$"""{"id":"e{{i}}","title":"E{{i}}"}""") + "]}");
        Assert.That(WindowReader.Offer(Offer(8)).Select(e => e.Id), Is.EqualTo(Enumerable.Range(0, 8).Select(i => "e" + i)));
        Assert.Throws<InvalidDataException>(() => WindowReader.Offer(Offer(9)));
        Assert.Throws<InvalidDataException>(() => WindowReader.Offer("{}"u8.ToArray()));
        Assert.Throws<InvalidDataException>(() => WindowReader.Offer(null));
    }
}
