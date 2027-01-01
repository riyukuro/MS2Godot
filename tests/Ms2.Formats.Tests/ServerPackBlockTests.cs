using System.Text;
using System.Text.Json.Nodes;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>What a data pack may have in <c>blocks/</c>, as docs/server-blocks.md has it.</summary>
[TestFixture]
public class ServerPackBlockTests
{
    static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text.Replace('`', '"'));
    static PackFolder With(string name, byte[] bytes) => new PackFolder().Loose(name, bytes);
    static byte[] Long(int bytes) => Utf8("{`a`:`" + new string('x', bytes - 8) + "`}");

    [Test]
    public void Panels_and_words_are_read_back_by_name()
    {
        using var folder = With("blocks/panels/meter.json", Utf8("\ufeff{`id`:`meter`}")).Loose("blocks/words.json", Utf8("{`words`:{}}")).Add("Xml", "a.xml", "<a/>");
        folder.List["requires"] = new JsonArray(ServerPack.Screen);
        var pack = folder.Open();
        Assert.Multiple(() =>
        {
            Assert.That(pack.Block("blocks/panels/meter.json"), Is.EqualTo(Utf8("{`id`:`meter`}")), "without the byte order mark");
            Assert.That(pack.Block("blocks/words.json"), Is.EqualTo(Utf8("{`words`:{}}")));
            Assert.That(pack.Block("blocks/panels/none.json"), Is.Null);
            Assert.That(pack.Block("a.xml"), Is.Null, "no way to the rest of the pack");
        });
    }

    [Test]
    public void An_optional_pack_may_have_them()
    {
        using var folder = With("blocks/panels/a.json", Utf8("{}"));
        folder.List["needed"] = false;
        Assert.That(folder.Open().Files, Has.Count.EqualTo(1));
    }

    [TestCase("blocks/panels/A.json")]
    [TestCase("blocks/panels/a b.json")]
    [TestCase("blocks/panels/in/a.json")]
    [TestCase("blocks/panels/.json")]
    [TestCase("blocks/a.json")]
    [TestCase("blocks/class.json")]
    [TestCase("blocks/designs/a.json")]
    [TestCase("blocks/Words.json")]
    [TestCase("words.json")]
    [TestCase("rows/server/a.json")]
    public void Another_name_is_refused(string name)
    {
        using var folder = With(name, Utf8("{}"));
        Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>());
    }

    [Test]
    public void It_is_no_entry_of_an_archive()
    {
        using var folder = new PackFolder().Add("Xml", "blocks/panels/a.json", "{}");
        Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>());
    }

    [Test]
    public void The_name_of_a_panel_has_forty_characters_at_most()
    {
        using (var folder = With($"blocks/panels/{new string('a', 40)}.json", Utf8("{}"))) Assert.That(folder.Open().Files, Has.Count.EqualTo(1));
        using (var folder = With($"blocks/panels/{new string('a', 41)}.json", Utf8("{}"))) Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>());
    }

    [Test]
    public void The_size_of_a_file_ends_at_the_limit()
    {
        using (var folder = With("blocks/panels/a.json", Long(ServerPackRules.MaxBlock))) Assert.That(folder.Open().Files, Has.Count.EqualTo(1));
        using (var folder = With("blocks/panels/a.json", Long(ServerPackRules.MaxBlock + 1)))
            Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>().With.Message.Contains("at most 16384"));
        using (var folder = With("blocks/words.json", Long(ServerPackRules.MaxBlock + 1))) Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>());
    }

    [Test]
    public void A_pack_has_64_panels_at_most_and_the_words_are_none()
    {
        using var folder = With("blocks/words.json", Utf8("{}"));
        for (int i = 0; i < ServerPackRules.MaxBlockPanels; i++) folder.Loose($"blocks/panels/p{i}.json", Utf8("{}"));
        Assert.That(folder.Open().Files, Has.Count.EqualTo(ServerPackRules.MaxBlockPanels + 1));
        folder.Loose("blocks/panels/more.json", Utf8("{}"));
        Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>().With.Message.Contains("more than 64 panels"));
    }

    static IEnumerable<TestCaseData> Broken()
    {
        yield return new TestCaseData(Utf8("[]")).SetArgDisplayNames("no object");
        yield return new TestCaseData(Array.Empty<byte>()).SetArgDisplayNames("empty");
        yield return new TestCaseData(Utf8("{`a`:")).SetArgDisplayNames("cut");
        yield return new TestCaseData(Utf8("{} {}")).SetArgDisplayNames("two");
        yield return new TestCaseData((byte[])[.. "{\"a\":\""u8, 0x8b, .. "\"}"u8]).SetArgDisplayNames("no UTF-8");
        yield return new TestCaseData(Utf8("{`a`:`\\ud800`}")).SetArgDisplayNames("half a letter");
        yield return new TestCaseData(Utf8("{`\\ud800`:1}")).SetArgDisplayNames("half a letter in a name");
        yield return new TestCaseData(Utf8("{`a`:" + new string('[', 16) + new string(']', 16) + "}")).SetArgDisplayNames("17 deep");
        yield return new TestCaseData(Utf8("{`a`:[{`b`:`see http://x`}]}")).SetArgDisplayNames("a web address");
        yield return new TestCaseData(Utf8("{`https://x`:1}")).SetArgDisplayNames("a web address as a name");
    }

    [TestCaseSource(nameof(Broken))]
    public void A_file_that_does_not_read_refuses_the_pack(byte[] bytes)
    {
        using var folder = With("blocks/panels/a.json", bytes);
        Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>());
    }

    [Test]
    public void Sixteen_deep_is_good()
    {
        using var folder = With("blocks/panels/a.json", Utf8("{`a`:" + new string('[', 15) + new string(']', 15) + "}"));
        Assert.That(folder.Open().Files, Has.Count.EqualTo(1));
    }
}
