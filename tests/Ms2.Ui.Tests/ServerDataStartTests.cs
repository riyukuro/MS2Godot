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
}
