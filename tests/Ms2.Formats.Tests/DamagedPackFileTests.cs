using System.Text;
using System.Text.Json.Nodes;
using System.Xml;
using Ms2.Formats.Pack;
using Ms2.Formats.Pixels;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>A server's pack with damage in its list, its row changes and its files: it is refused with one kind of exception, or what it says
/// is used and the game's readers read it.</summary>
[DataFixture]
public class DamagedPackFileTests
{
    static readonly ParallelOptions Eight = new() { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount) };

    /// <summary>JSON values that are not what any place of a pack holds.</summary>
    static readonly string[] Odd = ["null", "true", "-1", "0", "1e999", "0.5", "99999999999999999999", "2147483648", "\"\"", "\"*\"", "\"../a\"", "\"\\u0000\"", "\"\\ud800\"",
        "\"\\u00ad\"", "[]", "{}", "[[]]", "[null]", "{\"\":0}", "\"" + new string('a', 5000) + "\""];

    /// <summary>The text with one value after the other replaced by each odd one, and copies with changed bytes.</summary>
    static IEnumerable<(string What, byte[] Bytes)> Copies(string json, int seeds)
    {
        const string mark = "@@@";
        int places = 0;
        while (true)
        {
            var root = JsonNode.Parse(json)!;
            if (Nth(root, places++) is not { } node) break;
            string path = node.GetPath();
            if (node.Parent is JsonObject o) o[node.GetPropertyName()] = mark;
            else node.Parent!.AsArray()[node.GetElementIndex()] = mark;
            string text = root.ToJsonString();
            foreach (string odd in Odd) yield return ($"{path} = {(odd.Length > 40 ? "a long text" : odd)}", Encoding.UTF8.GetBytes(text.Replace($"\"{mark}\"", odd)));
        }
        byte[] whole = Encoding.UTF8.GetBytes(json);
        for (int seed = 0; seed < seeds; seed++) yield return ($"seed {seed}", Damaged.Copy(whole, seed));
    }

    /// <summary>The nth node below <paramref name="root"/>, null behind the last.</summary>
    static JsonNode Nth(JsonNode root, int n)
    {
        IEnumerable<JsonNode> Below(JsonNode of) => (of switch
        {
            JsonObject o => o.Select(m => m.Value),
            JsonArray a => a,
            _ => [],
        }).Where(v => v != null).SelectMany(v => Below(v).Prepend(v));
        return Below(root).ElementAtOrDefault(n);
    }

    const string Table = "<ms2><item id=\"1\" name=\"Cap\"><slot name=\"HR\"/></item><item id=\"2\" name=\"Coat\"/></ms2>";

    static readonly string Rows = """
        {"changes":[
        {"file":"table/a.xml","set":"item[@id='1'][@name]","to":{"name":"Hat","level":"3","gone":null}},
        {"file":"table/*/a.xml","set":"item","all":true,"to":{"name":"Hat"}},
        {"file":"table/a.xml","add":"<item id='3' name='Shoe'><slot name='SH'/></item>","key":["id"],"before":"item[@id='2']"},
        {"file":"table/a.xml","add":"<slot name='ER'/>","in":"item[@id='1']","after":"item[@id='1']/slot[1]","key":[]},
        {"file":"table/a.xml","remove":"item[@id='2'][not(@feature)]"}]}
        """;

    [Test]
    public void A_damaged_list_is_refused_or_read()
    {
        using var game = new SmallPack(("table/a.xml", Table)).Write("Resource/Image", ("a.png", PackFolder.Png()));
        using var folder = new PackFolder();
        folder.Rows(Rows[(Rows.IndexOf('[') + 1)..Rows.LastIndexOf(']')]).Add("Resource/Image", "server/a.png", PackFolder.Png()).Add("Xml", "table/b.xml", Table)
            .Loose("Sound/server.fsb", [.. "FSB5"u8, .. new byte[60]]);
        folder.List["requires"] = new JsonArray();
        folder.List["assets"] = new JsonArray(new JsonObject { ["id"] = "00000000-0000-0000-0000-000000000001", ["archive"] = "Resource/Model/Map", ["entry"] = "server/a.nif" });
        using (var whole = game.Open(folder.Open())) Assert.That(Encoding.UTF8.GetString(whole.Read("Xml", "table/a.xml")), Does.Contain("Shoe"));
        string list = Path.Combine(folder.Dir, ServerPack.ListName);
        int read = 0, refused = 0;
        var bad = new List<string>();
        foreach (var (what, bytes) in Copies(File.ReadAllText(list), 1500))
        {
            File.WriteAllBytes(list, bytes);
            try
            {
                var pack = ServerPack.Open(folder.Dir, _ => { });
                using var set = game.Open(pack);
                foreach (var f in pack.Files) if (f.Archive is "Xml" or "Resource/Image") set.Read(f.Archive, f.Name);
                set.Read("Xml", "table/a.xml");
                read++;
            }
            catch (ServerPackException) { refused++; }
            catch (Exception e) { bad.Add($"{what}: {e.GetType().Name}: {e.Message}"); }
        }
        TestContext.Out.WriteLine($"{read} read, {refused} refused");
        Assert.That(bad, Is.Empty);
        Assert.That(refused, Is.GreaterThan(500));
        Assert.That(read, Is.GreaterThan(5));
    }

    [Test]
    public void Damaged_row_changes_are_refused_or_used()
    {
        byte[] table = Encoding.UTF8.GetBytes(Table);
        int used = 0, refused = 0;
        var bad = new List<string>();
        foreach (var (what, bytes) in Copies(Rows, 6000))
            try
            {
                var all = new List<RowChange>();
                RowChange.Parse("rows", bytes, all, _ => { });
                byte[] made = RowTable.Apply(table, all, (_, _) => { }, out _);
                if (made != null) using (var x = ServerPackRules.Reader(made)) while (x.Read()) { }
                used++;
            }
            catch (ServerPackException) { refused++; }
            catch (Exception e) { bad.Add($"{what}: {e.GetType().Name}: {e.Message}"); }
        TestContext.Out.WriteLine($"{used} used, {refused} refused");
        Assert.That(bad, Is.Empty);
        Assert.That(refused, Is.GreaterThan(1000));
        Assert.That(used, Is.GreaterThan(300));
    }

    static List<(string Archive, string Name)> Files(string dir, PackSet packs, params string[] endings) =>
        PackIndex.Archives(dir).SelectMany(a => packs.List(a).Where(n => endings.Any(e => n.EndsWith(e, StringComparison.OrdinalIgnoreCase))).Select(n => (a, n))).ToList();

    /// <summary>Copies of files of the game through the pack's check; what passes is read as the game reads it.</summary>
    static void Try(string ending, int files, int seeds, Action<string, byte[]> read, bool passes = true)
    {
        string dir = DataSets.Dir();
        using var packs = new PackSet(dir);
        var all = Files(dir, packs, ending);
        Assert.That(all, Is.Not.Empty);
        int every = Math.Max(1, all.Count / files), passed = 0, refused = 0;
        var bad = new List<string>();
        Parallel.ForEach(all.Where((_, i) => i % every == every / 2), Eight, f =>
        {
            byte[] whole = packs.Read(f.Archive, f.Name);
            if (whole.Length > 4 << 20) return;
            for (int seed = 0; seed < seeds; seed++)
            {
                byte[] b = Damaged.Copy(whole, seed);
                long before = GC.GetAllocatedBytesForCurrentThread(); // alloc-window: one read against a limit of megabytes
                try
                {
                    ServerPackRules.CheckContent(f.Name, b);
                    Interlocked.Increment(ref passed);
                    read(f.Name, b);
                }
                catch (ServerPackException) { Interlocked.Increment(ref refused); }
                catch (Exception e) { lock (bad) bad.Add($"{f.Archive} {f.Name} {seed}: {e.GetType().Name}: {e.Message}"); }
                long made = GC.GetAllocatedBytesForCurrentThread() - before; // alloc-window: one read against a limit of megabytes
                if (made > 40L * (whole.Length + (1 << 20))) lock (bad) bad.Add($"{f.Name} {seed}: {made} bytes made of {whole.Length}");
            }
        });
        TestContext.Out.WriteLine($"{ending}: {passed} passed, {refused} refused");
        Assert.That(bad, Is.Empty);
        Assert.That(refused, Is.GreaterThan(0));
        if (passes) Assert.That(passed, Is.GreaterThan(0));
    }

    static void ReadXml(string name, byte[] b)
    {
        using var x = XmlReader.Create(new MemoryStream(b));
        while (x.Read()) while (x.MoveToNextAttribute()) { }
    }

    [Test, GameData]
    public void A_damaged_table_is_refused_or_read() => Try(".xml", 400, 12, ReadXml);

    [Test, GameData]
    public void A_damaged_map_is_refused_or_read() => Try(".xblock", 120, 12, (name, b) =>
    {
        ReadXml(name, b);
        // numbers out of the file are the map's own matter: a value that is none is the reader's ordinary refusal
        try { XBlock.Parse(b); }
        catch (Exception e) when (TableXml.Unreadable(e)) { }
    });

    [Test, GameData]
    public void A_damaged_dds_picture_is_refused_or_read() => Try(".dds", 300, 12, (_, b) =>
    {
        DdsPixels.ToRgba(b, out int _, out int _);
        DdsPixels.ForGodotReader(b);
    });

    [Test, GameData]
    public void A_damaged_png_picture_is_refused_or_named_whole() => Try(".png", 300, 40, (_, _) => { });

    [Test, GameData]
    public void A_damaged_texture_list_is_refused_or_read() => Try(".ifl", 200, 40, (_, _) => { }, false);

    /// <summary>The limits of the check hold no file of the game back that a pack may have.</summary>
    [Test, GameData, Explicit("every picture and table: about a minute")]
    public void Every_picture_and_table_of_the_game_passes()
    {
        string dir = DataSets.Dir();
        using var packs = new PackSet(dir);
        var refused = new List<string>();
        int count = 0;
        Parallel.ForEach(Files(dir, packs, ".png", ".dds", ".ifl", ".xblock", ".flat", ".xml"), Eight, f =>
        {
            Interlocked.Increment(ref count);
            try { ServerPackRules.CheckContent(f.Name, packs.Read(f.Archive, f.Name), null, f.Archive + "/" + f.Name); }
            catch (ServerPackException e) { lock (refused) refused.Add($"{f.Archive}: {e.Message}"); }
        });
        TestContext.Out.WriteLine($"{count} files, {refused.Count} refused");
        foreach (var g in refused.GroupBy(r => r[(r.LastIndexOf(": ", StringComparison.Ordinal) + 2)..]).OrderByDescending(g => g.Count()).Take(40))
            TestContext.Out.WriteLine($"{g.Count()}: {g.Key}: {g.First()}");
        Assert.That(refused.Where(r => r.Contains(".xblock: ") || r.Contains(".flat: ")), Is.Empty);
        Assert.That(refused, Has.Count.LessThan(200)); // files with a web address, in another encoding or broken in the game itself
    }
}
