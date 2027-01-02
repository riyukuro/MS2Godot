using System.Text;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;
using ServerData;

namespace Ms2.Formats.Tests;

/// <summary>The author's tool for server data packs: check, build and compare on small folders, and compare on the game's data.</summary>
[DataFixture]
public class AuthorToolTests
{
    const string Items = "<ms2><key id=\"1\" name=\"Cap\"/><key id=\"2\" name=\"Hat\"/><key id=\"2\" name=\"Hood\" feature=\"F\"/></ms2>";
    static readonly byte[] icon = PackFolder.Png(4, 4, 10);

    static SmallPack Game() => new SmallPack(("string/en/itemname.xml", Items), ("string/de/itemname.xml", Items), ("string/kr/itemname.xml", "<ms2><key id=\"2\"/></ms2>"), ("table/a.xml", "<ms2/>"))
        .Write("Resource/Image", ("item/icon/1.png", icon), ("item/icon/2.png", PackFolder.Png(2, 2, 3)));

    sealed class Author : IDisposable
    {
        public readonly string Dir = Directory.CreateTempSubdirectory("ms2-author-").FullName;
        public string Folder => Path.Combine(Dir, "mine");
        public string Built => Path.Combine(Dir, "built");

        public Author() => Put("pack.json", "{`id`:`mine`,`name`:`Mine`,`revision`:3,`base`:{`region`:`KMS`,`version`:2525},`needed`:true}");

        public Author Put(string rel, string text) => Put(rel, Encoding.UTF8.GetBytes(text.Replace('`', '"')));
        public Author Put(string rel, byte[] b)
        {
            string path = Path.Combine(Folder, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, b);
            return this;
        }
        public Author Rows(params string[] changes) => Put("rows/a.json", "{`changes`:[" + string.Join(",\n", changes) + "]}");

        public void Dispose() => Directory.Delete(Dir, true);
    }

    static (int Code, string Text) Run(params string[] args)
    {
        if (Environment.GetEnvironmentVariable("MS2_SERVER_DATA_TOOL") is { Length: > 0 } program) return Published(program, args);
        var to = new StringWriter();
        int code = Tool.Run(args, to);
        return (code, to.ToString());
    }

    /// <summary>The same with the program of a release, which MS2_SERVER_DATA_TOOL names: tools/release/package-tool.py makes it.</summary>
    static (int Code, string Text) Published(string program, string[] args)
    {
        var start = new System.Diagnostics.ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = System.Text.Encoding.UTF8 };
        foreach (string a in args) start.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(start);
        var errors = p.StandardError.ReadToEndAsync();
        string text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, text.Replace("\r\n", "\n") + errors.Result);
    }

    [Test]
    public void A_built_folder_is_the_pack_the_client_opens()
    {
        using var game = Game();
        using var a = new Author();
        a.Rows("{`file`:`string/*/itemname.xml`,`set`:`key[@id='2'][not(@feature)]`,`to`:{`name`:`Helm`}}")
            .Put("xml/table/server/new.xml", "\ufeff<?xml version=`1.0` encoding=`utf-8`?><ms2><row/></ms2>").Put("Resource/image/server/mine/x.png", PackFolder.Png(3, 3)).Put("Sound/mine.fev", [.. "RIFF"u8, 0, 0, 0, 0, .. "FEV more"u8])
            .Put(".git/x", "x").Put("readme.txt", "x").Put("Server/drop.xml", "<ms2/>").Put("rows/server/drop.json", "no json");
        var (code, text) = Run("build", a.Folder, "--data", game.Dir, "--out", a.Built);
        Assert.That(code, Is.Zero, text);
        Assert.That(text, Does.Contain("warning: readme.txt: it is left out"));
        Assert.That(text, Does.Contain("2 files for the server only"));
        Assert.That(text, Does.Contain("0 errors, 1 warning"));

        var pack = ServerPack.Open(a.Built);
        Assert.That(pack.Files.Select(f => (f.Archive, f.Name)), Is.EquivalentTo(new[] { (null, null), ("Xml", "table/server/new.xml"), ("Resource/Image", "server/mine/x.png"), (null, "Sound/mine.fev") }));
        Assert.That((pack.Id, pack.Name, pack.Revision, pack.Needed), Is.EqualTo(("mine", "Mine", 3L, true)));
        using var laid = game.Open(pack);
        Assert.That(Encoding.UTF8.GetString(laid.Read("Xml", "string/de/itemname.xml")), Is.EqualTo(Items.Replace("Hat", "Helm")));

        // the same folder gives the same list, and a file that is no longer in it goes from the built one
        byte[] list = File.ReadAllBytes(Path.Combine(a.Built, "list.json"));
        Assert.That(list, Does.Not.Contain((byte)'\r'), "the same on every system");
        Assert.That(Run("build", a.Folder, "--data", game.Dir, "--out", a.Built).Code, Is.Zero);
        Assert.That(File.ReadAllBytes(Path.Combine(a.Built, "list.json")), Is.EqualTo(list));
        File.Delete(Path.Combine(a.Folder, "Resource/image/server/mine/x.png"));
        File.WriteAllText(Path.Combine(a.Built, "files", "note.txt"), "kept");
        Assert.That(Run("build", a.Folder, "--data", game.Dir, "--out", a.Built).Code, Is.Zero);
        Assert.That(Directory.GetFiles(Path.Combine(a.Built, "files")), Has.Length.EqualTo(4));
        Assert.That(ServerPack.Open(a.Built).Files, Has.Count.EqualTo(3));
    }

    [Test]
    public void Blocks_are_built_checked_and_asked_for_by_the_list()
    {
        using var game = Game();
        using var a = new Author();
        a.Put("blocks/words.json", "\ufeff{`words`:{}}").Put("rows/server/drop.json", "no json");
        var (code, text) = Run("build", a.Folder, "--data", game.Dir, "--out", a.Built);
        Assert.That(code, Is.Zero, text);
        var pack = ServerPack.Open(a.Built);
        Assert.That(pack.Files.Select(f => (f.Archive, f.Name)), Is.EqualTo(new[] { ((string)null, "blocks/words.json") }));
        Assert.That(pack.Block("blocks/words.json"), Is.EqualTo("{\"words\":{}}"u8.ToArray()));
        string list = File.ReadAllText(Path.Combine(a.Built, "list.json"));
        Assert.That(list, Does.Contain("\"requires\"").And.Contain("\"screen\""), "an older client says that it is too old");

        // without them the list asks for nothing
        File.Delete(Path.Combine(a.Folder, "blocks/words.json"));
        a.Put("xml/table/server/new.xml", "<ms2><row/></ms2>");
        (code, text) = Run("build", a.Folder, "--data", game.Dir, "--out", a.Built);
        Assert.That(code, Is.Zero, text);
        Assert.That(File.ReadAllText(Path.Combine(a.Built, "list.json")), Does.Not.Contain("requires"));
    }

    [Test]
    public void A_block_the_client_does_not_have_stops_the_build()
    {
        using var game = Game();
        using var a = new Author();
        a.Put("blocks/words.json", "{`words`:{`no.such.word`:1}}").Put("blocks/panels/a.json", "{`id`:`a`,`where`:`place:no.such.place`}").Put("blocks/panels/B.json", "{}");
        var (code, text) = Run("build", a.Folder, "--data", game.Dir, "--out", a.Built);
        Assert.That(code, Is.Not.Zero, text);
        foreach (string name in (string[])["blocks/words.json: ", "blocks/panels/a.json: ", "blocks/panels/B.json: "]) Assert.That(text, Does.Contain(name));
        Assert.That(Directory.Exists(a.Built) && File.Exists(Path.Combine(a.Built, "list.json")), Is.False);
    }

    [Test]
    public void Show_names_a_row_as_a_row_change_does()
    {
        using var game = Game();
        string Shown(params string[] args) { var (code, text) = Run(["show", .. args, "--data", game.Dir]); Assert.That(code, Is.Zero, text); return text; }

        string hood = Shown("string/en/itemname.xml", "--find", "hoo");
        Assert.That(hood, Does.StartWith("string/en/itemname.xml: key[@id='2'][@feature='F']").And.Contains("<key id=\"2\" name=\"Hood\" feature=\"F\" />"));
        Assert.That(hood, Does.Not.Contain("Cap"));
        Assert.That(Shown("itemname", "--find", "Hat"), Does.Contain("string/de/itemname.xml: key").And.Contains("string/en/itemname.xml: key"));
        Assert.That(Shown("Xml/string/en/itemname.xml"), Does.Contain("name=\"Cap\"").And.Contains("Hood"));
        Assert.That(Shown("itemname"), Does.Contain("string/kr/itemname.xml").And.Not.Contains("<key"));
        Assert.That(Shown("itemname", "--find", "Boot"), Does.Contain("no row has \"Boot\""));
        Assert.That(Run("show", "nosuch", "--data", game.Dir).Code, Is.EqualTo(1));
        Assert.That(Shown("Resource/Image/item"), Does.StartWith("item/icon/1.png"));

        // the shown name works as it stands
        using var a = new Author();
        string row = hood.Split('\n')[0].Split(": ", 2)[1].Trim();
        a.Rows($"{{`file`:`string/en/itemname.xml`,`set`:`{row}`,`to`:{{`name`:`Hood of mine`}}}}");
        var (code, text) = Run("check", a.Folder, "--data", game.Dir);
        Assert.That(code, Is.Zero, text);
    }

    [Test]
    public void Show_puts_the_exact_value_first_and_says_what_it_leaves_out()
    {
        using var game = new SmallPack(("table/many.xml", "<ms2>" + string.Concat(Enumerable.Range(1, 90).Select(i => $"<v id=\"{i}5\" />")) + $"<v id=\"5\" text=\"{new string('a', 400)}\" /></ms2>"));
        var (code, text) = Run("show", "table/many.xml", "--data", game.Dir, "--find", "5");
        Assert.That(code, Is.Zero, text);
        Assert.That(text, Does.StartWith("table/many.xml: v[@id='5']").And.Contains(new string('a', 400) + "\" />").And.Contains("warning: 71 more rows are not shown"));
        Assert.That(Run("show", "table/many.xml", "--data", game.Dir, "--find", "5", "--all").Text, Does.Not.Contain("warning: "));
    }

    [Test]
    public void A_name_of_a_file_that_is_nowhere_is_a_warning()
    {
        using var game = Game();
        using var a = new Author();
        a.Put("Resource/Image/server/sword.png", PackFolder.Png(4, 4, 9));
        string Item(string icon) => $"{{`file`:`string/en/itemname.xml`,`add`:`<key id='{icon.GetHashCode()}' icon='{icon}' />`,`key`:[`id`]}}";
        a.Rows(string.Join(',', Item("./Data/Resource/Image/server/sword.png"), Item("item/icon/2.png"), Item("icon0.png"), Item("a/one.nif,a/two.nif")));
        Assert.That(Run("check", a.Folder, "--data", game.Dir).Text, Does.Contain("0 errors, 0 warnings"));

        a.Rows(string.Join(',', Item("./Data/Resource/Image/server/sword.png"), Item("./Data/Resource/Image/server/swrod.png"),
            "{`file`:`string/en/itemname.xml`,`set`:`key[@id='1']`,`to`:{`model`:`Model/spathaa.nif`}}", "{`file`:`table/a.xml`,`add`:`<xblock name='server_medow' />`,`key`:[]}"));
        a.Put("Xml/table/new.xml", "<ms2><v picture=`./Data/Resource/Image/item/icon/3.png` /></ms2>");
        var (code, text) = Run("check", a.Folder, "--data", game.Dir);
        Assert.That(code, Is.Zero, text);
        Assert.That(text, Does.Contain("change 2: names ./Data/Resource/Image/server/swrod.png, which neither the game nor the pack has").And.Contains("change 3: names Model/spathaa.nif,")
            .And.Contains("change 4: names map server_medow.xblock,").And.Contains("Xml/table/new.xml: names ./Data/Resource/Image/item/icon/3.png,").And.Contains("0 errors, 4 warnings"));

        a.Rows(string.Join(',', Enumerable.Range(1, 9).Select(i => Item($"x/{i}.dds"))));
        Assert.That(Run("check", a.Folder, "--data", game.Dir).Text, Does.Contain("rows: 9 changes name files that neither"));
    }

    [Test]
    public void A_byte_order_mark_of_an_editor_does_no_harm()
    {
        using var game = Game();
        using var a = new Author();
        a.Put("pack.json", "\ufeff{`id`:`mine`,`name`:`Mine`,`revision`:3,`base`:{`region`:`KMS`,`version`:2525},`needed`:true}")
            .Put("rows/a.json", "\ufeff{`changes`:[{`file`:`string/en/itemname.xml`,`set`:`key[@id='1']`,`to`:{`name`:`Helm`}}]}");
        var (code, text) = Run("build", a.Folder, "--data", game.Dir, "--out", a.Built);
        Assert.That(code, Is.Zero, text);
        string list = Path.Combine(a.Built, "list.json");
        File.WriteAllBytes(list, [0xef, 0xbb, 0xbf, .. File.ReadAllBytes(list)]);
        using var laid = game.Open(ServerPack.Open(a.Built));
        Assert.That(Encoding.UTF8.GetString(laid.Read("Xml", "string/en/itemname.xml")), Is.EqualTo(Items.Replace("Cap", "Helm")));
    }

    [Test]
    public void Every_fault_is_said_at_once()
    {
        using var game = Game();
        using var a = new Author();
        a.Rows("{`file`:`string/en/itemname.xml`,`set`:`key[@id='2']`,`to`:{`name`:`x`}}",
                "{`file`:`string/*/itemname.xml`,`set`:`key[@id='1']`,`to`:{`name`:`x`}}",
                "{`file`:`table/a.xml`,`remove`:`row[@id='5']`}",
                "{`file`:`table/none.xml`,`remove`:`row`}")
            .Put("rows/b.json", "{`changes`:[{`file`:`table/a.xml`,`set`:`row`,`to`:{`n`:`http://x`}}]}")
            .Put("Resource/Image/server/copy.png", icon)
            .Put("Resource/Image/server/no.png", "text")
            .Put("Xml/table/a.xml", "<ms2><row/></ms2>")
            .Put("Resource/Model/Item/x.nif", "Gamebryo")
            .Put("Resource/Shaders/x.png", icon)
            .Put("Resource/Image/server/x.exe", "MZ");
        var (code, text) = Run("build", a.Folder, "--data", game.Dir, "--out", a.Built);
        TestContext.Out.WriteLine(text);
        Assert.That(code, Is.EqualTo(1));
        Assert.That(Directory.Exists(a.Built), Is.False);
        foreach (string line in (string[])["rows/a.json: change 1: ", "rows/a.json: change 3: ", "rows/a.json: change 4: table/none.xml: ", "rows/b.json: change 1: ", "Resource/Image/server/copy.png: it is the game's own Resource/Image/item/icon/1.png",
            "Resource/Image/server/no.png: ", "Xml/table/a.xml: the game has this file", "Resource/Model/Item/x.nif: ", "Resource/Shaders/x.png: ", "Resource/Image/server/x.exe: "])
            Assert.That(text, Does.Contain("\nerror: " + line));
        // the rows that a too short name fits, and the languages a * change is not for
        Assert.That(text, Does.Contain("\n    <key id=\"2\" name=\"Hood\" feature=\"F\">"));
        Assert.That(text, Does.Contain("warning: rows/a.json: change 2: ").And.Contain("(string/kr/itemname.xml)"));
        Assert.That(text, Does.Contain("10 errors"));
    }

    [TestCase("{`id`:`mine`}", "\"needed\" is missing")]
    [TestCase("{`id`:`mine`,`name`:`M`,`revision`:1,`base`:{`region`:`GMS2`,`version`:12},`needed`:true}", "made for GMS2 game data")]
    [TestCase("{`id`:`a b`,`name`:`M`,`revision`:1,`base`:{`region`:`KMS`,`version`:2525},`needed`:true}", "pack.json: \"id\" has letters")]
    [TestCase("{`id`:`a`,`name`:`\\ud800`,`revision`:1,`base`:{`region`:`KMS`,`version`:2525},`needed`:true}", "pack.json")]
    [TestCase("{`id`:`a`,`id`:`b`}", "pack.json")]
    [TestCase("[1", "pack.json")]
    [TestCase("[]", "pack.json: it is no object")]
    [TestCase("{`id`:`mine`,`name`:`M`,`revision`:1,`base`:{`region`:`KMS`,`version`:2525},`needed`:true,`assets`:[{`id`:`00000000-0000-0000-0000-000000000001`,`archive`:`Resource/Model/Item`,`entry`:`x.nif`}]}", "there is no Resource/Model/Item/x.nif")]
    public void A_wrong_head_is_said(string head, string says)
    {
        using var game = Game();
        using var a = new Author();
        a.Put("pack.json", head);
        var (code, text) = Run("check", a.Folder, "--data", game.Dir);
        Assert.That(code, Is.EqualTo(1));
        Assert.That(text, Does.Contain(says));
    }

    [Test]
    public void Help_explains_each_command_and_is_no_fault()
    {
        foreach (string command in (string[])["show", "check", "build", "merge", "compare"])
            foreach (string[] line in (string[][])[[command, "--help"], ["help", command], [command, "x", "-h"]])
            {
                var (code, text) = Run(line);
                Assert.That(code, Is.Zero, text);
                Assert.That(text, Does.StartWith("server-data " + command + " <").And.Contain("Example: server-data " + command + " "));
            }
        foreach (string[] line in (string[][])[["--help"], ["-h"], ["help"]])
        {
            var (code, text) = Run(line);
            Assert.That(code, Is.Zero, text);
            Assert.That(text, Does.Contain("server-data compare <game folder>").And.Contain("2 when the command line is wrong"));
        }
        Assert.That(Run("mend", "--help").Code, Is.EqualTo(2));
        Assert.That(Run("help", "mend").Code, Is.EqualTo(2));
    }

    [Test]
    public void The_version_says_for_which_clients_the_packs_are()
    {
        var (code, text) = Run("--version");
        Assert.That(code, Is.Zero, text);
        Assert.That(text, Does.StartWith("server-data ").And.Contain("format 1").And.Contain("MS2Godot 0.826 and later").And.Contain("KMS").And.Contain("GMS2"));
    }

    [Test]
    public void A_built_pack_has_the_clients_it_is_for()
    {
        using var game = Game();
        using var a = new Author();
        a.Put("Xml/table/server/new.xml", "<ms2><own/></ms2>");
        string to = Path.Combine(a.Dir, "built");
        Assert.That(Run("build", a.Folder, "--data", game.Dir, "--out", to).Text, Does.Contain("the pack is for MS2Godot 0.826 and later, with KMS game data\n"));
        Assert.That(Run("check", a.Folder, "--data", game.Dir).Text, Does.Not.Contain("the pack is for"));
    }

    [Test]
    public void A_message_has_the_line_of_the_file()
    {
        using var game = Game();
        using var a = new Author();
        a.Put("rows/a.json", "\ufeff{\n  \"note\": [1,\n 2],\n  \"changes\": [\n    { \"file\": \"string/*/itemname.xml\", \"set\": \"key[@id='2']\", \"to\": { \"name\": \"x\" } },\n\n"
            + "    {\n      \"file\": \"table/none.xml\", \"remove\": \"a\" }\n  ]\n}\n");
        a.Put("rows/b.json", "{ \"changes\": [\n  { \"file\": \"string/*/itemname.xml\" }\n] }");
        a.Put("rows/c.json", "{ \"changes\": [\n  { \"file\": \"string/*/itemname.xml\",\n ! } ] }");
        a.Put("Xml/table/server/new.xml", "<ms2>\n  <a/>\n  <b c='http://x'/>\n</ms2>");
        var (code, text) = Run("check", a.Folder, "--data", game.Dir);
        Assert.That(code, Is.EqualTo(1));
        Assert.That(text, Does.Match(@"(?m)^error: rows/b\.json: change 1: .*\(line 2\)$").And.Match(@"(?m)^error: rows/c\.json: .*[^|]\(line 3\)$")
            .And.Match(@"(?m)^error: Xml/table/server/new\.xml: .*web address.*\(line 3\)$").And.Not.Contain("LineNumber"));
        File.Delete(Path.Combine(a.Folder, "rows", "b.json"));
        File.Delete(Path.Combine(a.Folder, "rows", "c.json"));
        File.Delete(Path.Combine(a.Folder, "Xml", "table", "server", "new.xml"));
        Assert.That(Run("check", a.Folder, "--data", game.Dir).Text, Does.Match(@"(?m)^error: rows/a\.json: change 2: .*\(line 7\)$"));
        File.Delete(Path.Combine(a.Folder, "rows", "a.json"));
        a.Put("pack.json", "{\n  \"id\": \"a\",\n  \"name\": \"A\",\n  \"revision\": 1,\n  \"base\": \"GMS2\",\n  \"needed\": true,\n  \"odd\": 1\n}");
        a.Put("Xml/table/server/new.xml", "<ms2><own/></ms2>");
        Assert.That(Run("check", a.Folder, "--data", game.Dir).Text, Does.Match(@"(?m)^error: pack\.json: ""base"" .*\(line 5\)$").And.Match(@"(?m)^warning: pack\.json: ""odd"" .*\(line 7\)$"));
    }

    [Test]
    public void The_built_folder_never_takes_the_place_of_another()
    {
        using var game = Game();
        using var a = new Author();
        a.Put("Xml/table/server/new.xml", "<ms2/>");
        string other = Path.Combine(a.Dir, "other");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "x"), "x");
        foreach (string to in (string[])[other, a.Folder, Path.Combine(a.Folder, "out"), a.Dir])
            Assert.That(Run("build", a.Folder, "--data", game.Dir, "--out", to).Code, Is.EqualTo(1), to);
        Assert.That(Directory.GetFileSystemEntries(other), Has.Length.EqualTo(1));
        Assert.That(Directory.GetFileSystemEntries(a.Folder), Has.Length.EqualTo(2));
    }

    [TestCase(), TestCase("check"), TestCase("check", "x"), TestCase("check", "x", "--data"), TestCase("compare", "x", "--out", "y"), TestCase("build", "x", "--data", "y", "--force"), TestCase("check", "x", "--data", "y", "--nifxml"), TestCase("merge", "x", "--data", "y"), TestCase("build", "x", "--data", "y", "--out", "z", "--import")]
    public void A_wrong_command_line_shows_the_right_ones(params string[] args)
    {
        var (code, text) = Run(args);
        Assert.That(code, Is.EqualTo(2));
        Assert.That(text, Does.Contain("server-data compare <game folder> <changed folder> --out <folder> [--nifxml <file>]"));
    }

    static SmallPack MergeGame(params (string, string)[] more) => new SmallPack([("string/en/itemname.xml", Items), ("string/de/itemname.xml", Items), ("table/a.xml", "<ms2/>"), .. more])
        .Write("Resource/Image", ("item/icon/1.png", icon)).Write("Resource/Exported", ("xblock/old.xblock", "<game/>"u8.ToArray()))
        .Write("Server", ("table/Server/Drop.xml", "<ms2><d id=\"1\" n=\"1\"/><d id=\"2\" n=\"1\"/></ms2>"u8.ToArray()), ("AI/Boss.xml", "<ai/>"u8.ToArray()));

    static string Text(PackSet packs, string archive, string entry) => Encoding.UTF8.GetString(packs.Read(archive, entry));

    [Test]
    public void A_merged_folder_has_the_pack_in_its_archives_and_links_for_the_rest()
    {
        using var game = MergeGame();
        File.WriteAllText(Path.Combine(game.Dir, "loose.txt"), "x");
        File.SetAttributes(game.Body, FileAttributes.ReadOnly);
        using var a = new Author();
        a.Rows("{`file`:`string/*/itemname.xml`,`set`:`key[@id='2'][not(@feature)]`,`to`:{`name`:`Helm`}}")
            .Put("Xml/Table/server/New.xml", "<ms2><row/></ms2>").Put("Resource/Image/server/x.png", PackFolder.Png(3, 3))
            .Put("Server/table/server/Own.xml", "<ms2><own/></ms2>").Put("Server/AI/boss.xml", "<ai n=`2`/>").Put("Server/Xml/table/a.xml", "<ms2><r id=`1`/></ms2>")
            .Put("rows/server/drop.json", "{`changes`:[{`file`:`table/Server/Drop.xml`,`set`:`d[@id='2']`,`to`:{`n`:`5`}},{`file`:`table/server/Own.xml`,`set`:`own`,`to`:{`n`:`6`}}]}")
            .Put("rows/server/Xml/a.json", "{`changes`:[{`file`:`table/a.xml`,`set`:`r[@id='1']`,`to`:{`n`:`7`}}]}");
        var (code, text) = Run("merge", a.Folder, "--data", game.Dir, "--out", a.Built);
        TestContext.Out.WriteLine(text);
        File.SetAttributes(game.Body, FileAttributes.Normal);
        Assert.That(code, Is.Zero, text);
        Assert.That(text, Does.Contain("Xml: 3 entries changed, 1 new").And.Contain("Server: 2 entries changed, 1 new").And.Contain("5 files for the server only merged too").And.Contain("0 errors, 0 warnings"));

        using var merged = new PackSet(a.Built);
        foreach (string l in (string[])["en", "de"]) Assert.That(Text(merged, "Xml", $"string/{l}/itemname.xml"), Is.EqualTo(Items.Replace("Hat", "Helm")));
        Assert.That(merged.List("Xml"), Is.EqualTo(new[] { "string/en/itemname.xml", "string/de/itemname.xml", "table/a.xml", "table/server/new.xml" }), "new names as the import looks for them");
        Assert.That(merged.List("Server"), Is.EqualTo(new[] { "table/Server/Drop.xml", "AI/Boss.xml", "table/Server/Own.xml" }), "the server's own spelling");
        Assert.That(Text(merged, "Xml", "table/a.xml"), Is.EqualTo("<ms2><r id=\"1\" n=\"7\"/></ms2>"), "the rows go over the files");
        Assert.That(Text(merged, "Server", "table/Server/Drop.xml"), Is.EqualTo("<ms2><d id=\"1\" n=\"1\"/><d id=\"2\" n=\"5\"/></ms2>"));
        Assert.That(Text(merged, "Server", "table/Server/Own.xml"), Is.EqualTo("<ms2><own n=\"6\"/></ms2>"));
        Assert.That(Text(merged, "Server", "AI/Boss.xml"), Is.EqualTo("<ai n=\"2\"/>"));

        // the pictures are for the players only, and what the pack does not touch is not copied
        foreach (string link in (string[])["Resource", "loose.txt"]) Assert.That(new FileInfo(Path.Combine(a.Built, link)).LinkTarget, Is.EqualTo(Path.Combine(game.Dir, link)));
        foreach (string own in (string[])["Xml.m2d", "Xml.m2h", "Server.m2d", "Server.m2h"]) Assert.That(new FileInfo(Path.Combine(a.Built, own)).LinkTarget, Is.Null);
        Assert.That(File.ReadAllBytes(Path.Combine(a.Built, "Xml.m2d")).AsSpan().StartsWith(File.ReadAllBytes(game.Body)), "the old data stays where it was");
        Assert.That(Directory.Exists(a.Built + ".part"), Is.False);
    }

    [Test]
    public void A_merge_for_the_import_writes_the_files_it_reads()
    {
        using var game = MergeGame(("item/2/00/20000001.xml", "<ms2><property/></ms2>"), ("map/02000001.xml", "<ms2/>"), ("table/na/x.xml", "<ms2/>"));
        using var a = new Author();
        a.Rows("{`file`:`itemdata/200.xml`,`add`:`<item id='20099901'><property type='1'/><limit/></item>`,`key`:[`id`]}",
                "{`file`:`itemdata/200.xml`,`add`:`<item id='20000001'><property type='9'/></item>`,`key`:[`id`]}",
                "{`file`:`itemdata/200.xml`,`set`:`item[@id='20000001']/property`,`to`:{`type`:`3`}}",
                "{`file`:`table/fielddata.xml`,`add`:`<fieldData id='2099901'><cubes/></fieldData>`,`key`:[`id`]}",
                "{`file`:`npcdata/110.xml`,`add`:`<npc id='11099901'/>`,`key`:[`id`]}",
                "{`file`:`string/en/itemname.xml`,`add`:`<key id='20099901' name='Coin'/>`,`key`:[`id`]}",
                "{`file`:`skilldata/103.xml`,`set`:`skill[@id='10300001']/level[@value='1']/consume/stat`,`to`:{`sp`:`5`}}")
            .Put("Resource/Exported/xblock/server/new.xblock", "<game><entitySet/></game>").Put("Resource/Image/server/x.png", PackFolder.Png(3, 3)).Put("Sound/mine.fev", [.. "RIFF"u8, 0, 0, 0, 0, .. "FEV more"u8]);
        var (code, text) = Run("merge", a.Folder, "--data", game.Dir, "--out", a.Built, "--import");
        TestContext.Out.WriteLine(text);
        Assert.That(code, Is.Zero, text);
        foreach (string line in (string[])["itemdata/200.xml: 1 new row written as a file in item/", "table/fielddata.xml: 1 new row written as a file in map/", "2 pictures and sounds not merged",
            "warning: rows/a.json: change 2: ", "there is a item/2/00/20000001.xml already; it stays", "warning: itemdata/200.xml: 1 change left out", "warning: npcdata/110.xml: 1 change left out",
            "skilldata/103.xml: 1 change not written here, the server's import takes them from the played client's merged folder", "0 errors, 3 warnings"])
            Assert.That(text, Does.Contain(line));
        using var merged = new PackSet(a.Built);
        Assert.That(Text(merged, "Xml", "item/2/00/20099901.xml"), Is.EqualTo("<ms2><property type=\"1\" /><limit /></ms2>"));
        Assert.That(Text(merged, "Xml", "item/2/00/20000001.xml"), Is.EqualTo("<ms2><property/></ms2>"));
        Assert.That(Text(merged, "Xml", "map/02099901.xml"), Is.EqualTo("<ms2><cubes /></ms2>"));
        Assert.That(Text(merged, "Xml", "string/en/itemname.xml"), Does.Contain("Coin"));
        Assert.That(merged.Exists("Resource/Exported", "xblock/server/new.xblock"));
        Assert.That(new FileInfo(Path.Combine(a.Built, "Resource", "Image.m2d")).LinkTarget, Is.EqualTo(Path.Combine(game.Dir, "Resource", "Image.m2d")));

        (code, text) = Run("merge", a.Folder, "--data", game.Dir, "--out", Path.Combine(a.Dir, "plain"));
        Assert.That((code, Directory.Exists(Path.Combine(a.Dir, "plain"))), Is.EqualTo((1, false)), "without the word it is the client's layout");
        Assert.That(text, Does.Contain("error: rows/a.json: change 5: npcdata/110.xml: "));
        a.Put("pack.json", "{`id`:`mine`,`name`:`M`,`revision`:1,`base`:{`region`:`GMS2`,`version`:12},`needed`:true}");
        Assert.That(Run("merge", a.Folder, "--data", game.Dir, "--out", Path.Combine(a.Dir, "plain")).Text, Does.Contain("made for GMS2 game data").And.Contain("merged with --import"));
    }

    [Test]
    public void A_new_item_of_a_merge_for_the_import_has_its_slots()
    {
        const string hat = "<slots><slot name=\"CP\"><asset name=\"hat.nif\" /></slot></slots>", dye = "<customize colorPalette=\"2\" defaultColorIndex=\"4\" />";
        using var game = MergeGame(("item/1/32/13200001.xml", $"<ms2><environment><property/>{hat}{dye}</environment></ms2>"), ("itempreset/1/32/13200002.xml", $"<ms2>{hat}</ms2>"));
        using var a = new Author();
        string Item(int id, string rows) => $"{{`file`:`itemdata/132.xml`,`add`:`<item id='{id}'>{rows}</item>`,`key`:[`id`]}}";
        string Wears(int look) => $"<environment><tool itemPreset='{look}'/></environment>";
        string Look(int id) => $"{{`file`:`itemmodel/132.xml`,`add`:`<ItemModel id='{id}'><slots><slot name='RH'/></slots><customize colorPalette='3' defaultColorIndex='7, 8'/></ItemModel>`,`key`:[`id`]}}";
        a.Rows(Item(13299901, Wears(13299901)), Item(13299902, Wears(13200001)), Item(13299903, Wears(13200002)), Item(13299904, Wears(13299999)),
            Item(13299905, "<environment feature='A'><tool itemPreset='13299901'/><slots/></environment>" + Wears(13299901)), Look(13299901), Look(13299902));
        var (code, text) = Run("merge", a.Folder, "--data", game.Dir, "--out", a.Built, "--import");
        TestContext.Out.WriteLine(text);
        Assert.That(code, Is.Zero, text);
        Assert.That(text, Does.Contain("has the look 13299999, so the server lets no one put the item on"));
        Assert.That(text, Does.Contain("itemmodel/132.xml: 1 change left out"), "the look that no new item has");
        using var merged = new PackSet(a.Built);
        string Of(int id) => Text(merged, "Xml", $"item/1/32/{id}.xml");
        const string own = "<slots><slot name=\"RH\" /></slots><customize colorPalette=\"3\" defaultColorIndex=\"7\" /></environment>";
        Assert.That(Of(13299901), Is.EqualTo("<ms2><environment><tool itemPreset=\"13299901\" />" + own + "</ms2>"));
        Assert.That(Of(13299902), Is.EqualTo($"<ms2><environment><tool itemPreset=\"13200001\" />{hat}{dye}</environment></ms2>"));
        Assert.That(Of(13299903), Is.EqualTo($"<ms2><environment><tool itemPreset=\"13200002\" />{hat}</environment></ms2>"));
        Assert.That(Of(13299904), Is.EqualTo("<ms2><environment><tool itemPreset=\"13299999\" /></environment></ms2>"));
        Assert.That(Of(13299905), Is.EqualTo("<ms2><environment feature=\"A\"><tool itemPreset=\"13299901\" /><slots /></environment><environment><tool itemPreset=\"13299901\" />" + own + "</ms2>"));
    }

    [Test]
    public void A_merge_with_a_fault_leaves_nothing()
    {
        using var game = MergeGame();
        using var a = new Author();
        a.Put("Server/bad.xml", "<a>").Put("rows/server/a.json", "{`changes`:[{`file`:`table/none.xml`,`remove`:`r`},{`file`:`table/Server/Drop.xml`,`set`:`d`,`to`:{`n`:`5`}},{`file`:`table/Server/Drop.xml`,`remove`:`d[@id='9']`}]}");
        var (code, text) = Run("merge", a.Folder, "--data", game.Dir, "--out", a.Built);
        Assert.That(code, Is.EqualTo(1));
        foreach (string line in (string[])["Server/bad.xml: ", "rows/server/a.json: change 1: Server has no table table/none.xml", "rows/server/a.json: change 2: ", "rows/server/a.json: change 3: "])
            Assert.That(text, Does.Contain("error: " + line));
        Assert.That(text, Does.Contain("4 errors"));
        Assert.That(Directory.GetFileSystemEntries(a.Dir), Has.Length.EqualTo(1));

        File.Delete(Path.Combine(a.Folder, "Server/bad.xml"));
        Directory.Delete(Path.Combine(a.Folder, "rows"), true);
        foreach (string to in (string[])[a.Folder, Path.Combine(a.Folder, "out"), a.Dir, game.Dir, Path.Combine(game.Dir, "out"), Path.Combine(game.Dir, "Resource")])
            Assert.That(Run("merge", a.Folder, "--data", game.Dir, "--out", to).Code, Is.EqualTo(1), to);
        Directory.CreateDirectory(a.Built + ".part");
        (code, text) = Run("merge", a.Folder, "--data", game.Dir, "--out", a.Built);
        Assert.That((code, text.Contains("delete it")), Is.EqualTo((1, true)), text);
        Assert.That(Directory.Exists(a.Built), Is.False);
        Directory.Delete(a.Built + ".part");
        a.Put("Xml/table/a,b.xml", "<ms2><own/></ms2>");
        Assert.That(Run("merge", a.Folder, "--data", game.Dir, "--out", a.Built).Text, Does.Contain("error: table/a,b.xml: an archive can not have a name with a comma"));
        Assert.That(Directory.GetFileSystemEntries(a.Dir), Has.Length.EqualTo(1), "and the half of a folder is gone");
        a.Put("Server/a.txt", "");
        Assert.That(Run("merge", a.Folder, "--data", game.Dir, "--out", a.Built).Text, Does.Contain("error: Server/a.txt: a file of 0 bytes"));
        File.Delete(Path.Combine(a.Folder, "Server/a.txt"));
        File.Delete(Path.Combine(a.Folder, "Xml/table/a,b.xml"));
        Directory.CreateDirectory(a.Built);
        Assert.That(Run("merge", a.Folder, "--data", game.Dir, "--out", a.Built).Code, Is.Zero, "an empty folder may be there");
        Assert.That(Run("merge", a.Folder, "--data", game.Dir, "--out", a.Built).Code, Is.EqualTo(1), "a full one not");
    }

    /// <summary>On the game's own archives, whose index has another form than the small ones of the tests.</summary>
    [Test, GameData]
    public void A_copy_of_a_game_archive_reads_back()
    {
        string data = DataSets.Dir();
        using var packs = new PackSet(data);
        string archive = PackIndex.Archives(data).Where(n => n.StartsWith("Resource/", StringComparison.Ordinal) && packs.FilesOf(n) is [_, var index] && !PackIndex.IsSplit(index) && packs.List(n).Take(3).Count() == 3)
            .MinBy(n => new FileInfo(packs.FilesOf(n)[0]).Length);
        var names = packs.List(archive).ToList();
        using var a = new Author();
        string to = Path.Combine(a.Dir, "copy", archive);
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        Directory.CreateDirectory(Path.Combine(a.Dir, "copy", "Resource"));
        byte[] own = [.. Enumerable.Range(0, 5000).Select(i => (byte)(i * i))];
        ArchiveCopy.Write(packs.FilesOf(archive)[0], packs.FilesOf(archive)[1], to + ".m2d", to + ".m2h",
            new Dictionary<string, Func<byte[]>> { [names[1].ToUpperInvariant()] = () => own, ["server/new.txt"] = () => own[..10] });
        TestContext.Out.WriteLine($"{archive}: {names.Count} entries");
        using var copy = new PackSet(Path.Combine(a.Dir, "copy"));
        Assert.That(copy.List(archive), Is.EqualTo(names.Append("server/new.txt")));
        foreach (string name in names) Assert.That(copy.Read(archive, name).AsSpan().SequenceEqual(name == names[1] ? own : packs.Read(archive, name)), name);
        Assert.That(copy.Read(archive, "server/new.txt"), Is.EqualTo(own[..10]));
    }

    [Test]
    public void Two_folders_give_an_authors_folder()
    {
        byte[] own = PackFolder.Png(5, 5, 77);
        using var game = Game().Write("Server", ("drop.xml", "<a/>"u8.ToArray())).Write("Resource/Exported", ("x.xml", "<a/>"u8.ToArray()));
        using var changed = new SmallPack(("string/en/itemname.xml", Items.Replace("Hat", "Helm")), ("string/de/itemname.xml", Items), ("string/kr/itemname.xml", "<ms2><key id=\"2\"/></ms2>"), ("table/server/new.xml", "<ms2><r/></ms2>"))
            .Write("Resource/Image", ("item/icon/1.png", own), ("item/icon/2.png", PackFolder.Png(2, 2, 3)), ("server/x.txt", "x"u8.ToArray()))
            .Write("Server", ("drop.xml", "<b/>"u8.ToArray())).Write("Resource/Exported", ("x.xml", "<b/>"u8.ToArray())).Write("Other", ("a", "b"u8.ToArray()));
        Directory.CreateDirectory(Path.Combine(changed.Dir, "lua"));
        File.WriteAllText(Path.Combine(changed.Dir, "lua", "a.lua"), "x");
        using var a = new Author();
        string to = Path.Combine(a.Dir, "My pack");
        var (code, text) = Run("compare", game.Dir, changed.Dir, "--out", to);
        TestContext.Out.WriteLine(text);
        Assert.That(code, Is.Zero);
        foreach (string line in (string[])["Xml/table/a.xml", "Resource/Image/server/x.txt", "Server", "Resource/Exported/x.xml", "Other", "lua/a.lua"])
            Assert.That(text, Does.Contain($"\nwarning: {line}: can not be in a pack: "));
        Assert.That(Directory.GetFiles(to, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(to, f).Replace('\\', '/')),
            Is.EquivalentTo(new[] { "pack.json", "rows/string-en.json", "Xml/table/server/new.xml", "Resource/Image/item/icon/1.png" }));

        Assert.That(Run("build", to, "--data", game.Dir, "--out", a.Built).Code, Is.Zero);
        using var laid = game.Open(ServerPack.Open(a.Built));
        Assert.That(Encoding.UTF8.GetString(laid.Read("Xml", "string/en/itemname.xml")), Is.EqualTo(Items.Replace("Hat", "Helm")));
        Assert.That(laid.Read("Resource/Image", "item/icon/1.png"), Is.EqualTo(own));

        Assert.That(Run("compare", game.Dir, changed.Dir, "--out", to).Code, Is.EqualTo(1), "a folder with things in it");
        Assert.That(Run("compare", game.Dir, game.Dir, "--out", Path.Combine(a.Dir, "same")).Code, Is.Zero);
        Assert.That(Directory.Exists(Path.Combine(a.Dir, "same")), Is.False);
    }

    [Test]
    public void Many_files_for_one_reason_take_one_line_and_a_list()
    {
        using var game = new SmallPack([("string/en/itemname.xml", Items), .. Enumerable.Range(0, 9).Select(i => ($"trigger/{i}/main.xml", "<a/>"))]);
        using var changed = new SmallPack(("string/en/itemname.xml", Items.Replace("Hat", "Helm")));
        using var a = new Author();
        string to = Path.Combine(a.Dir, "found");
        var (code, text) = Run("compare", game.Dir, changed.Dir, "--out", to);
        Assert.That(code, Is.Zero, text);
        Assert.That(text, Does.Contain("warning: Xml/trigger: 9 files can not be in a pack: ").And.Contain("(Xml/trigger/0/main.xml and others)").And.Contain("1 warning\n"));
        var names = File.ReadAllLines(Path.Combine(to, "left-out.txt"));
        Assert.That(names.Select(n => n.Split(':')[0]), Is.EqualTo(Enumerable.Range(0, 9).Select(i => $"Xml/trigger/{i}/main.xml")));
        (code, text) = Run("build", to, "--data", game.Dir, "--out", a.Built);
        Assert.That((code, text.Contains("left-out")), Is.EqualTo((0, false)), text);
    }

    [Test]
    public void Many_copies_take_one_line_and_all_have_one_when_asked()
    {
        using var game = Game();
        using var a = new Author();
        for (int i = 0; i < 7; i++) a.Put($"Resource/Image/server/{i}.png", PackFolder.Png(2, 2, 3)).Put($"Resource/Image/server/{i}/1.png", PackFolder.Png(9, 9, (byte)i));
        var (code, text) = Run("check", a.Folder, "--data", game.Dir);
        Assert.That(code, Is.EqualTo(1));
        Assert.That(text, Does.Contain("error: Resource/Image: 7 files are the game's own; the players have them, so name those (Resource/Image/server/0.png and others)"));
        Assert.That(text, Does.Contain("warning: Resource/Image: 7 files have a name that the game uses; ").And.Contain("--all has a line for each").And.Contain("1 error, 1 warning"));
        (code, text) = Run("check", a.Folder, "--data", game.Dir, "--all");
        Assert.That(code, Is.EqualTo(1));
        for (int i = 0; i < 7; i++) Assert.That(text, Does.Contain($"error: Resource/Image/server/{i}.png: it is the game's own Resource/Image/item/icon/2.png; "));
        Assert.That(text, Does.Contain("7 errors, 7 warnings"));
    }

    [Test]
    public void A_map_that_nobody_can_play_in_is_said()
    {
        static string Map(params string[] models) => "<game><entitySet>" + string.Concat(models.Select((m, i) => $"<entity id=`{i}` modelName=`{m}` name=`{i}`/>")) + "</entitySet></game>";
        using var game = Game().Write("Resource/Exported", ("xblock/old.xblock", Encoding.UTF8.GetBytes(Map())), ("flat/ms2bounding.flat", "<model/>"u8.ToArray()), ("flat/spawnpointpc.flat", "<model/>"u8.ToArray()));
        using var a = new Author();
        a.Put("Resource/Exported/xblock/bare.xblock", Map("MS2Bounding")).Put("Resource/Exported/xblock/good.xblock", Map("MS2Bounding", "SpawnPointPC", "MS2Bounding"))
            .Put("Xml/mapxblock/good.xml", "<ms2><fog near=`1` far=`2`/></ms2>");
        var (code, text) = Run("check", a.Folder, "--data", game.Dir);
        Assert.That(code, Is.Zero, text);
        foreach (string line in (string[])["needs two MS2Bounding objects", "has no SpawnPointPC", "has no Xml/mapxblock/bare.xml"])
            Assert.That(text, Does.Contain("warning: Resource/Exported/xblock/bare.xblock: the map " + line));
        Assert.That(text, Does.Contain("0 errors, 3 warnings"));

        a.Put("Resource/Exported/xblock/good.xblock", Map("MS2Bounding", "SpawnPointPC", "MS2Bounding", "he_ground_grss"));
        Assert.That(Run("check", a.Folder, "--data", game.Dir).Text, Does.Contain("good.xblock: names the map part he_ground_grss, which neither").And.Contains("0 errors, 4 warnings"));
    }

    /// <summary>The example beside the tool, on the game's own data: a potion with another name, a new item with an own icon and
    /// a small map made of the game's parts.</summary>
    [Test, GameData]
    public void The_example_builds_and_shows()
    {
        string data = DataSets.Dir();
        using var plain = new PackSet(data);
        bool korean = Ms2.Ui.LobbyFeatures.LocaleOf(plain) == "KR";
        using var a = new Author();
        var (code, text) = Run("build", Path.Combine(TestContext.CurrentContext.TestDirectory, "server-data-example", korean ? "kms" : "gms2"), "--data", data, "--out", a.Built);
        Assert.That(code, Is.Zero, text);
        Assert.That(text, Does.Contain("0 errors, 0 warnings"));
        Assert.That(plain.Exists("Xml", "item/2/00/20099901.xml") || Encoding.UTF8.GetString(plain.Read("Xml", "string/en/itemname.xml")).Contains("20099901"), Is.False, "the example's number is free");

        using var laid = new PackSet(data, ServerPack.Open(a.Built));
        string names = Encoding.UTF8.GetString(laid.Read("Xml", "string/en/itemname.xml"));
        Assert.That(names, Does.Contain("Potion of the Example").And.Contain("Example Coin"));
        string item = Encoding.UTF8.GetString(laid.Read("Xml", korean ? "itemdata/200.xml" : "item/2/00/20099901.xml"));
        Assert.That(item, Does.Contain("./Data/Resource/Image/server/example/coin.png"));
        Assert.That(laid.Read("Resource/Image", "server/example/coin.png"), Has.Length.GreaterThan(100));
        var field = FieldData.FindById(laid, 90099901);
        Assert.That(field?.XBlock, Is.EqualTo("server_example_meadow"), "the new map has its row");
        var map = FieldMap.Load(laid, new FlatLibrary(laid), field.XBlock);
        Assert.That(map.Entities.Where(e => e.Flat == null).Select(e => e.ModelName), Is.Empty, "every part of the map is one the game has");
        Assert.That(map.OfModel("SpawnPointPC").Count(), Is.EqualTo(1));
        Assert.That(map.OfModel("MS2Bounding").Count(), Is.EqualTo(2));
        string sky = Encoding.UTF8.GetString(laid.Read("Xml", "mapxblock/server_example_meadow.xml"));
        Assert.That(plain.FindByFileName("Resource/Image", System.Xml.Linq.XDocument.Parse(sky.TrimStart('\ufeff')).Descendants("clientProperty").First().Attribute("bgDay")?.Value ?? "none"), Is.Not.Null, "the sky's picture is the game's");
        Assert.That(FieldData.FindById(plain, 90099901), Is.Null, "and the game itself does not know it");
    }

    /// <summary>A folder from a stranger. Each of these once hung the tool, ended it or packed a file of its user without a word.</summary>
    [Test, Platform(Exclude = "Win", Reason = "links need rights there")]
    public void Links_in_an_author_folder_do_no_harm()
    {
        using var game = Game();
        (int, string) Of(Action<Author> with, params string[] more)
        {
            using var a = new Author();
            a.Put("Xml/server/own.xml", "<ms2><own/></ms2>");
            with(a);
            return Run([more.Length > 0 ? "build" : "check", a.Folder, "--data", game.Dir, .. more.Length > 0 ? (string[])["--out", a.Built] : []]);
        }
        static void Link(Author a, string rel, string to)
        {
            string at = Path.Combine(a.Folder, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(at));
            File.CreateSymbolicLink(at, to);
        }

        // in circles: two of them are 2^40 folders
        var (code, text) = Of(a => { Link(a, "Xml/a", "."); Link(a, "Xml/b", ".."); Link(a, "Xml/server/c", a.Folder); Link(a, "Xml/d", "d"); });
        Assert.That((code, text), Is.EqualTo((1, text)));
        Assert.That(text, Does.Contain("error: Xml/d: ").And.Contains("1 error, "));
        // no circle, and still more folders than anybody can read
        (code, text) = Of(a =>
        {
            for (int i = 0; i < 30; i++) { Directory.CreateDirectory(Path.Combine(a.Dir, $"s{i}")); foreach (string n in (string[])["a", "b"]) File.CreateSymbolicLink(Path.Combine(a.Dir, $"s{i}", n), Path.Combine(a.Dir, $"s{i + 1}")); }
            Directory.CreateDirectory(Path.Combine(a.Dir, "s30"));
            Link(a, "Xml/many", Path.Combine(a.Dir, "s0"));
        });
        Assert.That(code, Is.EqualTo(1), text);
        Assert.That(text, Does.Contain("has more than 200000 files and folders"));

        // a device has no end, and a link may lead to nothing
        (code, text) = Of(a => { Link(a, "Xml/server/zero.xml", "/dev/zero"); Link(a, "Xml/server/none.xml", "nowhere.xml"); });
        Assert.That(code, Is.EqualTo(1), text);
        Assert.That(text, Does.Contain("Xml/server/zero.xml: a file of 0 bytes").And.Contains("Xml/server/none.xml: a link to a file that is not there").And.Contains("2 errors"));
        (code, text) = Of(a => { File.Delete(Path.Combine(a.Folder, "pack.json")); Link(a, "pack.json", "/dev/zero"); });
        Assert.That(code, Is.EqualTo(1), text);
        Assert.That(text, Does.Contain("error: pack.json: a file of 0 bytes"));

        // own links work, and what they bring from outside the folder is said
        (code, text) = Of(a =>
        {
            foreach (string n in (string[])["x", "shared/y"]) { Directory.CreateDirectory(Path.Combine(a.Dir, "shared")); File.WriteAllText(Path.Combine(a.Dir, n + ".xml"), $"<ms2 a=\"{n}\"/>"); }
            Link(a, "Xml/server/x.xml", Path.Combine(a.Dir, "x.xml"));
            Link(a, "Xml/server/shared", "../../../shared");
            Link(a, "Xml/server/inside.xml", "own.xml");
        }, "build");
        Assert.That(code, Is.Zero, text);
        Assert.That(text, Does.Contain("warning: Xml/server/x.xml: it lies outside this folder, at ").And.Contains("warning: Xml/server/shared/y.xml: it lies outside").And.Contains("2 warnings"));
    }

    /// <summary>A game folder that was not copied whole, or is a stranger's: the command says what is wrong with it.</summary>
    [Test]
    public void A_damaged_game_folder_is_said()
    {
        using var whole = MergeGame();
        using var a = new Author();
        a.Rows("{`file`:`string/*/itemname.xml`,`set`:`key[@id='2'][not(@feature)]`,`to`:{`name`:`Helm`}}");
        void Says(SmallPack game, string what)
        {
            foreach (string[] args in (string[][])[["check", a.Folder, "--data", game.Dir], ["build", a.Folder, "--data", game.Dir, "--out", a.Built], ["merge", a.Folder, "--data", game.Dir, "--out", a.Built],
                ["show", "table/a.xml", "--data", game.Dir], ["compare", whole.Dir, game.Dir, "--out", a.Built]])
            {
                var (code, text) = Run(args);
                Assert.That(code, Is.EqualTo(1), $"{args[0]}: {text}");
                Assert.That(text, Does.Contain("error: ").And.Contains(what), args[0]);
                Assert.That(Directory.Exists(a.Built), Is.False, args[0]);
            }
        }
        using (var g = MergeGame()) { File.WriteAllBytes(g.Body, new byte[9]); Says(g, "a damaged or incomplete game data file"); }
        byte[] list = File.ReadAllBytes(whole.List);
        foreach (int keep in (int[])[list.Length - 9, 70])
            using (var g = MergeGame()) { File.WriteAllBytes(g.List, list[..keep]); Says(g, "Xml.m2h: the archive's list does not read"); }
        for (int at = 4; at < 64; at += 4)
            using (var g = MergeGame()) { byte[] b = [.. list]; b.AsSpan(at, 4).Fill(0xff); File.WriteAllBytes(g.List, b); Assert.That(Run("show", "table/a.xml", "--data", g.Dir).Code, Is.InRange(0, 1), $"byte {at}"); }
        if (!OperatingSystem.IsWindows())
            using (var g = MergeGame()) { foreach (string n in (string[])["a", "b"]) Directory.CreateSymbolicLink(Path.Combine(g.Dir, "Resource", n), "."); Says(g, "a link that leads in a circle"); }
    }

    [Test, Platform(Exclude = "Win", Reason = "no such names there")]
    public void A_name_does_not_steer_the_terminal()
    {
        using var game = Game();
        using var a = new Author();
        a.Put("\u001b[2Jx.txt", "x");
        string text = Run("check", a.Folder, "--data", game.Dir).Text;
        Assert.That(text, Does.Contain("?[2Jx.txt: it is left out"));
        Assert.That(text.Contains('\u001b'), Is.False);
    }

    /// <summary>On the game's own data: an icon of the game under a new name is found among all its archives, and an own one is not.</summary>
    [Test, GameData]
    public void A_copy_from_the_game_is_found()
    {
        string data = DataSets.Dir();
        using var packs = new PackSet(data);
        string png = packs.List("Resource/Image").First(e => e.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && packs.SizeOf("Resource/Image", e) > 3000);
        using var a = new Author();
        a.Put("pack.json", "{`id`:`mine`,`name`:`Mine`,`revision`:3,`base`:{`region`:`" + (Ms2.Ui.LobbyFeatures.LocaleOf(packs) == "KR" ? "KMS`,`version`:2525" : "GMS2`,`version`:12") + "},`needed`:true}")
            .Put("Resource/Image/server/a.png", packs.Read("Resource/Image", png)).Put("Resource/Image/server/b.png", PackFolder.Png(31, 17));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var (code, text) = Run("check", a.Folder, "--data", data);
        TestContext.Out.WriteLine($"{watch.ElapsedMilliseconds} ms\n{text}");
        Assert.That(code, Is.EqualTo(1));
        Assert.That(text, Does.Contain("error: Resource/Image/server/a.png: it is the game's own Resource/Image/"));
        Assert.That(text, Does.Contain("1 error, 0 warnings"));
    }
}
