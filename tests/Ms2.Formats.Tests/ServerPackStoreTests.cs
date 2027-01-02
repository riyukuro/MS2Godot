using System.Text;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The packs a client keeps (docs/server-data.md, "Checking" and "Removing").</summary>
public class ServerPackStoreTests
{
    string root;
    ServerPackStore store;

    [SetUp] public void Make() => store = new(root = Path.Combine(Path.GetTempPath(), "ms2-store-" + Guid.NewGuid().ToString("N")));
    [TearDown] public void Remove() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    /// <summary>Puts a pack into the store as the download does; its hash.</summary>
    string Keep(PackFolder folder)
    {
        folder.Open();
        store.KeepList(File.ReadAllBytes(Path.Combine(folder.Dir, ServerPack.ListName)));
        var list = ServerPack.OfList(File.ReadAllBytes(Path.Combine(folder.Dir, ServerPack.ListName)));
        foreach (var (hash, _) in store.Missing(list))
        {
            string part = store.PartOf(hash);
            File.Copy(folder.FileOf(hash), part);
            store.Keep(part, hash);
        }
        Assert.That(store.Missing(list), Is.Empty);
        return list.Hash;
    }

    string FileOf(string text) => Path.Combine(root, "files", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant());

    [Test]
    public void A_kept_pack_is_checked_once_and_read_as_from_its_folder()
    {
        using var game = new SmallPack(("table/a.xml", "<ms2><item id=\"1\" name=\"Cap\"/></ms2>"), ("table/b.xml", "<b/>"));
        using var folder = new PackFolder().Add("Xml", "table/b.xml", "<new/>").Add("Xml", "table/c.xml", "<new/>");
        folder.Rows("{`file`:`table/a.xml`,`set`:`item[@id='1']`,`to`:{`name`:`Hat`}}");
        string hash = Keep(folder);
        Assert.That(store.ListOnly(hash).Size, Is.EqualTo(folder.List["files"].AsArray().Skip(1).Sum(f => (int)f["size"])), "a file that is named twice counts once");
        Assert.That(store.WasChecked(hash), Is.False);
        for (int start = 1; start <= 2; start++)
        {
            long passed = 0;
            var pack = store.Open(hash, passed: size => Interlocked.Add(ref passed, size));
            Assert.That(passed, Is.EqualTo(start == 1 ? pack.Files.Sum(f => f.Size) : 0), $"start {start}: the check goes over all files once");
            Assert.That(store.WasChecked(hash), Is.True);
            using var set = game.Open(pack);
            Assert.That(Encoding.UTF8.GetString(set.Read("Xml", "table/a.xml")), Does.Contain("Hat"));
            Assert.That(Encoding.UTF8.GetString(set.Read("Xml", "table/c.xml")), Is.EqualTo("<new/>"));
        }
    }

    [Test]
    public void A_pack_checked_by_older_rules_is_checked_again()
    {
        using var folder = new PackFolder().Add("Xml", "table/b.xml", "<new/>");
        string hash = Keep(folder);
        store.Open(hash);
        string mark = Directory.GetFiles(root, "*.ok", SearchOption.AllDirectories).Single();
        File.WriteAllText(mark, "1");
        Assert.That(store.WasChecked(hash), Is.False);
        long passed = 0;
        store.Open(hash, passed: size => Interlocked.Add(ref passed, size));
        Assert.That(passed, Is.GreaterThan(0));
        Assert.That(store.WasChecked(hash), Is.True);
    }

    /// <summary>The log of a player says that a server's pack does not fit, not what is in it.</summary>
    [Test]
    public void What_does_not_fit_of_a_kept_pack_is_one_line_without_a_name()
    {
        using var game = new SmallPack(("table/a.xml", "<ms2><item id=\"1\"/></ms2>"));
        using var folder = new PackFolder().Add("Xml", "table/a.xml", "<mine/>");
        folder.Rows("{`file`:`table/a.xml`,`set`:`item[@id='2']`,`to`:{`name`:`Hat`}}", "{`file`:`table/none.xml`,`set`:`item[@id='2']`,`to`:{`name`:`Hat`}}");
        string hash = Keep(folder);
        for (int start = 1; start <= 2; start++)
        {
            var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
            using var set = game.Open(store.Open(hash, log.Enqueue));
            set.Read("Xml", "table/a.xml");
            set.PackFailed("the tables can not be read", "item 2 of table/a.xml");
            Assert.That(log, Has.Count.EqualTo(2), $"start {start}");
            Assert.That(log, Has.None.Contains("table/").And.None.Contains("item").And.None.Contains("Hat"));
            Assert.That(log, Has.Some.Contains("\"Test\""));
        }
    }

    /// <summary>Two clients that load the same pack: the file of the other one may be open when this one's comes.</summary>
    [Test]
    public void A_file_another_client_has_put_there_is_as_good()
    {
        if (OperatingSystem.IsWindows()) Assert.Ignore("the folder's rights are set the Unix way");
        using var folder = new PackFolder().Add("Xml", "table/b.xml", "<new/>");
        string hash = Keep(folder), there = FileOf("<new/>"), files = Path.Combine(root, "files"), part = Path.Combine(root, "x.part");
        var before = File.GetUnixFileMode(files);
        try
        {
            File.WriteAllText(part, "<new/>");
            File.SetUnixFileMode(files, UnixFileMode.UserRead | UnixFileMode.UserExecute);      // no file can be replaced in there
            Assert.DoesNotThrow(() => store.Keep(part, Path.GetFileName(there)));
            File.WriteAllText(there, "<other/>");
            Assert.Throws(Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>(), () => store.Keep(part, Path.GetFileName(there)));
        }
        finally { File.SetUnixFileMode(files, before); }
        Assert.That(store.HasList(hash), Is.True);
    }

    [Test]
    public void A_stopped_check_is_done_again()
    {
        using var folder = new PackFolder();
        for (int i = 0; i < 200; i++) folder.Add("Xml", $"table/{i}.xml", $"<table n=\"{i}\"/>");
        string hash = Keep(folder);
        using var stop = new CancellationTokenSource();
        int passed = 0;
        Assert.Catch<OperationCanceledException>(() => store.Open(hash, passed: _ => { if (Interlocked.Increment(ref passed) == 5) stop.Cancel(); }, stop: stop.Token));
        Assert.That(passed, Is.InRange(5, 199));
        Assert.That(store.WasChecked(hash), Is.False);
        store.Open(hash);
        Assert.That((store.WasChecked(hash), store.Missing(store.ListOnly(hash)).Count), Is.EqualTo((true, 0)));
    }

    [Test]
    public void A_missing_or_shorter_file_is_found_at_the_start()
    {
        using var folder = new PackFolder().Add("Xml", "table/b.xml", "<new/>");
        string hash = Keep(folder);
        store.Open(hash);
        File.WriteAllText(FileOf("<new/>"), "<ne/>");
        Assert.Throws<ServerPackException>(() => store.Open(hash));
        Assert.That(store.Missing(store.ListOnly(hash)), Has.Count.EqualTo(1));
        File.Delete(FileOf("<new/>"));
        Assert.Throws<ServerPackException>(() => store.Open(hash));
    }

    [Test]
    public void A_damaged_file_is_found_when_it_is_read_and_fetched_again()
    {
        using var game = new SmallPack(("table/b.xml", "<b/>"));
        using var folder = new PackFolder().Add("Xml", "table/c.xml", "<new/>");
        string hash = Keep(folder);
        store.Open(hash);
        File.WriteAllText(FileOf("<new/>"), "<wen/>");
        using var set = game.Open(store.Open(hash));
        Assert.Throws<InvalidDataException>(() => set.Read("Xml", "table/c.xml"));
        Assert.That(store.WasChecked(hash), Is.False);
        Assert.That(store.Missing(store.ListOnly(hash)), Has.Count.EqualTo(1));
    }

    /// <summary>What is kept by an entry's stamp (converted textures) was made from the game's own bytes.</summary>
    [Test]
    public void An_entry_the_pack_changes_has_no_stamp()
    {
        using var game = new SmallPack(("table/a.xml", "<ms2><item id=\"1\" name=\"Cap\"/></ms2>"), ("table/b.xml", "<ms2><item id=\"2\" name=\"Cup\"/></ms2>"));
        using var folder = new PackFolder().Rows("{`file`:`table/a.xml`,`set`:`item[@id='1']`,`to`:{`name`:`Hat`}}");
        using var plain = game.Open();
        using var set = game.Open(folder.Open());
        Assert.That(plain.StampOf("Xml", "table/a.xml"), Is.Not.Null);
        Assert.That(set.StampOf("Xml", "table/a.xml"), Is.Null);
        Assert.That(set.StampOf("Xml", "table/b.xml"), Is.EqualTo(plain.StampOf("Xml", "table/b.xml")));
    }

    [Test]
    public void A_damaged_list_is_no_list()
    {
        using var folder = new PackFolder().Add("Xml", "table/b.xml", "<new/>");
        string hash = Keep(folder), list = Path.Combine(root, "lists", hash + ".json");
        store.Open(hash);
        File.WriteAllText(list, File.ReadAllText(list).Replace("Test", "Tset"));
        Assert.That(store.ListOnly(hash), Is.Null);
        Assert.Throws<ServerPackException>(() => store.Open(hash));
        Assert.That(File.Exists(list), Is.False);
        Assert.That(store.WasChecked(hash), Is.False);
    }

    [Test]
    public void One_file_with_two_sizes_is_no_list()
    {
        using var folder = new PackFolder().Add("Xml", "table/b.xml", "<new/>").Add("Xml", "table/c.xml", "<new/>");
        folder.List["files"][1]["size"] = 7;
        Assert.Throws<ServerPackException>(() => folder.Open());
    }

    [Test]
    public void Cleaning_leaves_what_a_server_names()
    {
        using var one = new PackFolder().Add("Xml", "table/b.xml", "<both/>").Add("Xml", "table/c.xml", "<one/>");
        using var two = new PackFolder().Add("Xml", "table/b.xml", "<both/>").Add("Xml", "table/c.xml", "<two/>");
        string a = Keep(one), b = Keep(two);
        store.Open(a);
        store.Open(b);
        string part = store.PartOf(a);
        File.WriteAllText(part, "half");
        using (store.Use())
        {
            using var other = new ServerPackStore(root).Use();
            Assert.That(other, Is.Not.Null, "two clients use it together");
            Assert.That(store.Clean(() => throw new InvalidOperationException("asked while another client may write a name")), Is.False);
            Assert.That(File.Exists(part), Is.True);
        }
        store.Clean(() => null);
        Assert.That((store.HasList(a), store.HasList(b)), Is.EqualTo((true, true)), "no list to go by");
        Assert.That(store.Clean(() => new HashSet<string> { b }), Is.True);
        Assert.That((store.HasList(a), store.WasChecked(a), store.HasList(b), store.WasChecked(b)), Is.EqualTo((false, false, true, true)));
        Assert.That(Directory.GetFiles(Path.Combine(root, "files")), Is.EquivalentTo(new[] { FileOf("<both/>"), FileOf("<two/>") }));
        store.Open(b);
        store.Clean(() => new HashSet<string>());
        Assert.That(Directory.GetFiles(Path.Combine(root, "files")), Is.Empty);
        Assert.That(Directory.GetFiles(Path.Combine(root, "lists")), Is.Empty);
    }

    [Test]
    public void A_name_that_is_no_hash_leads_nowhere() => Assert.Multiple(() =>
    {
        foreach (string bad in new[] { null, "", "../../x", new string('A', 64), new string('a', 63) + "/" }) Assert.Throws<ArgumentException>(() => store.HasList(bad));
    });
}
