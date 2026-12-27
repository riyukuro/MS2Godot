using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The order in which the client's Data folder is looked for, with folders made here that only look like a client's.</summary>
[TestFixture]
public class DataFolderLookupTests
{
    string root, game, saved;

    [SetUp]
    public void SetUp()
    {
        root = Path.Combine(TestContext.CurrentContext.WorkDirectory, "beside-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(game = Path.Combine(root, "game"));
        saved = Client(Path.Combine(root, "client", "Data"));
    }

    [TearDown]
    public void TearDown() { try { Directory.Delete(root, true); } catch (IOException) { } }

    static string Client(string dir)
    {
        Directory.CreateDirectory(Path.Combine(dir, "Resource", "Model"));
        File.WriteAllBytes(Path.Combine(dir, "Xml.m2d"), new byte[] { 1 });
        File.WriteAllBytes(Path.Combine(dir, "Resource", "Model", "a.m2d"), new byte[] { 1 });
        return dir;
    }

    string Gone => Path.Combine(root, "gone", "Data");

    [Test]
    public void TheEnvironmentThenLocalCfgThenTheSavedFolderComeBeforeTheOneBesideTheGame()
    {
        Client(Path.Combine(game, "Data"));
        Assert.Multiple(() =>
        {
            // the two of a run or a source checkout are taken as they are, so a wrong one is told and not passed over
            Assert.That(DataFolderLookup.Resolve(Gone, "/l", saved, game), Is.EqualTo((Gone, DataFolderSource.Environment)));
            Assert.That(DataFolderLookup.Resolve(null, "/l", saved, game), Is.EqualTo(("/l", DataFolderSource.LocalCfg)));
            Assert.That(DataFolderLookup.Resolve("", "", saved, game), Is.EqualTo((saved, DataFolderSource.Saved)));
        });
    }

    [Test]
    public void AServersOwnFolderComesBeforeEveryOtherAndTheOthersKeepTheirOrder()
    {
        string own = Client(Path.Combine(root, "server", "Data")), beside = Client(Path.Combine(game, "Data"));
        Assert.Multiple(() =>
        {
            Assert.That(DataFolderLookup.ForRun(own, () => DataFolderLookup.Resolve(null, null, null, game).Path), Is.EqualTo(own));
            Assert.That(DataFolderLookup.ForRun(own, () => DataFolderLookup.Resolve(Gone, "/l", saved, game).Path), Is.EqualTo(own));
            // a server without files of its own
            Assert.That(DataFolderLookup.ForRun(null, () => DataFolderLookup.Resolve(null, null, null, game).Path), Is.EqualTo(beside));
        });
    }

    [Test]
    public void WithNoSavedFolderOrOneThatIsGoneTheFolderBesideTheGameIsTaken()
    {
        string beside = Client(Path.Combine(game, "Data"));
        Assert.Multiple(() =>
        {
            Assert.That(DataFolderLookup.Resolve(null, null, null, game), Is.EqualTo((beside, DataFolderSource.Beside)));
            Assert.That(DataFolderLookup.Resolve(null, null, Gone, game), Is.EqualTo((beside, DataFolderSource.Beside)));
        });
    }

    [Test]
    public void AFolderBesideTheGameThatIsNoClientsIsNotTaken()
    {
        Directory.CreateDirectory(Path.Combine(game, "Data"));
        Assert.Multiple(() =>
        {
            Assert.That(DataFolderLookup.Resolve(null, null, null, game), Is.EqualTo(((string)null, DataFolderSource.None)));
            // the saved one is given back all the same: the start page says what is wrong with it
            Assert.That(DataFolderLookup.Resolve(null, null, Gone, game), Is.EqualTo((Gone, DataFolderSource.Saved)));
        });
    }

    [Test]
    public void WithoutAnExecutablesFolderNothingIsLookedForBesideIt()
    {
        // the editor and phones have none; a relative one would be looked for in the folder the game was started from
        Assert.Multiple(() =>
        {
            Assert.That(DataFolderLookup.Resolve(null, null, null, null).Source, Is.EqualTo(DataFolderSource.None));
            Assert.That(DataFolderLookup.Beside("."), Is.Null);
        });
    }

    [TestCase("data")]
    [TestCase("DATA")]
    public void TheCaseOfTheFoldersNameDoesNotMatter(string name)
    {
        Client(Path.Combine(game, name));
        var (path, source) = DataFolderLookup.Resolve(null, null, null, game);
        Assert.That(source, Is.EqualTo(DataFolderSource.Beside));
        Assert.That(File.Exists(Path.Combine(path, "Xml.m2d")), Is.True);
    }

    [Test]
    public void AGameMovedWithItsDataFolderFindsItAgain()
    {
        Client(Path.Combine(game, "Data"));
        string moved = Path.Combine(root, "moved");
        Directory.Move(game, moved);
        Assert.That(DataFolderLookup.Resolve(null, null, null, moved), Is.EqualTo((Path.Combine(moved, "Data"), DataFolderSource.Beside)));
    }

    [Test]
    public void TheFoundFolderIsNotSavedAndAnotherChoiceIs()
    {
        string beside = Path.Combine(game, "Data");
        Assert.Multiple(() =>
        {
            Assert.That(DataFolderLookup.ToSave(beside, beside, DataFolderSource.Beside), Is.Null);
            Assert.That(DataFolderLookup.ToSave(beside + Path.DirectorySeparatorChar, beside, DataFolderSource.Beside), Is.Null);
            Assert.That(DataFolderLookup.ToSave(saved, beside, DataFolderSource.Beside), Is.EqualTo(saved));
            Assert.That(DataFolderLookup.ToSave(saved, saved, DataFolderSource.Saved), Is.EqualTo(saved));
        });
    }
}
