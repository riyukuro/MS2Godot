using System.Text;
using Ms2.Net.Packets;
using Ms2.Ui.ServerBlocks;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The bodies of panels and the table of what a server can name (docs/server-blocks.md).</summary>
public class ServerBlockReaderTests
{
    static readonly ServerBlockTable Table = ServerBlockStateTests.Table();

    static ServerBlockPanel Read(string json) => ServerBlockReader.Panel(Table, Encoding.UTF8.GetBytes(json));
    static void Refused(string json, string why = null) => Assert.Throws<InvalidDataException>(() => Read(json), why ?? json);

    [Test]
    public void APanelNamesItsPlaceAndVersions()
    {
        static string At(string where) => $$"""{"id":"a","where":"{{where}}","parts":[]}""";
        Assert.That(Read(At("hud")).Place.IsHud);
        Assert.That(Read(At("place:salon")).Place.Version, Is.EqualTo(1));
        Assert.That(Read(At("place:salon/1")).Place.Hands, Is.EqualTo(new[] { "colour" }));
        Assert.That(Read(At("place:salon/2")).Place.Hands, Is.Empty);
        foreach (string none in new[] { "", "place:", "place:hud", "place:salon/3", "place:salon/", "place:salon/+1", "place:salon/999", "place:mark.world", "salon", "HUD" }) Refused(At(none));
        Refused("""{"id":"a","parts":[]}""");
        Refused("""{"where":"hud","parts":[]}""", "no id");
    }

    // Unlike a window, which leaves out a part it does not know: the hello said what there is, so a server that sends another is wrong.
    [Test]
    public void APartTheClientDidNotNameIsRefused()
    {
        static string With(string part, string where = "hud") => $$"""{"id":"a","where":"{{where}}","parts":[{{part}}]}""";
        Assert.That(Read(With("""{"part":"text","text":"a"}""")).Parts.Single(), Is.InstanceOf<ServerPart.Words>());
        Assert.That(Read(With("""{"part":"text","v":1,"text":"a"}""")).Parts, Has.Count.EqualTo(1));
        Refused(With("""{"part":"text","v":2,"text":"a"}"""));
        Refused(With("""{"part":"text","v":256,"text":"a"}"""));
        Refused(With("""{"part":"radar"}"""));
        Refused(With("""{"text":"a"}"""));
        Refused(With("""{"part":"bar","value":1,"of":2}""", "place:words.only"), "a part the place does not take");
        Refused(With("""{"part":"bar","value":1,"of":0}"""));
    }

    [Test]
    public void WhatOnlyAWindowMayIsRefused()
    {
        static string Button(string more) => $$"""{"id":"a","where":"hud","parts":[{"part":"buttons","id":"b","buttons":[{"id":"x","text":"X"{{more}}}]}]}""";
        Assert.That(Read(Button("")).Button("b", "", "x"), Is.Not.Null);
        Refused(Button(""","ask":"Sure?" """));
        Refused(Button(""","cost":{"mesos":5}"""));
        Refused("""{"id":"a","where":"place:salon","parts":[{"part":"number","id":"colour","min":0,"max":5,"value":0}]}""", "a number with the name of what the place hands over");
    }

    [Test]
    public void EveryTextShowsAsItIs()
    {
        static string Said(string text) => $$"""{"id":"a","where":"hud","parts":[{"part":"text","text":"{{text}}"}]}""";
        Assert.That(Read(Said("one\\ntwo")).Parts, Has.Count.EqualTo(1), "a panel's text may have lines");
        foreach (string bad in new[] { "a\\u202eb", "a\\u200bb", "a\\u0007b", "a\\u2066b", "a" + new string('\u0301', 5) }) Refused(Said(bad), bad);
        Refused("""{"id":"a","where":"hud","parts":[],"later":{"deep":["a\u200bb"]}}""", "also in a field this client does not read");
        Assert.Throws<InvalidDataException>(() => ServerBlockReader.Panel(Table, [.. "{\"id\":\"a\",\"where\":\"hud\",\"parts\":[],\"later\":\"a"u8, 0x8B, .. "\"}"u8]), "no UTF-8");
        Refused(Said("a\\ud800b"), "half a character");
        Assert.Throws<InvalidDataException>(() => WindowReader.Tree([.. "{\"later\":\"a"u8, 0x8B, .. "\"}"u8]), "nor in a window");
    }

    [Test]
    public void ValuesAreNumberedInTheirOrder()
    {
        var read = Read("""{"id":"a","where":"hud","parts":[],"values":[{"id":"x"},{"id":"y","count":3},{"id":"z"}]}""");
        Assert.That((read.Values["x"], read.Values["y"], read.Values["z"], read.Count), Is.EqualTo(((0, 1), (1, 3), (4, 1), 5)));
        Refused("""{"id":"a","where":"hud","parts":[],"values":[{"id":"x"},{"id":"x"}]}""");
        Refused("""{"id":"a","where":"hud","parts":[],"values":[{"id":"x","count":0}]}""");
        Refused("""{"id":"a","where":"hud","parts":[],"values":[{"id":"x","count":3072},{"id":"y"}]}""");
    }

    [Test]
    public void TheHelloSaysTheTable()
    {
        var table = new ServerBlockTable().Word("w", 2, false, _ => null).Spot("world").Part("text", 1, (_, _) => null).Part("text", 2, (_, _) => null).Place("hud").Sign("star");
        Assert.That(table.Names, Is.EqualTo(new ServerBlockName[]
        {
            new(ServerBlockGroup.Part, "text"), new(ServerBlockGroup.Part, "text", 2), new(ServerBlockGroup.Place, "mark.world"), new(ServerBlockGroup.Place, "hud"),
            new(ServerBlockGroup.Sign, "star"), new(ServerBlockGroup.Word, "w", 2),
        }));
        Assert.Throws<ArgumentException>(() => table.Place("hud"), "twice");
        Assert.Throws<ArgumentException>(() => table.Place("mark.x"));
        Assert.Throws<ArgumentException>(() => table.Part("No Name", 1, (_, _) => null));
        Assert.Throws<ArgumentException>(() => table.Word("w", 3, false, _ => null));
    }
}
