using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>A server's data pack: its list, and its files over the player's own (docs/server-data.md).</summary>
[DataFixture]
public class ServerPackTests
{
    const string Caps = "<ms2><item id=\"1\" name=\"Cap\"/><item id=\"2\" name=\"Coat\"/></ms2>";

    static SmallPack Game() => new SmallPack(("table/a.xml", Caps), ("string/en/a.xml", Caps), ("string/de/a.xml", Caps), ("string/a.xml", Caps), ("map/x.xblock", "<a/>"))
        .Write("Resource/Image", ("item/icon.png", PackFolder.Png()), ("other/icon.png", PackFolder.Png(grey: 9)));

    static string Text(PackSet p, string entry) => Encoding.UTF8.GetString(p.Read("Xml", entry));

    static string Name(string file, string row, string to) => $"{{`file`:`{file}`,`set`:`item[@id='{row}']`,`to`:{{`name`:`{to}`}}}}";

    [Test]
    public void Rows_change_the_table_for_every_way_to_read_it()
    {
        using var game = Game();
        using var folder = new PackFolder();
        folder.Rows(Name("table/A.xml", "1", "Hat"));
        using var set = game.Open(folder.Open());
        string want = Caps.Replace("Cap", "Hat of straw").Replace("Hat of straw", "Hat");
        Assert.That(set.SizeOf("Xml", "table/a.xml"), Is.EqualTo(want.Length), "the size before the first read");
        Assert.That(Text(set, "table/a.xml"), Is.EqualTo(want));
        var got = set.ReadRented("Xml", "table/a.xml", out int length, out bool rented);
        Assert.That((Encoding.UTF8.GetString(got, 0, length), rented), Is.EqualTo((want, false)));
        byte[] buffer = null;
        length = set.Read("Xml", "table/a.xml", ref buffer);
        Assert.That(Encoding.UTF8.GetString(buffer, 0, length), Is.EqualTo(want));
        using (var s = new StreamReader(set.OpenRead("xml", "table\\a.xml"))) Assert.That(s.ReadToEnd(), Is.EqualTo(want));
        // the array is the reader's own
        got[0] = 0;
        set.Read("Xml", "table/a.xml")[1] = 0;
        Assert.That(Text(set, "table/a.xml"), Is.EqualTo(want));
        Assert.That(Text(set, "string/a.xml"), Is.EqualTo(Caps), "another table");
        Assert.That(Text(set.Plain, "table/a.xml"), Is.EqualTo(Caps), "the player's own file");
        Assert.That(folder.Log, Is.Empty);
    }

    /// <summary>What is kept of a picture is found again by the stamp of the game's entry (<see cref="PackSet.StampOf"/>), in every later run.</summary>
    [Test]
    public void An_entry_of_the_pack_has_no_stamp_of_the_games()
    {
        using var game = Game();
        byte[] own = PackFolder.Png(8, 8, 10), other = PackFolder.Png(8, 8, 200);
        game.Write("Resource/Image", ("a.png", own), ("b.png", own));
        using var folder = new PackFolder();
        folder.Add("Resource/Image", "a.png", other);
        folder.Rows("{ `file`: `table/a.xml`, `remove`: `v[@id='1']` }");
        using var plain = game.Open();
        using var laid = game.Open(folder.Open());
        Assert.Multiple(() =>
        {
            Assert.That(plain.StampOf("Resource/Image", "a.png"), Is.Not.Null);
            Assert.That(laid.Read("Resource/Image", "a.png"), Is.EqualTo(other));
            Assert.That(laid.StampOf("Resource/Image", "a.png"), Is.Null, "another picture");
            Assert.That(laid.StampOf("Xml", "table/a.xml"), Is.Null, "a changed table");
            Assert.That(laid.StampOf("Resource/Image", "b.png"), Is.EqualTo(plain.StampOf("Resource/Image", "b.png")), "the game's own");
        });
    }

    [Test]
    public void A_named_language_counts_over_the_star_and_a_later_change_over_an_earlier()
    {
        using var game = Game();
        using var folder = new PackFolder();
        folder.Rows(Name("string/en/a.xml", "1", "Hat"), Name("string/*/a.xml", "1", "All"), Name("string/*/a.xml", "2", "One"), Name("string/*/a.xml", "2", "Two"));
        using var set = game.Open(folder.Open());
        Assert.That(Text(set, "string/en/a.xml"), Is.EqualTo(Caps.Replace("Cap", "Hat").Replace("Coat", "Two")));
        Assert.That(Text(set, "string/de/a.xml"), Is.EqualTo(Caps.Replace("Cap", "All").Replace("Coat", "Two")));
        Assert.That(Text(set, "string/a.xml"), Is.EqualTo(Caps), "a star is a folder");
    }

    [Test]
    public void What_does_not_fit_is_told_once_and_the_rest_stays()
    {
        using var game = Game();
        using var folder = new PackFolder();
        folder.Rows(Name("table/a.xml", "7", "x"), Name("table/a.xml", "2", "Hat"), Name("table/none.xml", "1", "x"), Name("none/*/a.xml", "1", "x"));
        using var set = game.Open(folder.Open());
        for (int i = 0; i < 3; i++)
        {
            Assert.That(Text(set, "table/a.xml"), Is.EqualTo(Caps.Replace("Coat", "Hat")));
            GC.Collect();
        }
        Assert.That(folder.Log, Has.Count.EqualTo(3));
        Assert.That(folder.Log.Count(l => l.Contains("no such table")), Is.EqualTo(2));
        Assert.That(folder.Log.Count(l => l.Contains("item[@id='7']") && l.EndsWith("no row has this name")), Is.EqualTo(1));
        Assert.That(set.Exists("Xml", "table/none.xml"), Is.False);
    }

    [Test]
    public void New_files_are_found_by_name_and_a_tables_whole_copy_is_left_out()
    {
        using var game = Game();
        using var folder = new PackFolder();
        folder.Add("Xml", "Item/9.xml", "<ms2/>").Add("Xml", "table/A.xml", "<other/>").Add("Xml", "map/x.xblock", "<b/>").Add("resource/image", "server/own.png", PackFolder.Png(2))
            .Add("Resource/Image", "server/icon.png", PackFolder.Png(3)).Add("Resource/Image", "other/icon.png", PackFolder.Png(4));
        using var set = game.Open(folder.Open());
        Assert.That(Text(set, "item/9.xml"), Is.EqualTo("<ms2/>"));
        Assert.That(set.SizeOf("Xml", "item/9.xml"), Is.EqualTo(6));
        Assert.That(set.List("Xml"), Is.EqualTo(new[] { "table/a.xml", "string/en/a.xml", "string/de/a.xml", "string/a.xml", "map/x.xblock", "Item/9.xml" }));
        Assert.That(Text(set, "table/a.xml"), Is.EqualTo(Caps));
        Assert.That(Text(set, "map/x.xblock"), Is.EqualTo("<b/>"));
        Assert.That(folder.Log.Single(), Does.Contain("table/A.xml: the game has this file already"));
        Assert.That(set.Read("Resource/Image", "server/own.png"), Is.EqualTo(PackFolder.Png(2)));
        Assert.That(set.Read("Resource/Image", "other/icon.png"), Is.EqualTo(PackFolder.Png(4)));
        Assert.That(set.Read("Resource/Image", "item/icon.png"), Is.EqualTo(PackFolder.Png()));
        Assert.That(set.FindByFileName("Resource/Image", "icon.png"), Is.EqualTo("item/icon.png"), "a new file does not take the game's place");
        Assert.That(set.FindByFileName("Resource/Image", "own.png"), Is.EqualTo("server/own.png"));
    }

    [Test]
    public void A_table_of_the_pack_itself_takes_no_row_changes()
    {
        using var game = Game();
        using var folder = new PackFolder();
        folder.Add("Xml", "item/9.xml", Caps).Rows(Name("item/9.xml", "1", "x"));
        using var set = game.Open(folder.Open());
        Assert.That(Text(set, "item/9.xml"), Is.EqualTo(Caps));
        Assert.That(folder.Log.Single(), Does.Contain("no such table"));
    }

    [Test]
    public void Without_a_pack_a_read_costs_no_allocation_more()
    {
        using var game = Game();
        using var plain = game.Open();
        using var folder = new PackFolder();
        using var with = game.Open(folder.Rows(Name("table/a.xml", "1", "Hat")).Open());
        Assert.That((plain.PackId, plain.Plain == plain), Is.EqualTo(("", true)));
        byte[] buffer = new byte[4096];
        const string entry = "string/a.xml";
        long Cost(Action<PackSet> read, PackSet set) => Alloc.Least(() => { for (int i = 0; i < 50; i++) read(set); });
        Action<PackSet> asked = set => { set.Exists("Xml", entry); set.SizeOf("Xml", entry); };
        Assert.That(Cost(asked, plain), Is.Zero);
        Assert.That(Cost(asked, with), Is.Zero, "a table the pack does not name");
        Assert.Multiple(() =>
        {
            Same("Read", set => set.Read("Xml", entry));
            Same("Read into an array", set => set.Read("Xml", entry, ref buffer));
            Same("ReadRented", set => { var b = set.ReadRented("Xml", entry, out _, out bool rented); if (rented) PackSet.Return(b); });
            Same("OpenRead", set => { using var s = set.OpenRead("Xml", entry); while (s.Read(buffer) > 0) { } });
        });
        void Same(string what, Action<PackSet> read) => Assert.That(Cost(read, with), Is.EqualTo(Cost(read, plain)), what);
    }

    [Test]
    public void A_pack_lies_over_the_sounds_of_its_own_data_folder_only()
    {
        using var game = new SmallPack(("a.xml", "<a/>"));
        string sound = Path.Combine(game.Dir, "Sound");
        Directory.CreateDirectory(sound);
        Assert.Multiple(() =>
        {
            Assert.That(PackSet.Holds(game.Dir, sound), Is.True);
            Assert.That(PackSet.Holds(game.Dir, Path.Combine(Path.GetTempPath(), "Sound")), Is.False);
            Assert.That(PackSet.Holds(game.Dir, game.Dir), Is.False);
        });
    }

    [Test]
    public void A_file_changed_on_the_disk_is_not_used()
    {
        using var game = Game();
        using var folder = new PackFolder();
        folder.Add("Xml", "item/9.xml", "<ms2/>");
        string file = folder.FileOf((string)folder.List["files"]![0]!["sha256"]);
        File.WriteAllText(file, "<ms3/>");
        Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>().With.Message.Contains("not that of the list"));
        File.WriteAllText(file, "<ms/>");
        Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>().With.Message.Contains("5 bytes instead of 6"));
        File.Delete(file);
        Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>());
    }

    static IEnumerable<TestCaseData> Refused()
    {
        TestCaseData Case(string name, string message, Action<PackFolder> change) => new TestCaseData(change, message).SetArgDisplayNames(name);
        yield return Case("format", "format 2", f => f.List["format"] = 2);
        yield return Case("no name", "\"name\" is missing", f => f.List.Remove("name"));
        yield return Case("a name that does not show", "\"name\"", f => f.List["name"] = "a\u202eb");
        yield return Case("half a letter", "", f => f.Edit = text => text.Replace("\"Test\"", "\"\\ud800\""));
        yield return Case("half a list", "", f => f.Edit = text => text[..(text.Length / 2)]);
        yield return Case("an empty list", "", f => f.Edit = _ => "");
        yield return Case("a list of lists", "", f => f.Edit = _ => new string('[', 100_000));
        yield return Case("a word as the list", "", f => f.Edit = _ => "null");
        yield return Case("half a letter in a row change", "", f => f.Rows("{`file`:`a.xml`,`remove`:`item[@id='\\ud800']`}"));
        yield return Case("an id with a slash", "\"id\"", f => f.List["id"] = "../a");
        yield return Case("a revision with a fraction", "\"revision\"", f => f.List["revision"] = 1.5);
        yield return Case("other game data", "does not read", f => f.List["base"]!["version"] = 2524);
        yield return Case("an unknown ability", "\"wings\"", f => f.List["requires"] = new JsonArray("wings"));
        yield return Case("needed as a word", "\"needed\"", f => f.List["needed"] = "yes");
        yield return Case("files as an object", "\"files\"", f => f.List["files"] = new JsonObject());
        yield return Case("a file that is a number", "files, 1", f => f.List["files"] = new JsonArray(1));
        yield return Case("two places", "one place", f => { f.Add("Xml", "a.xml", "<a/>"); f.List["files"]![0]!["path"] = "Sound/a.fsb"; });
        yield return Case("no place", "one place", f => { f.Add("Xml", "a.xml", "<a/>"); ((JsonObject)f.List["files"]![0]!).Remove("archive"); ((JsonObject)f.List["files"]![0]!).Remove("entry"); });
        yield return Case("a way out of the folder", "ends in a dot", f => f.Add("Xml", "../a.xml", "<a/>"));
        yield return Case("an archive with code", "can not add to Resource/Gfx", f => f.Add("Resource/Gfx", "a.xml", "<a/>"));
        yield return Case("the same file twice", "twice", f => f.Add("Xml", "a.xml", "<a/>").Add("xml", "A.xml", "<b/>"));
        yield return Case("a wrong size", "bytes instead of", f => { f.Add("Xml", "a.xml", "<a/>"); f.List["files"]![0]!["size"] = 5; });
        yield return Case("a size too large", "at most", f => { f.Add("Xml", "a.xml", "<a/>"); f.List["files"]![0]!["size"] = 1L << 40; });
        yield return Case("a hash with a path in it", "\"sha256\"", f => { f.Add("Xml", "a.xml", "<a/>"); f.List["files"]![0]!["sha256"] = "../../x"; });
        yield return Case("content of another kind", "no PNG", f => f.Add("Resource/Image", "a.png", "<a/>"));
        yield return Case("an item's picture larger than any icon", "at most 1024 x 1024", f => f.Add("resource/image", "Item/a.png", PackFolder.Png(1025, 4)));
        yield return Case("a picture larger than a window", "at most 2048 x 2048", f => f.Add("Resource/Image", "server/a.png", PackFolder.Png(4, 2049)));
        yield return Case("a picture that is nothing but its size", "times its size", f => f.Add("Resource/Model/Textures", "server/a.png", PackFolder.Png(4096, 4096)));
        yield return Case("an XML of another encoding", "another encoding", f => f.Add("Xml", "a.xml", "<?xml version='1.0' encoding='utf-16'?><a/>"));
        yield return Case("a model and no description of models", "nif.xml", f => f.Add("Resource/Model/Item", "a.kfm", ";Gamebryo KFM File Version 2.2.0.0b\n"));
        yield return Case("two faults, the first is told", "server/1.png", f => { for (int i = 1; i < 40; i++) f.Add("Resource/Image", $"server/{i}.png", $"no picture {i}"); });
        yield return Case("a web address", "web address", f => f.Add("Xml", "a.xml", "<a b='http://x'/>"));
        static string Map(string property, string value, int objects = 1) => "<game><entitySet>" + string.Concat(Enumerable.Repeat(
            $"<entity id='a' modelName='b'><property name='{property}'><set value='{value}'/></property></entity>", objects)) + "</entitySet></game>";
        yield return Case("a map of a million objects", "more than 100000 objects", f => f.Add("Resource/Exported", "xblock/a.xblock", Map("Position", "0, 0, 0", 100_001)));
        yield return Case("a map of a million settings", "settings", f => f.Add("Resource/Exported", "xblock/a.xblock", $"<game><entity id='a'><property name='a'>{string.Concat(Enumerable.Repeat("<set value='1'/>", 500_001))}</property></entity></game>"));
        foreach (var (property, value) in new[] { ("Position", "0, 1e30, 0"), ("Position", "NaN, 0, 0"), ("Rotation", "0, 0, -Infinity"), ("Scale", "1e9"), ("ShapeDimensions", "1, 1, 1e999"),
                     ("Range", "1000001"), ("AttachedObjects", "a;urn:llid:1;0,0,1e30"), ("AttachedObjects", "a;urn:llid:1;0,0,0;0,0,0;1e9") })
        {
            yield return Case($"a map with a {property} of {value}", $"a {property} of", f => f.Add("Resource/Exported", "xblock/a.xblock", Map(property, value)));
            yield return Case($"a kind of object with a {property} of {value}", $"a {property} of", f => f.Add("Resource/Exported", "flat/a.flat", $"<model><property name='{property}'><set value='{value}'/></property></model>"));
        }
        yield return Case("a table in an optional pack", "every player needs", f => { f.Add("Xml", "a.xml", "<a/>"); f.List["needed"] = false; });
        yield return Case("rows in an optional pack", "every player needs", f => { f.Rows(Name("a.xml", "1", "x")); f.List["needed"] = false; });
        yield return Case("an item picture in an optional pack", "every player needs", f => { f.Add("Resource/Image", "Item/a.png", PackFolder.Png()); f.List["needed"] = false; });
        yield return Case("a broken row change", "change 1", f => f.Rows("{`file`:`a.xml`}"));
        yield return Case("a model id twice", "twice", f => f.List["assets"] = new JsonArray(Asset(), Asset()));
        yield return Case("a model id that is none", "no id", f => { f.List["assets"] = new JsonArray(Asset()); f.List["assets"]![0]!["id"] = "abc"; });
        yield return Case("a model outside the models", "has no models", f => { f.List["assets"] = new JsonArray(Asset()); f.List["assets"]![0]!["archive"] = "Resource/Image"; });
    }

    [Test]
    public void Pictures_as_large_as_their_place_takes_are_good()
    {
        using var folder = new PackFolder();
        folder.Add("Resource/Image", "item/a.png", PackFolder.Png(1024, 1024)).Add("Resource/Image", "server/item/a.png", PackFolder.Png(2048, 512));
        var pack = folder.Open();
        Assert.That(pack.Files, Has.Count.EqualTo(2));
    }

    [Test]
    public void A_large_map_is_good()
    {
        using var folder = new PackFolder();
        string one = "<entity id='a' modelName='b'><property name='Position'><set value='-60000, 0, 1.5e3'/></property><property name='Scale'><set value='60'/></property>"
            + "<property name='SpawnPointID'><set value='1800000000'/></property><property name='AttachedObjects'><set index='0' value='a;urn:llid:1;0,0,9;0,90,0;1'/></property></entity>";
        folder.Add("Resource/Exported", "xblock/a.xblock", "<game><entitySet>" + string.Concat(Enumerable.Repeat(one, 50_000)) + "</entitySet></game>");
        Assert.That(folder.Open().Files, Has.Count.EqualTo(1));
    }

    /// <summary>What the rules do not name is still no number without an end to the reader.</summary>
    [Test]
    public void A_number_without_an_end_is_none()
    {
        var e = new Ms2.Formats.World.FieldEntity { Raw = Ms2.Formats.World.XBlock.Parse(System.Text.Encoding.UTF8.GetBytes(
            "<game><entity id='a'><property name='FOV'><set value='NaN'/></property><property name='Way'><set value='1, 1e999, -Infinity'/></property></entity></game>")).Entities[0] };
        Assert.That((e.Number("FOV", 7), e.Vector("Way").X, e.Vector("Way").Y, e.Vector("Way").Z), Is.EqualTo((7d, 1d, 0d, 0d)));
    }

    static JsonObject Asset() => new() { ["id"] = "00000000-0000-0000-0000-000000000001", ["archive"] = "Resource/Model/Map", ["entry"] = "server/a.nif" };

    [TestCaseSource(nameof(Refused))]
    public void Is_refused(Action<PackFolder> change, string message)
    {
        using var folder = new PackFolder();
        change(folder);
        Assert.That(() => folder.Open(), Throws.TypeOf<ServerPackException>().With.Message.Contains(message));
    }

    [Test]
    public void An_optional_pack_holds_models_sounds_and_pictures()
    {
        using var folder = new PackFolder();
        folder.Add("Resource/Image", "server/a.png", PackFolder.Png());
        folder.List["needed"] = false;
        folder.List["later"] = "a field of a later client";
        var pack = folder.Open();
        Assert.That((pack.Needed, pack.Files.Count, pack.Hash.Length), Is.EqualTo((false, 1, 64)));
        Assert.That(folder.Open().Hash, Is.EqualTo(pack.Hash));
        folder.List["revision"] = 2;
        Assert.That(folder.Open().Hash, Is.Not.EqualTo(pack.Hash));
    }

    /// <summary>A renamed item, a new one and a picture over the game's own files: those three differ, and nothing else.</summary>
    [Test, GameData]
    public void Lies_over_the_games_files()
    {
        string data = DataSets.Dir();
        using var plain = new PackSet(data);
        string region = LanguagesOf(plain).Contains("kr") ? "KMS" : "GMS2";
        const string table = "string/en/itemname.xml";
        IEnumerable<XElement> Keys(PackSet packs) => XDocument.Load(new MemoryStream(packs.Read("Xml", table))).Root!.Elements("key");
        string id = (string)Keys(plain).First().Attribute("id");
        using var folder = new PackFolder(region);
        string item = region == "KMS" ? "itemdata/server.xml" : "item/9/99/99900001.xml", picture = plain.List("Resource/Image").First(n => n.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
        folder.Rows($"{{`file`:`string/*/itemname.xml`,`set`:`key[@id='{id}']`,`to`:{{`name`:`A name of the server`}},`all`:true}}")
            .Add("Xml", item, "<ms2/>").Add("Resource/Image", picture, PackFolder.Png());
        var pack = folder.Open();
        Assert.That(pack.Fits(plain), Is.Null);
        using var set = new PackSet(data, pack);
        var names = plain.List("Xml").ToList();
        Assert.That(set.List("Xml"), Is.EqualTo(names.Append(item)));
        var changed = new List<string>();
        Parallel.ForEach(names.Where((n, i) => i % 40 == 0 || n.EndsWith("/itemname.xml", StringComparison.OrdinalIgnoreCase)).ToList(), n =>
        {
            bool same = set.Read("Xml", n).AsSpan().SequenceEqual(plain.Read("Xml", n)) && set.SizeOf("Xml", n) == plain.SizeOf("Xml", n);
            if (!same) lock (changed) changed.Add(n.ToLowerInvariant());
        });
        Assert.That(changed, Is.All.Match("^string/[a-z]+/itemname.xml$"));
        Assert.That(changed, Does.Contain(table));
        Assert.That(Keys(set).Where(r => (string)r.Attribute("id") == id).Select(r => (string)r.Attribute("name")), Is.All.EqualTo("A name of the server").And.Not.Empty);
        Assert.That(set.Read("Resource/Image", picture), Is.EqualTo(PackFolder.Png()));
        Assert.That(set.Plain.Read("Resource/Image", picture), Is.EqualTo(plain.Read("Resource/Image", picture)));
        TestContext.Out.WriteLine($"item {id}, {changed.Count} tables, log: {string.Join(" | ", folder.Log)}");
    }

    [Test, GameData]
    public void Is_for_the_data_it_was_made_for()
    {
        using var plain = new PackSet(DataSets.Dir());
        bool kms = LanguagesOf(plain).Contains("kr");
        using var folder = new PackFolder(kms ? "GMS2" : "KMS");
        Assert.That(folder.Open().Fits(plain), Is.Not.Null);
    }

    static HashSet<string> LanguagesOf(PackSet packs) => packs.List("Xml").Where(n => n.StartsWith("string/", StringComparison.OrdinalIgnoreCase)).Select(n => n.Split('/')[1].ToLowerInvariant()).ToHashSet();
}
