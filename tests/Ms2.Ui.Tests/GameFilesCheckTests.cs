using System.Buffers.Binary;
using Microsoft.Win32.SafeHandles;
using Ms2.Formats.Tests;
using Ms2.Ui.Launch;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The check of a folder of game files and the copy of them into a phone app's folder, on small files the tests write.</summary>
public class GameFilesCheckTests
{
    string root;

    [SetUp] public void Make() => Directory.CreateDirectory(root = Path.Combine(Path.GetTempPath(), "ms2-files-" + Guid.NewGuid().ToString("N")));
    [TearDown] public void Remove() => Directory.Delete(root, true);

    string In(params string[] names) => Path.Combine([root, .. names]);
    GameFiles Find(string dir) => GameFiles.Find(new DiskTree(dir));
    static string[] Faults(GameFiles f) => f.Faults.Select(x => x.Path + " " + x.Fault).ToArray();

    /// <summary>A Data folder with every needed file, tiny ones with the right lists and lengths, and the films and voices asked for.</summary>
    internal static string Client(string dir, bool films = false, params string[] voices) => Client(dir, "text", films, voices);

    /// <summary><paramref name="version"/>: what makes its archives other ones than another version's.</summary>
    static string Client(string dir, string version, bool films, string[] voices)
    {
        using var small = new SmallPack(("a.xml", "<a/>"), ("b/c.xml", "<c>" + version + "</c>"));
        foreach (var a in GameFiles.Archives.Concat(films ? GameFiles.Films : Array.Empty<string>()))
        {
            string at = Path.Combine(dir, a);
            Directory.CreateDirectory(Path.GetDirectoryName(at));
            File.Copy(small.List, at + ".m2h");
            File.Copy(small.Body, at + ".m2d");
        }
        Directory.CreateDirectory(Path.Combine(dir, "Sound"));
        foreach (var s in GameFiles.Sounds.Concat(voices)) File.WriteAllBytes(Path.Combine(dir, "Sound", s), s.EndsWith(".fev") ? Project() : Bank());
        return dir;
    }

    static byte[] Project() { var b = new byte[100]; "RIFF"u8.CopyTo(b); b[4] = 92; return b; }

    static byte[] Bank()
    {
        var b = new byte[60 + 8 + 8 + 100];
        "FSB5"u8.CopyTo(b);
        foreach (var (at, v) in new[] { (4, 1), (8, 1), (12, 8), (16, 8), (20, 100) }) BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), v);
        return b;
    }

    internal static void Cut(string file, int by) { using var f = File.OpenWrite(file); f.SetLength(f.Length - by); }

    // ---- the check

    [Test]
    public void AWholeFolderIsComplete()
    {
        var f = Find(Client(In("Data")));
        Assert.That(Faults(f), Is.Empty);
        Assert.That(f.Complete);
        Assert.That(f.Place, Is.EqualTo(""));
    }

    [Test]
    public void AMissingFileIsNamed()
    {
        var dir = Client(In("Data"));
        File.Delete(In("Data", "Resource/Model/Npc.m2d"));
        File.Delete(In("Data", "Sound/MS2Sound_Mob.fsb"));
        var f = Find(dir);
        Assert.That(Faults(f), Is.EqualTo(new[] { "Resource/Model/Npc.m2d Missing", "Sound/MS2Sound_Mob.fsb Missing" }));
        Assert.That(f.Complete, Is.False);
    }

    [Test]
    public void AFileCutOffByABrokenCopyIsToldBesideAWholeOne()
    {
        var dir = Client(In("Data"));
        Cut(In("Data", "Resource/Image.m2d"), 1);
        Cut(In("Data", "Sound/MS2Sound_BGM.fsb"), 1);
        Cut(In("Data", "Sound/MS2Sound.fev"), 1);
        Assert.That(Faults(Find(dir)), Is.EqualTo(new[] { "Resource/Image.m2d Short", "Sound/MS2Sound.fev Short", "Sound/MS2Sound_BGM.fsb Short" }));
    }

    [Test]
    public void AFileThatIsSomethingElseIsWrong()
    {
        var dir = Client(In("Data"));
        File.WriteAllBytes(In("Data", "Resource/Gfx.m2h"), new byte[4096]);
        File.WriteAllText(In("Data", "Sound/MS2Sound_UI.fsb"), new string('x', 500));
        Cut(In("Data", "Resource/Model/Map.m2h"), 3);
        Assert.That(Faults(Find(dir)), Is.EqualTo(new[] { "Resource/Gfx.m2h Wrong", "Resource/Model/Map.m2h Wrong", "Sound/MS2Sound_UI.fsb Wrong" }));
    }

    [Test]
    public void FilmsAndVoicesAreNeverAFaultWhenTheyAreNotThere()
    {
        var f = Find(Client(In("Data"), false, "MS2Sound_Voice_en.fsb"));
        Assert.That(f.Complete);
        Assert.That(f.Has(FilePart.EnglishVoices));
        Assert.That(f.Has(FilePart.KoreanVoices), Is.False);
        Assert.That(f.Has(FilePart.Films), Is.False);
        // and one cut off is told without stopping the game
        var g = Client(In("Two"), true);
        Cut(In("Two", "Resource/Movie/Common.m2d"), 1);
        Assert.That(Faults(Find(g)), Is.EqualTo(new[] { "Resource/Movie/Common.m2d Short" }));
        Assert.That(Find(g).Complete);
    }

    [TestCase("MapleStory2/Data", "MapleStory2/Data")]
    [TestCase("Data/Data", "Data/Data")]
    [TestCase("a/b/client/Data", "a/b/client/Data")]
    [TestCase("client", "client")]
    public void TheDataFolderIsFoundDeeper(string at, string place)
    {
        Client(In(at));
        var f = Find(root);
        Assert.That(f.Place, Is.EqualTo(place));
        Assert.That(f.Folder, Is.EqualTo(In(at)));
        Assert.That(f.Complete);
    }

    [Test]
    public void AFolderInsideOfDataIsKnownAsThat()
    {
        Client(In("Data"));
        foreach (var inside in new[] { "Resource", "Resource/Model", "Sound" })
        {
            var f = Find(In("Data", inside));
            Assert.That((f.Folder, f.Inside), Is.EqualTo(((string)null, true)), inside);
        }
        Directory.CreateDirectory(In("photos"));
        Assert.That((Find(In("photos")).Folder, Find(In("photos")).Inside), Is.EqualTo(((string)null, false)));
    }

    [Test]
    public void DataWithoutItsFirstFileSaysThatItLacksIt()
    {
        var dir = Client(In("Data"));
        File.Delete(In("Data", "Xml.m2d"));
        File.Delete(In("Data", "Xml.m2h"));
        Assert.That(Faults(Find(dir)), Is.EqualTo(new[] { "Xml.m2h Missing", "Xml.m2d Missing" }));
    }

    [Test]
    public void NamesInAnotherCaseAreTheSameFiles()
    {
        var dir = Client(In("DATA"));
        File.Move(In("DATA", "Xml.m2d"), In("DATA", "XML.M2D"));
        Directory.Move(In("DATA", "Resource/Model"), In("DATA", "Resource/MODEL"));
        Assert.That(Find(dir).Complete);
        Assert.That(Find(dir).Files.Any(f => f.Path == "Resource/MODEL/Npc.m2d"));
    }

    [Test]
    public void AnOldCopyInABackupFolderIsNoSetOfItsOwn()
    {
        Client(In("Data"));
        Client(In("Second"));
        Client(In("!backup"));
        Assert.That(GameFiles.FindAll(new DiskTree(root)).Select(f => f.Place), Is.EqualTo(new[] { "Data", "Second" }));
    }

    /// <summary>A folder whose files can be seen and not opened, as the ones a PC made before the app was started.</summary>
    sealed class ClosedTree(string root, bool lists) : IFileTree
    {
        readonly DiskTree disk = new(root);
        public string Root => disk.Root;
        public IReadOnlyList<TreeItem> List(string folder) => lists || folder == disk.Root ? disk.List(folder) : throw new UnauthorizedAccessException();
        public SafeFileHandle Open(string file) => throw new UnauthorizedAccessException();
        public bool Delete(string file) => false;
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FilesTheAppMayNotReadAreToldApartFromMissingOnes(bool lists)
    {
        Client(In("Data"));
        var f = GameFiles.Find(new ClosedTree(root, lists));
        Assert.That(f.Closed);
        Assert.That(f.Folder, Is.Not.Null);
        Assert.That(f.Complete, Is.False);
        Assert.That(f.Files.Any(x => x.Fault == FileFault.Missing), Is.False);
    }

    // ---- the copy

    static readonly Func<long> Plenty = () => long.MaxValue;
    GameFileCopy Copy(string from, bool move = false, Func<long> free = null) => new(new DiskTree(from), Find(from).Files, In("app"), move, free ?? Plenty) { Safe = 32 };

    [Test]
    public void ACopyIsWholeAndTheOriginalStays()
    {
        var dir = Client(In("Data"), true, "MS2Sound_Voice_en.fsb");
        var copy = Copy(dir);
        Assert.That(copy.Run(default), Is.EqualTo(CopyEnd.Done));
        var there = Find(In("app"));
        Assert.That(there.Complete && there.Has(FilePart.Films) && there.Has(FilePart.EnglishVoices));
        Assert.That(copy.Copied, Is.EqualTo(copy.Total));
        Assert.That(Find(dir).Complete);
        Assert.That(Directory.GetFiles(In("app"), "*.part", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public void AMoveDeletesEachOriginalAfterItsCopyIsThere()
    {
        var dir = Client(In("Data"));
        File.WriteAllText(In("Data", "mine.txt"), "x");
        Assert.That(Copy(dir, true).Run(default), Is.EqualTo(CopyEnd.Done));
        Assert.That(Find(In("app")).Complete);
        Assert.That(Directory.GetFiles(dir, "*", SearchOption.AllDirectories), Is.EqualTo(new[] { In("Data", "mine.txt") }));
    }

    /// <summary>A tree that remembers what was deleted.</summary>
    sealed class Watched(string root) : IFileTree
    {
        readonly DiskTree disk = new(root);
        public List<string> Deleted = new();
        public string Root => disk.Root;
        public IReadOnlyList<TreeItem> List(string folder) => disk.List(folder);
        public SafeFileHandle Open(string file) => disk.Open(file);
        public bool Delete(string file) { Deleted.Add(file); Log?.Invoke("deleted " + Path.GetFileName(file)); return true; }
        public Action<string> Log;
    }

    /// <summary>One file of 3 MB in Data and in the app's folder, the second with another byte in its middle.</summary>
    GameFile[] OneThatDiffers(string inApp)
    {
        const string name = "Resource/Model/Tool.m2d";
        var bytes = new byte[3 << 20];
        new Random(1).NextBytes(bytes);
        foreach (var at in new[] { In("Data", name), In("app", inApp) })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(at)!);
            File.WriteAllBytes(at, bytes);
            bytes[bytes.Length / 2] ^= 1;
        }
        return new[] { new GameFile(name, FilePart.Game, In("Data", name), bytes.Length) };
    }

    [Test]
    public void AnOriginalWhoseCopyDiffersIsNotDeleted()
    {
        // a copy that is here already, of the same size, beginning and end, with one byte in its middle that is another
        const string name = "Resource/Model/Tool.m2d";
        var only = OneThatDiffers(name);
        var old = File.ReadAllBytes(In("app", name));
        var tree = new Watched(In("Data"));
        // the new copy breaks off: the original stays, and what was here is not lost either
        var first = new GameFileCopy(tree, only, In("app"), true, Plenty) { Writing = _ => throw new IOException("broken") };
        Assert.That(first.Run(default), Is.EqualTo(CopyEnd.Failed));
        Assert.That(tree.Deleted, Is.Empty);
        Assert.That(File.ReadAllBytes(In("app", name)), Is.EqualTo(old));
        var second = new GameFileCopy(tree, only, In("app"), true, Plenty);
        Assert.That(second.Run(default), Is.EqualTo(CopyEnd.Done));
        Assert.That(second.WorkDone, Is.EqualTo(second.Work));
        Assert.That(File.ReadAllBytes(In("app", name)), Is.EqualTo(File.ReadAllBytes(In("Data", name))));
        Assert.That(tree.Deleted, Has.Count.EqualTo(1));
    }

    [TestCase("Resource/Model/Tool.m2d")]
    [TestCase("Resource/Model/Tool.m2d.3145728.part")]
    public void AnOriginalWrittenAfterItsCopyIsComparedWhole(string inApp)
    {
        var only = OneThatDiffers(inApp);
        File.SetLastWriteTimeUtc(In("app", inApp), DateTime.UtcNow.AddHours(-1));
        Assert.That(new GameFileCopy(new DiskTree(In("Data")), only, In("app"), false, Plenty) { Safe = (5 << 19) + 4096 }.Run(default), Is.EqualTo(CopyEnd.Done));
        Assert.That(File.ReadAllBytes(In("app", only[0].Path)), Is.EqualTo(File.ReadAllBytes(In("Data", only[0].Path))));
    }

    [TestCase("")]
    [TestCase("Resource")]
    [TestCase("Resource/Model")]
    public void FilesThatAreInTheAppsFolderAlreadyAreNotDeletedAsOriginals(string shared)
    {
        // the app's own folder, or one in it, chosen by another address
        Client(In("app"));
        if (shared == "") Directory.CreateSymbolicLink(In("Data"), In("app"));
        else
        {
            Client(In("Data"));
            Directory.Delete(In("Data", shared), true);
            Directory.CreateSymbolicLink(In("Data", shared), In("app", shared));
        }
        var copy = Copy(In("Data"), true);
        Assert.That(copy.Run(default), Is.EqualTo(CopyEnd.Done));
        Assert.That(Faults(Find(In("app"))), Is.Empty);
        Assert.That((copy.WorkDone, copy.NotDeleted), Is.EqualTo((copy.Work, 0)));
        Assert.That(Directory.GetFiles(In("app"), "*.part", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public void AnOriginalThatGrewSinceItWasListedIsNotDeleted()
    {
        var dir = Client(In("Data"));
        var copy = Copy(dir, true);
        string tool = In("Data", "Resource/Model/Tool.m2d");
        File.AppendAllText(tool, "more");
        Assert.That(copy.Run(default), Is.EqualTo(CopyEnd.Failed));
        Assert.That(File.Exists(tool));
        Assert.That(File.Exists(In("app", "Resource/Model/Tool.m2d")), Is.False);
    }

    [Test]
    public void AnOriginalWrittenToAfterTheComparisonIsNotDeleted()
    {
        var dir = Client(In("Data"));
        string tool = In("Data", "Resource/Model/Tool.m2d");
        var copy = Copy(dir, true);
        copy.OnDisk = at => { if (at.EndsWith("Tool.m2d")) File.SetLastWriteTimeUtc(tool, DateTime.UtcNow.AddMinutes(1)); };
        Assert.That(copy.Run(default), Is.EqualTo(CopyEnd.Failed));
        Assert.That(File.Exists(tool));
    }

    [Test]
    public void AnOriginalIsDeletedOnlyWhenItsCopyIsOnTheDisk()
    {
        var dir = Client(In("Data"));
        Directory.CreateDirectory(In("app", "Resource/Model"));
        File.Copy(In("Data", "Resource/Model/Npc.m2d"), In("app", "Resource/Model/Npc.m2d"));     // from an earlier run
        var log = new List<string>();
        var tree = new Watched(dir) { Log = log.Add };
        var files = Find(dir).Files;
        var copy = new GameFileCopy(tree, files, In("app"), true, Plenty) { OnDisk = at => log.Add("safe " + Path.GetFileName(at)) };
        Assert.That(copy.Run(default), Is.EqualTo(CopyEnd.Done));
        Assert.That(log, Is.EqualTo(GameFileCopy.Ordered(files).SelectMany(f => new[] { "safe " + f.Name, "deleted " + f.Name })));
    }

    [Test]
    public void OfTwoFilesWithOneNameNoneIsDeleted()
    {
        var dir = Client(In("Data"), false, "MS2Sound_Voice_en.fsb", "MS2SOUND_VOICE_EN.fsb");
        File.WriteAllText(In("Data", "Resource/Model/NPC.m2d"), "another");
        Assume.That(Directory.GetFiles(In("Data", "Resource/Model"), "*.m2d").Count(f => Path.GetFileName(f).Equals("npc.m2d", StringComparison.OrdinalIgnoreCase)), Is.EqualTo(2));
        var found = Find(dir);
        Assert.That(found.Complete, "the one with the very name is taken");
        Assert.That(found.Files.Count(f => f.Part == FilePart.EnglishVoices), Is.EqualTo(1));
        var copy = Copy(dir, true);
        Assert.That(copy.Run(default), Is.EqualTo(CopyEnd.Done));
        Assert.That(copy.NotDeleted, Is.EqualTo(2));
        Assert.That(Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(Path.GetFileName),
            Is.EquivalentTo(new[] { "Npc.m2d", "NPC.m2d", "MS2Sound_Voice_en.fsb", "MS2SOUND_VOICE_EN.fsb" }));
        Assert.That(Find(In("app")).Complete);
    }

    [Test]
    public void AnOriginalThatEndsEarlyInTheComparisonIsAGoneSource()
    {
        var dir = Client(In("Data"));
        string tool = In("Data", "Resource/Model/Tool.m2d");
        long size = new FileInfo(tool).Length;
        var copy = Copy(dir, true);
        copy.Writing = at => { if (copy.Current == "Tool.m2d" && at + 32 >= size) using (var f = new FileStream(tool, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) f.SetLength(5); };
        Assert.That(copy.Run(default), Is.EqualTo(CopyEnd.SourceGone));
        Assert.That(File.Exists(tool));
    }

    [Test]
    public void AFolderWithFilesOfTwoVersionsIsNeverComplete()
    {
        Client(In("Data"), "a newer text", false, []);
        int writes = 0;
        for (int n = 1; ; n += 7)
        {
            Client(In("app"), "text", false, []);
            var before = Directory.GetFiles(In("app"), "*.m2?", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);
            writes = 0;
            var copy = Copy(In("Data"));
            copy.Writing = _ => { if (++writes == n) throw new OperationCanceledException(); };
            var end = copy.Run(default);
            if (end == CopyEnd.Done) break;
            bool untouched = before.All(b => File.Exists(b.Key) && File.ReadAllBytes(b.Key).SequenceEqual(b.Value));
            Assert.That(Find(In("app")).Complete, Is.EqualTo(untouched), "broken off at write " + n);
            Directory.Delete(In("app"), true);
        }
        Assert.That(writes, Is.GreaterThan(50));
        Assert.That(Faults(Find(In("app"))), Is.Empty);
        foreach (var f in Find(In("Data")).Files) Assert.That(File.ReadAllBytes(In("app", f.Path)), Is.EqualTo(File.ReadAllBytes(f.Id)), f.Path);
        Assert.That(Directory.GetFiles(In("app"), "*.part", SearchOption.AllDirectories), Is.Empty);
    }

    /// <summary>Counts what is written after a break at the <paramref name="n"/>th write.</summary>
    (CopyEnd First, long Written, GameFileCopy Second) Broken(string dir, int n, bool move, Exception why)
    {
        int writes = 0;
        var first = Copy(dir, move);
        first.Writing = _ => { if (++writes == n) throw why; };
        var end = first.Run(default);
        long left = 0;
        var second = Copy(dir, move);
        second.Writing = _ => left++;
        Assert.That(second.Run(default), Is.EqualTo(CopyEnd.Done));
        return (end, left, second);
    }

    [Test]
    public void ACopyGoesOnWhereABreakEndedIt()
    {
        var dir = Client(In("Data"));
        long all = 0;
        var whole = Copy(dir);
        whole.Writing = _ => all++;
        whole.Run(default);
        Directory.Delete(In("app"), true);
        var (end, left, second) = Broken(dir, 40, false, new OperationCanceledException());
        Assert.That(end, Is.EqualTo(CopyEnd.Stopped));
        Assert.That(left, Is.LessThanOrEqualTo(all - 39 + 1), "only the last piece is written again");
        Assert.That(second.Kept, Is.GreaterThan(0));
        Assert.That(second.Copied, Is.EqualTo(second.Total));
        Assert.That(Find(In("app")).Complete);
    }

    [Test]
    public void AMoveGoesOnAfterABreakThoughOriginalsAreGone()
    {
        var dir = Client(In("Data"));
        int writes = 0;
        var first = Copy(dir, true);
        first.Writing = _ => { if (++writes == 60) throw new OperationCanceledException(); };
        first.Run(default);
        var left = Find(dir);
        Assert.That(left.Folder, Is.Not.Null, "the folder is still known as what it is");
        Assert.That(left.Complete, Is.False);
        // what the first run took over is no longer among the originals
        var second = new GameFileCopy(new DiskTree(dir), left.Files.Where(f => f.Id != null).ToArray(), In("app"), true, Plenty) { Safe = 32 };
        Assert.That(second.Run(default), Is.EqualTo(CopyEnd.Done));
        Assert.That(Find(In("app")).Complete);
    }

    [Test]
    public void APartOfAnotherVersionsFileIsNotGoneOnWith()
    {
        var dir = Client(In("Data"));
        var npc = Find(dir).Files.First(f => f.Name == "Npc.m2d");
        Directory.CreateDirectory(In("app", "Resource/Model"));
        File.WriteAllBytes(In("app", "Resource/Model/Npc.m2d." + npc.Size + ".part"), new byte[npc.Size - 1]);
        Assert.That(Copy(dir).Run(default), Is.EqualTo(CopyEnd.Done));
        Assert.That(File.ReadAllBytes(In("app", "Resource/Model/Npc.m2d")), Is.EqualTo(File.ReadAllBytes(In("Data", "Resource/Model/Npc.m2d"))));
    }

    [Test]
    public void AFullDiskEndsTheCopyAndTheNextGoesOn()
    {
        var dir = Client(In("Data"));
        var (end, _, second) = Broken(dir, 40, false, new IOException("full", 28));
        Assert.That(end, Is.EqualTo(CopyEnd.NoSpace));
        Assert.That(second.Kept, Is.GreaterThan(0));
        // and no file is begun that has no room
        Directory.Delete(In("app"), true);
        Assert.That(Copy(dir, false, () => 1000).Run(default), Is.EqualTo(CopyEnd.NoSpace));
        Assert.That(Directory.Exists(In("app")) ? Directory.GetFiles(In("app"), "*", SearchOption.AllDirectories) : [], Is.Empty);
    }

    [Test]
    public void ACardTakenOutIsToldApart()
    {
        var dir = Client(In("Data"));
        var copy = Copy(dir);
        File.Delete(In("Data", "Resource/Model/Tool.m2d"));
        Assert.That(copy.Run(default), Is.EqualTo(CopyEnd.SourceGone));
    }

    static GameFile Sized(string path, long size) => new(path, FilePart.Game, path, size);

    [Test]
    public void TheRoomIsTheWholeCopyOrTheLargestFileOfAMove()
    {
        const long G = 1_000_000_000;
        GameFile[] files = { Sized("Resource/A.m2d", 3 * G), Sized("Resource/B.m2d", 2 * G), Sized("Xml.m2d", G) };
        string app = In("app");
        Assert.That(GameFileCopy.Room(files, app, false, true), Is.EqualTo(6 * G + GameFileCopy.Preparation));
        Assert.That(GameFileCopy.Room(files, app, true, true), Is.EqualTo(3 * G + GameFileCopy.Spare));
        Assert.That(GameFileCopy.Room(files, app, true, false), Is.EqualTo(6 * G + GameFileCopy.Preparation), "originals on a card free nothing on the phone");
        // what is there needs no more room, a part only its rest
        Directory.CreateDirectory(In("app", "Resource"));
        using (var f = File.Create(In("app", "Resource", "B.m2d"))) f.SetLength(2 * G);
        using (var f = File.Create(In("app", "Resource", "A.m2d." + 3 * G + ".part"))) f.SetLength(G);
        Assert.That(GameFileCopy.Room(files, app, false, true), Is.EqualTo(3 * G + GameFileCopy.Preparation));
        Assert.That(GameFileCopy.Room(files, app, true, true), Is.EqualTo(2 * G + GameFileCopy.Spare));
        Assert.That(GameFileCopy.Room(files[1..2], app, true, true), Is.EqualTo(GameFileCopy.Preparation));
    }

    [Test]
    public void OnlyItsOwnUnfinishedFilesAreRemoved()
    {
        var dir = Client(In("Data"));
        Directory.CreateDirectory(In("app", "Sound"));
        File.WriteAllText(In("app", "Sound", "song.part"), "x");
        File.WriteAllText(In("app", "Sound", "MS2Sound_UI.fsb.99.part"), "x");
        Copy(dir).Run(default);
        Assert.That(Directory.GetFiles(In("app"), "*.part", SearchOption.AllDirectories), Is.EqualTo(new[] { In("app", "Sound", "song.part") }));
    }

    [Test]
    public void TheTimeLeftFollowsThePaceOfTheLastSeconds()
    {
        var t = new TimeLeft();
        Assert.That(t.Next(0, 0, 1000), Is.Null);
        Assert.That(t.Next(2, 20, 1000), Is.Null, "too early to tell");
        Assert.That(t.Next(10, 100, 1000), Is.EqualTo(90).Within(1e-9));
        for (int s = 11; s <= 40; s++) t.Next(s, 100 + (s - 10) * 20, 1000);
        Assert.That(t.Next(41, 720, 1000), Is.EqualTo(14).Within(1e-9), "the slow beginning no longer counts");
        for (int s = 42; s <= 70; s++) t.Next(s, 720, 1000);
        Assert.That(t.Next(71, 720, 1000), Is.Null, "nothing moves");
    }
}

/// <summary>The same check on the client's own files.</summary>
[DataFixture]
public class GameFilesOfTheClientTests
{
    [Test, GameData]
    public void TheClientsFolderIsCompleteAndEachListNamesItsFilesLength()
    {
        var f = GameFiles.Find(new DiskTree(DataSets.Dir()));
        Assert.That(f.Faults.Select(x => x.Path + " " + x.Fault), Is.Empty);
        Assert.That(f.Complete);
        Assert.That(f.Files.Where(x => x.Needs > 0).All(x => x.Needs <= x.Size));
        foreach (var part in new[] { FilePart.Game, FilePart.Sound, FilePart.Films })
            Assert.That(f.Bytes(part), Is.EqualTo(GameFiles.About(part)).Within(12).Percent, part.ToString());
    }
}
