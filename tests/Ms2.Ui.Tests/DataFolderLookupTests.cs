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
    [Platform(Exclude = "Win")]
    public void AFolderThatCannotBeReadCountsAsOneThatIsNotThere()
    {
        string beside = Client(Path.Combine(game, "Data"));
        string models = Path.Combine(beside, "Resource", "Model");
        var all = File.GetUnixFileMode(saved);
        try
        {
            File.SetUnixFileMode(saved, UnixFileMode.None);
            if (Readable(saved)) Assert.Ignore("this user reads every folder");
            Assert.That(DataFolderLookup.Resolve(null, null, saved, game), Is.EqualTo((beside, DataFolderSource.Beside)));
            File.SetUnixFileMode(models, UnixFileMode.None);
            Assert.That(DataFolderLookup.Beside(game), Is.Null, "its models");
            File.SetUnixFileMode(models, all);
            File.SetUnixFileMode(beside, UnixFileMode.None);
            Assert.That(DataFolderLookup.Beside(game), Is.Null);
            Assert.That(DataFolderLookup.Resolve(null, null, saved, game), Is.EqualTo((saved, DataFolderSource.Saved)), "the start page says what is wrong");
        }
        finally { File.SetUnixFileMode(saved, all); File.SetUnixFileMode(beside, all); File.SetUnixFileMode(models, all); }
    }

    static bool Readable(string dir)
    {
        try { return Directory.GetFileSystemEntries(dir).Length > 0; }
        catch (UnauthorizedAccessException) { return false; }
    }

    [Test]
    public void TheFolderBesideTheGameCanBeALinkAndItsPathCanHaveSpacesAndOtherLetters()
    {
        if (OperatingSystem.IsWindows()) Assert.Ignore("a link needs a right there");
        string far = Client(Path.Combine(root, "J\u00e4ger \u4e2d \u00e9", "Data")), odd = Path.Combine(root, "my game \u00fc");
        Directory.CreateDirectory(odd);
        Directory.CreateSymbolicLink(Path.Combine(odd, "Data"), far);
        Assert.That(DataFolderLookup.Resolve(null, null, null, odd), Is.EqualTo((Path.Combine(odd, "Data"), DataFolderSource.Beside)));
        Directory.Move(far, far + "2");
        Assert.That(DataFolderLookup.Resolve(null, null, null, odd).Source, Is.EqualTo(DataFolderSource.None), "a link to nothing");
    }

    [Test]
    public void WithoutAnExecutablesFolderNothingIsLookedForBesideIt()
    {
        // the editor and phones have none; a relative one would be looked for in the folder the game was started from
        Client(Path.Combine(game, "Data"));
        string relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), game);
        Assert.That(Directory.Exists(Path.Combine(relative, "Data")), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(DataFolderLookup.Resolve(null, null, null, null).Source, Is.EqualTo(DataFolderSource.None));
            Assert.That(DataFolderLookup.Beside(""), Is.Null);
            Assert.That(DataFolderLookup.Beside(relative), Is.Null);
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
    public void TheFolderBesideTheGameIsAskedForOnceAtTheFirstStartAndOnceForEachChosenFolderThatIsGone()
    {
        const DataFolderSource beside = DataFolderSource.Beside;
        string first = DataFolderLookup.Accepted(null), gone = DataFolderLookup.Accepted(Gone);
        Assert.Multiple(() =>
        {
            Assert.That(DataFolderLookup.Ask(beside, null, null), Is.True, "first start");
            Assert.That(DataFolderLookup.Ask(beside, null, first), Is.False, "agreed to");
            Assert.That(DataFolderLookup.Ask(beside, Gone, null), Is.True, "a player of before, the drive is not plugged in");
            Assert.That(DataFolderLookup.Ask(beside, Gone, first), Is.True, "chosen after the first start, gone now");
            Assert.That(DataFolderLookup.Ask(beside, Gone, gone), Is.False, "agreed to for this one");
            Assert.That(DataFolderLookup.Ask(beside, saved, gone), Is.True, "another one that is gone");
            Assert.That(DataFolderLookup.Ask(DataFolderSource.Saved, saved, null), Is.False, "the chosen folder is used");
            Assert.That(DataFolderLookup.Ask(DataFolderSource.Environment, null, null), Is.False);
        });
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
