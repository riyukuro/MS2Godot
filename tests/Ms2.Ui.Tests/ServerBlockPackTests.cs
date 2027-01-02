using System.Text;
using Ms2.Formats.Pack;
using Ms2.Formats.Tests;
using Ms2.Net.Packets;
using Ms2.Ui.ServerBlocks;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The blocks a data pack brings: they are its own server's, whatever else is laid.</summary>
[TestFixture]
public class ServerBlockPackTests
{
    static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text.Replace('`', '"'));
    const string Meter = "{`id`:`meter`,`where`:`hud`,`parts`:[{`part`:`text`,`text`:`Hello`}]}";

    static PackFolder Folder(string id = "a")
    {
        var folder = new PackFolder().Loose("blocks/panels/meter.json", Utf8(Meter)).Loose("blocks/words.json", Utf8("{`words`:{`number`:5,`weather`:{`rain`:1},`nothing`:1}}"));
        folder.List["id"] = id;
        return folder;
    }

    [Test]
    public void The_pack_of_one_server_does_nothing_at_another()
    {
        using var a = Folder();
        using var b = Folder("b");
        ServerPack laid = a.Open(), other = b.Open();
        Assert.Multiple(() =>
        {
            Assert.That(ServerBlockPack.For(laid, null), Is.Null, "a server without an offer");
            Assert.That(ServerBlockPack.For(laid, other.Hash), Is.Null, "a server with another pack");
            Assert.That(ServerBlockPack.For(laid, ""), Is.Null);
            Assert.That(ServerBlockPack.For(null, laid.Hash), Is.Null, "nothing laid");
            Assert.That(ServerBlockPack.For(null, null), Is.Null);
            Assert.That(ServerBlockPack.For(null, null, anywhere: true), Is.Null);
        });
        var own = ServerBlockPack.For(laid, laid.Hash);
        Assert.That(own.Panel("meter"), Is.EqualTo(Utf8(Meter)));
        Assert.That(own.Panel("none"), Is.Null);
        Assert.That(own.Panel("../words"), Is.Null);
        Assert.That(own.Words().Select(w => w.Name), Is.EqualTo(new[] { "number", "weather", "nothing" }));
        Assert.That(ServerBlockPack.For(laid, null, anywhere: true).HasWords, Is.True, "the author's switch");
    }

    [Test]
    public void A_file_that_changed_on_the_disk_is_not_read()
    {
        using var a = Folder();
        var pack = a.Open();
        foreach (string file in Directory.GetFiles(Path.Combine(a.Dir, "files"))) File.WriteAllBytes(file, new byte[new FileInfo(file).Length]);
        var own = ServerBlockPack.For(pack, pack.Hash);
        Assert.That(() => own.Panel("meter"), Throws.TypeOf<InvalidDataException>());
        Assert.That(() => own.Words(), Throws.TypeOf<InvalidDataException>());
    }

    [Test]
    public void Its_words_count_and_go_with_the_connection()
    {
        using var a = Folder();
        var pack = a.Open();
        double now = 100;
        var state = new ServerBlockState(ServerBlockStateTests.Table(), new PressGate(new GameAsks()), () => now) { Map = () => 1 };
        var wire = new ServerBlockSource("server", _ => { });
        state.Opens(wire);
        state.Take(wire, ServerBlockPack.For(pack, pack.Hash));
        Assert.That(state.Word("number"), Is.EqualTo(5));
        Assert.That(state.Word("weather"), Is.EqualTo("{\"rain\":1}"));
        Assert.That(state.TakeTrouble(), Does.Contain("nothing"), "one this client does not have is told and the others stay");
        for (int i = 1; i <= ServerBlockLimits.WordsAtOnce; i++) state.Take(wire, new ServerBlockMessage.Word("number", false, Utf8(i.ToString())));
        Assert.That(state.Word("number"), Is.EqualTo(ServerBlockLimits.WordsAtOnce), "they take nothing of what the server may send");
        state.Connected(held: false);
        Assert.That(state.Word("number"), Is.Null);
    }

    [TestCase("{`words`:[]}")]
    [TestCase("{}")]
    [TestCase("{`words`:{`No Name`:1}}")]
    public void Words_that_do_not_read_are_told(string json)
    {
        using var folder = new PackFolder().Loose("blocks/words.json", Utf8(json));
        var pack = folder.Open();
        Assert.That(() => ServerBlockPack.For(pack, pack.Hash).Words(), Throws.TypeOf<InvalidDataException>());
        Assert.That(ServerBlockPack.Faults(ServerBlockStateTests.Table(), ServerPackRules.BlockWords, Utf8(json)), Is.Not.Empty);
    }

    [Test]
    public void The_authors_tool_is_told_what_the_client_would_refuse()
    {
        var table = ServerBlockStateTests.Table();
        string[] Faults(string name, string json) => [.. ServerBlockPack.Faults(table, name, Utf8(json))];
        Assert.Multiple(() =>
        {
            Assert.That(Faults("blocks/panels/meter.json", Meter), Is.Empty);
            Assert.That(Faults("blocks/panels/meter.json", Meter.Replace("`text`,", "`wings`,")), Has.Length.EqualTo(1));
            Assert.That(Faults("blocks/panels/meter.json", Meter.Replace("hud", "place:none")), Has.Length.EqualTo(1));
            Assert.That(Faults(ServerPackRules.BlockWords, "{`words`:{`number`:5}}"), Is.Empty);
            Assert.That(Faults(ServerPackRules.BlockWords, "{`words`:{`number`:`x`,`nothing`:1}}"), Has.Length.EqualTo(2));
            Assert.That(Faults(ServerPackRules.BlockWords, "{`words`:{`number`:5,`number`:6}}"), Is.Not.Empty);
        });
    }
}
