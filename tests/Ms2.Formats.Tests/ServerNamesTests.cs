using System.Text;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The names a server gives for pictures and texts, and the model ids of its data pack (docs/server-data.md).</summary>
public class ServerNamesTests
{
    static SmallPack Game() => new SmallPack(("a.xml", "<a/>")).Write("Resource/Image", ("item/icon/1.png", PackFolder.Png()), ("notes.txt", [1]));

    static string Texts(params (string Id, string Value)[] rows) => "<ms2>" + string.Concat(rows.Select(r => $"<key id=\"{r.Id}\" value=\"{r.Value}\" />")) + "</ms2>";

    [Test]
    public void A_picture_is_there_by_its_path_or_not_at_all()
    {
        using var game = Game();
        using var folder = new PackFolder();
        using var packs = game.Open(folder.Add("Resource/Image", "server/example/token.png", PackFolder.Png(2, 2)).Open());
        var names = ServerNames.For(packs);
        Assert.Multiple(() =>
        {
            Assert.That(names.Picture("item/icon/1.png"), Is.EqualTo("item/icon/1.png"));
            Assert.That(names.Picture("server/example/token.png"), Is.Not.Null);
            Assert.That(ServerNames.For(packs), Is.SameAs(names));
            foreach (string none in new[] { null, "", "1.png", "token.png", "../item/icon/1.png", "item\\icon\\1.png", "/item/icon/1.png", "notes.txt", "server/example/other.png", new string('a', 5000) + ".png" })
                Assert.That(names.Picture(none), Is.Null, none);
        });
        using var plain = game.Open();
        Assert.That(ServerNames.For(plain).Picture("server/example/token.png"), Is.Null, "without the pack");
    }

    [Test]
    public void A_text_falls_back_to_English_then_to_the_plain_text()
    {
        using var game = Game();
        using var folder = new PackFolder();
        using var packs = game.Open(folder
            .Add("Xml", "string/en/server/text.xml", Texts(("shop.title", "Shop"), ("only_en", "English"), ("shop.title", "Second"), ("Bad Key", "x")))
            .Add("Xml", "string/de/server/text.xml", Texts(("shop.title", "Laden"))).Open());
        var names = ServerNames.For(packs);
        Assert.Multiple(() =>
        {
            Assert.That(names.Text("$server:shop.title$", "de"), Is.EqualTo("Laden"));
            Assert.That(names.Text("$server:shop.title$", "en"), Is.EqualTo("Shop"));
            Assert.That(names.Text("$server:only_en$", "de", "plain"), Is.EqualTo("English"));
            Assert.That(names.Text("$server:only_en$", "kr"), Is.EqualTo("English"));
            Assert.That(names.Text("$server:only_en$", null), Is.EqualTo("English"));
            Assert.That(names.Text("$server:missing$", "de", "plain"), Is.EqualTo("plain"));
            Assert.That(names.Text("$server:missing$", "de"), Is.Empty);
            Assert.That(names.Text("$server:Bad Key$", "en"), Is.Empty);
            Assert.That(names.Text("$item:1$", "en"), Is.Empty);
            Assert.That(names.Text(null, "en", "plain"), Is.EqualTo("plain"));
        });
        using var none = game.Open();
        Assert.That(ServerNames.For(none).Text("$server:shop.title$", "en", "plain"), Is.EqualTo("plain"), "without the pack");
    }

    [TestCase("$server:a.b_1$", "a.b_1")]
    [TestCase("$server:$", null)]
    [TestCase("$server:$$", null)]
    [TestCase("$server:a", null)]
    [TestCase("$SERVER:a$", null)]
    [TestCase("$server:a/b$", null)]
    [TestCase(" $server:a$", null)]
    public void A_words_key(string word, string key) => Assert.That(ServerNames.KeyOf(word), Is.EqualTo(key));

    [Test]
    public void A_key_has_at_most_64_characters()
    {
        Assert.That(ServerNames.IsKey(new string('a', 64)), Is.True);
        Assert.That(ServerNames.IsKey(new string('a', 65)), Is.False);
    }

    static byte[] Nt(string kind, params (string Uuid, string Value)[] rows) =>
        Encoding.UTF8.GetBytes(string.Concat(rows.Select(r => $"<urn:uuid:{r.Uuid}> <http://emergent.net/aweb/1.0/{kind}> \"{r.Value}\".\n")));

    [Test]
    public void The_packs_model_ids_are_added_and_the_games_stay()
    {
        const string u = "11111111-aaaa-4bbb-8ccc-000000000001", had = "2bb8afc1-0000-0000-0000-000000000000", own = "5e000000-0000-4000-8000-0000000000ab";
        using var game = Game().Write("Resource/asset-web-metadata", ("llid.nt", Nt("llid", (u, had))), ("relpath.nt", Nt("relpath", (u, "/Model/Map/Tria/a.nif"))));
        using var folder = new PackFolder();
        folder.List["assets"] = new System.Text.Json.Nodes.JsonArray(
            new System.Text.Json.Nodes.JsonObject { ["id"] = own, ["archive"] = "Resource/Model/Map", ["entry"] = "server/box.nif" },
            new System.Text.Json.Nodes.JsonObject { ["id"] = had, ["archive"] = "Resource/Model/Map", ["entry"] = "server/other.nif" });
        using var packs = game.Open(folder.Open());
        var ix = AssetIndex.For(packs);
        Assert.Multiple(() =>
        {
            Assert.That(ix.Resolve("urn:llid:" + own.ToUpperInvariant()), Is.EqualTo(("Resource/Model/Map", "server/box.nif")));
            Assert.That(ix.RelPath(had), Is.EqualTo("/Model/Map/Tria/a.nif"));
            Assert.That(folder.Log, Has.Count.EqualTo(1).And.One.Contains(had));
        });
        using var plain = game.Open();
        Assert.That(AssetIndex.For(plain).RelPath(own), Is.Null);
    }
}
