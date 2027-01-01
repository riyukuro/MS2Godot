using Ms2.Formats.Pack;
using Ms2.Formats.Tests;
using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[TestFixture]
public class ServerDataStartTests
{
    [TestCase(null, "--nav", "x")]
    [TestCase("/packs/one", "--", "--server-data=/packs/one", "--nav")]
    [TestCase("/packs/two", "--server-data=/packs/one", "--server-data=/packs/two")]
    [TestCase(null, "--server-data=")]
    [TestCase(null, "--server-data", "/packs/one")]
    public void The_argument_names_the_folder(string folder, params string[] args) => Assert.That(ServerDataStart.FolderOf(args), Is.EqualTo(folder));

    [TestCase(true, "--server-data=/packs/one", "--server-blocks-anywhere")]
    [TestCase(false, "--server-data=/packs/one")]
    [TestCase(false, "--server-blocks-anywhere")]
    [TestCase(false, "--server-data=", "--server-blocks-anywhere")]
    public void Blocks_at_every_server_are_for_a_pack_laid_by_hand(bool anywhere, params string[] args) => Assert.That(ServerDataStart.BlocksAnywhere(args), Is.EqualTo(anywhere));

    [Test]
    public void A_pack_that_cannot_be_used_is_told_and_the_run_goes_on_without_it()
    {
        using var game = new SmallPack(("table/a.xml", "<ms2/>"));
        using var pack = new PackFolder();
        Assert.Multiple(() =>
        {
            Assert.That(ServerDataStart.Lay(pack.Dir, null, null), Does.Contain("no game files"));
            Assert.That(ServerDataStart.Lay(Path.Combine(pack.Dir, "none"), game.Dir, null), Is.Not.Null.And.Not.Empty);
            File.WriteAllText(Path.Combine(pack.Dir, ServerPack.ListName), "{");
            Assert.That(ServerDataStart.Lay(pack.Dir, game.Dir, null), Is.Not.Null.And.Not.Empty);
            Assert.That(PackSet.PackOver(Path.Combine(game.Dir, "Sound")), Is.Null);
        });
    }

    [Test]
    public void The_next_start_keeps_the_pack() =>
        Assert.That(ServerStart.Arguments(["--", ServerDataStart.Argument + "/packs/one"], "w"), Does.Contain(ServerDataStart.Argument + "/packs/one"));

    [Test]
    public void A_kept_pack_that_is_not_whole_leaves_the_store_free()
    {
        string root = Path.Combine(Path.GetTempPath(), "ms2-start-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var game = new SmallPack(("table/a.xml", "<ms2/>"));
            var store = new ServerPackStore(root);
            Assert.That(ServerDataStart.LayKept(store, new string('a', 64), game.Dir, null, null, out var held), Is.Not.Null.And.Not.Empty);
            Assert.That(held, Is.Null);
            Assert.That(store.Clean(() => new HashSet<string>()), Is.True, "nobody holds it");
            Assert.That(ServerDataStart.LayKept(store, "../x", game.Dir, null, null, out _), Is.Not.Null.And.Not.Empty);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Test]
    public void Why_a_kept_pack_is_not_laid_names_none_of_its_files_and_no_folder()
    {
        string root = Path.Combine(Path.GetTempPath(), "ms2-start-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var game = new SmallPack(("table/a.xml", "<ms2/>"));
            using var folder = new PackFolder().Add("Xml", "table/inside.xml", "<new/>");
            string hash = folder.Open().Hash;
            var store = new ServerPackStore(root);
            var told = new List<string>();
            told.Add(ServerDataStart.LayKept(store, hash, game.Dir, told.Add, null, out _));
            store.KeepList(File.ReadAllBytes(Path.Combine(folder.Dir, ServerPack.ListName)));
            told.Add(ServerDataStart.LayKept(store, hash, game.Dir, told.Add, null, out _));
            Assert.That(told, Has.Count.EqualTo(2).And.All.Not.Empty);
            Assert.That(told, Has.None.Contains(root).And.None.Contains("inside"));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [TestCase(0, "0 KB")]
    [TestCase(1, "1 KB")]
    [TestCase(1 << 20, "1 MB")]
    [TestCase((1 << 20) + 1, "2 MB")]
    [TestCase(1L << 30, "1.0 GB")]
    public void A_size_reads_short(long bytes, string text) => Assert.That(ByteText.Of(bytes), Is.EqualTo(text));
}
