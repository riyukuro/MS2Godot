using Microsoft.Win32.SafeHandles;
using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What the page that brings the game files onto a phone says and does, without its looks (<see cref="PhoneFiles"/>).</summary>
public class PhoneFilesTests
{
    string root;
    [SetUp] public void Make()
    {
        Directory.CreateDirectory(root = Path.Combine(Path.GetTempPath(), "ms2-phone-" + Guid.NewGuid().ToString("N")));
        (got, kept, free) = (null, null, 100L << 30);
        released.Clear();
    }
    [TearDown] public void Remove() => Directory.Delete(root, true);

    string In(params string[] names) => Path.Combine([root, .. names]);
    static string Client(string dir, bool films = false, params string[] voices) => GameFilesCheckTests.Client(dir, films, voices);
    static string Mark(string key) => "[" + key["$s_ms2godot_files_".Length..] + (key is LaunchText.PhoneMissing or LaunchText.PhoneIncomplete or LaunchText.PhoneFull or LaunchText.PhoneNoRoom ? " {0}" : "") + "]";

    GameFiles got;
    PhoneCopy kept;
    long free;
    readonly List<string> released = new();

    /// <summary>The page with one folder of the app, and a card's with <paramref name="card"/>. Its texts are their own names.</summary>
    PhoneFiles Page(bool second = false, bool card = false, PhoneCopy before = null, string inUse = null, params string[] taken)
    {
        Directory.CreateDirectory(In("app"));
        var stores = new List<PhoneFiles.Store> { new(In("app"), false) };
        if (card) { Directory.CreateDirectory(In("card")); stores.Add(new(In("card"), true)); }
        return new PhoneFiles(stores, second)
        {
            Kept = before, InUse = inUse, Taken = taken, Release = released.Add,
            Text = Mark, Free = _ => free, Keep = k => kept = k, Done = f => got = f, SameDisk = (_, _) => true,
            Open = from => Directory.Exists(from) ? new DiskTree(from) : null,
        };
    }

    [Test]
    public async Task AWholeSetGoesOnWithoutAQuestion()
    {
        Client(In("app", "Data"));
        await Page().Look(go: true);
        Assert.That(got?.Folder, Is.EqualTo(In("app", "Data")));
    }

    [Test]
    public async Task FilmsAndVoicesThatAreNotThereAreNoError()
    {
        Client(In("app", "Data"));
        var p = Page();
        await p.Look();
        Assert.That((p.CanGo, p.CanGoWithout, p.Wrong, p.State), Is.EqualTo((true, false, false, "[complete]")));
        Assert.That(p.Optional.Select(o => o.Text + o.Here), Is.EqualTo(new[] { "[films]False", "[voices_english]False", "[voices_korean]False" }));
    }

    [Test]
    public async Task WhatIsMissingIsNamedAndTheGameWaits()
    {
        Client(In("app", "Data"));
        File.Delete(In("app", "Data", "Resource/Model/Npc.m2d"));
        GameFilesCheckTests.Cut(In("app", "Data", "Resource/Image.m2d"), 1);
        var p = Page();
        await p.Look(go: true);
        Assert.That(got, Is.Null);
        Assert.That((p.Step, p.CanGo, p.State), Is.EqualTo((PhoneStep.Guide, false, "[part]\n[missing Image.m2d, Npc.m2d]")));
        // the check every start had before lets it pass: the player may too
        Assert.That(p.CanGoWithout);
        p.Go();
        Assert.That(got?.Folder, Is.EqualTo(In("app", "Data")));
    }

    [TestCase("MapleStory2/Data")]
    [TestCase("Data/Data")]
    [TestCase("client")]
    public async Task AFolderCopiedOneLevelOffIsTakenWhereItIs(string at)
    {
        Client(In("app", at));
        await Page().Look(go: true);
        Assert.That(got?.Folder, Is.EqualTo(In("app", at)));
    }

    [Test]
    public async Task ThePageSeesTheFilesArrive()
    {
        var p = Page();
        await p.Look();
        int told = 0;
        p.Changed = () => told++;
        await p.Look();
        Assert.That((p.Here, told), Is.EqualTo(((GameFiles)null, 0)));
        // the file the game reads first may come last
        Client(In("sd", "Data"));
        Directory.CreateDirectory(In("app", "Data"));
        Directory.Move(In("sd", "Data", "Resource"), In("app", "Data", "Resource"));
        await p.Look();
        Assert.That((p.CanGo, p.CanGoWithout, told, p.State), Is.EqualTo((false, false, 1, "[part]\n[missing [more]]")));
        Directory.Move(In("sd", "Data", "Sound"), In("app", "Data", "Sound"));
        foreach (var x in new[] { "Xml.m2d", "Xml.m2h" }) File.Move(In("sd", "Data", x), In("app", "Data", x));
        await p.Look();
        Assert.That((p.CanGo, told), Is.EqualTo((true, 2)));
    }

    [Test]
    public async Task AChosenFolderIsCopiedAndTaken()
    {
        Client(In("sd", "game", "Data"), true, "MS2Sound_Voice_en.fsb", "MS2Sound_Voice_Kor_def.fsb");
        var p = Page();
        await p.Look();
        await p.Chose(new DiskTree(In("sd")));
        Assert.That(p.Step, Is.EqualTo(PhoneStep.Choice));
        // the films when there is room, and the voices of one language
        Assert.That((p.Wants(FilePart.Films), p.Wants(FilePart.EnglishVoices), p.Wants(FilePart.KoreanVoices), p.Move), Is.EqualTo((true, true, false, false)));
        p.Want(FilePart.Films, false);
        await p.Copy();
        Assert.That(got?.Folder, Is.EqualTo(In("app", "Data")));
        Assert.That((got.Complete, got.Has(FilePart.EnglishVoices), got.Has(FilePart.KoreanVoices), got.Has(FilePart.Films)), Is.EqualTo((true, true, false, false)));
        Assert.That(GameFiles.Find(new DiskTree(In("sd"))).Has(FilePart.Films), "the originals stay");
        Assert.That(kept, Is.Null);
    }

    [Test]
    public async Task OriginalsAreDeletedOnlyWhenThePlayerSaysSo()
    {
        Client(In("sd", "Data"));
        var p = Page();
        await p.Look();
        await p.Chose(new DiskTree(In("sd")));
        p.SetMove(true);
        await p.Copy();
        Assert.That(got.Complete);
        Assert.That(File.Exists(In("sd", "Data", "Xml.m2d")), Is.False);
    }

    [TestCase("Data/Resource", "[inside]")]
    [TestCase("photos", "[nothing]")]
    [TestCase("gone", "[not_read]")]
    public async Task AWrongFolderIsToldAndNothingIsCopied(string at, string note)
    {
        Client(In("sd", "Data"));
        Directory.CreateDirectory(In("sd", "photos"));
        var p = Page();
        await p.Look();
        await p.Chose(new DiskTree(In("sd", at)));
        Assert.That((p.Step, p.Note, p.Wrong), Is.EqualTo((PhoneStep.Guide, note, true)));
    }

    [Test]
    public async Task AChosenFolderThatLacksAFileIsNotCopied()
    {
        Client(In("sd", "Data"));
        GameFilesCheckTests.Cut(In("sd", "Data", "Sound/MS2Sound_BGM.fsb"), 1);
        var p = Page();
        await p.Look();
        await p.Chose(new DiskTree(In("sd")));
        Assert.That((p.Step, p.Note), Is.EqualTo((PhoneStep.Guide, "[incomplete MS2Sound_BGM.fsb]")));
    }

    [Test]
    public async Task WithoutRoomNothingIsBegun()
    {
        Client(In("sd", "Data"), true);
        var p = Page();
        await p.Look();
        free = 1_000_000;
        await p.Chose(new DiskTree(In("sd")));
        Assert.That(p.Wants(FilePart.Films), Is.False, "the films are the first to stay away");
        Assert.That(p.Short, Is.GreaterThan(0));
        Assert.That(p.Room, Does.StartWith("[no_room"));
        p.Text = key => key == LaunchText.PhoneNoRoom ? "{2}" : Mark(key);
        free = 0;
        double needs = p.Short / 1e9;
        Assert.That(double.Parse(p.Room.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture), Is.GreaterThanOrEqualTo(needs), "told too little: " + p.Room);
        (p.Text, free) = (Mark, 1_000_000);
        await p.Copy();
        Assert.That((p.Step, Directory.Exists(In("app", "Data"))), Is.EqualTo((PhoneStep.Choice, false)));
        free = 100L << 30;
        Assert.That((p.Short, p.Room), Is.EqualTo((0L, "[room]")));
    }

    /// <summary>A disk's folder that ends the copy when it opens the named file.</summary>
    sealed class Breaking(string root, string at, Action act) : IFileTree
    {
        readonly DiskTree disk = new(root);
        public string Root => root;
        public IReadOnlyList<TreeItem> List(string folder) => disk.List(folder);
        public SafeFileHandle Open(string file) { if (looked && file.EndsWith(at)) act(); return disk.Open(file); }
        public bool Delete(string file) => disk.Delete(file);
        public bool looked;
    }

    [Test]
    public async Task ACopyThatWasStoppedGoesOnAtTheNextStart()
    {
        Client(In("sd", "Data"), false, "MS2Sound_Voice_Kor_def.fsb");
        PhoneFiles p = null;
        var from = new Breaking(In("sd"), "Image.m2d", () => p.Stop());
        p = Page();
        await p.Look();
        await p.Chose(from);
        from.looked = true;
        await p.Copy();
        Assert.That((p.Step, p.Note, p.Wrong), Is.EqualTo((PhoneStep.Halted, "[stopped]", false)));
        Assert.That(kept, Is.Not.Null);
        Assert.That(got, Is.Null);
        // the app was ended here: a new page with what was kept
        var again = PhoneCopy.Of(kept.Text());
        var q = Page();
        await q.Look();
        await q.Resume(again);
        Assert.That((got?.Complete, got?.Has(FilePart.KoreanVoices)), Is.EqualTo(((bool?)true, (bool?)true)));
        Assert.That(kept, Is.Null);
    }

    /// <summary>A break in a move: some originals are deleted, so neither folder has all files.</summary>
    [TestCase("Resource/Image.m2d", true)]
    [TestCase("Model/Npc.m2h", true)]
    [TestCase("MS2Sound_BGM.fsb", true)]
    [TestCase("Xml.m2d", true)]
    [TestCase("Xml.m2h", true)]
    [TestCase("Resource/Image.m2d", false)]
    [TestCase("Xml.m2h", false)]
    public async Task AMoveThatWasBrokenOffGoesOn(string at, bool keptIt)
    {
        Client(In("sd", "Data"));
        PhoneFiles p = null;
        var from = new Breaking(In("sd"), at, () => p.Stop());
        p = Page();
        await p.Look();
        await p.Chose(from);
        p.SetMove(true);
        from.looked = true;
        await p.Copy();
        Assert.That((p.Step, File.Exists(In("sd", "Data", "Resource/Exported.m2d"))), Is.EqualTo((PhoneStep.Halted, false)));
        var again = PhoneCopy.Of(kept.Text());
        var q = Page();
        await q.Look();
        if (keptIt)
        {
            // the bar begins with what was moved before
            double left = Directory.GetFiles(In("sd"), "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            double? first = null;
            q.Changed = () => { if (q.Step == PhoneStep.Copying) first ??= q.Share; };
            await q.Resume(again);
            Assert.That(first, Is.EqualTo(1 - left / again.Total).Within(1e-9).And.GreaterThan(0));
        }
        else
        {
            await q.Chose(new DiskTree(In("sd")));
            Assert.That((q.Step, q.Note), Is.EqualTo((PhoneStep.Choice, "")));
            await q.Copy();
        }
        Assert.That(got?.Complete, Is.True);
    }

    [Test]
    public async Task AMoveToTheCardThatWasLeftGoesOnThere()
    {
        Client(In("sd", "Data"));
        PhoneFiles p = null;
        var from = new Breaking(In("sd"), "Image.m2d", () => p.Stop());
        p = Page(card: true);
        await p.Look();
        await p.Chose(from);
        p.SetCard(true);
        p.SetMove(true);
        from.looked = true;
        await p.Copy();
        p.Back();
        await p.Chose(new DiskTree(In("sd")));
        Assert.That((p.Step, p.Card, p.Target), Is.EqualTo((PhoneStep.Choice, true, In("card", "Data"))));
        await p.Copy();
        Assert.That((got?.Folder, got?.Complete), Is.EqualTo((In("card", "Data"), (bool?)true)));
    }

    [Test]
    public async Task AServersMoveThatWasLeftGoesOnInItsFolder()
    {
        Client(In("app", "Data"));
        Client(In("sd", "Data"));
        PhoneFiles p = null;
        var from = new Breaking(In("sd"), "Image.m2d", () => p.Stop());
        p = Page(second: true);
        await p.Look();
        await p.Chose(from);
        p.SetMove(true);
        from.looked = true;
        await p.Copy();
        p.Back();
        await p.Look();
        await p.Chose(new DiskTree(In("sd")));
        Assert.That((p.Step, p.Target), Is.EqualTo((PhoneStep.Choice, In("app", "Data2"))));
        await p.Copy();
        Assert.That((got?.Folder, got?.Complete), Is.EqualTo((In("app", "Data2"), (bool?)true)));
    }

    [Test]
    public async Task ACardThatIsOutIsWaitedFor()
    {
        Client(In("sd", "Data"));
        var begun = new PhoneCopy(In("sd"), In("app", "Data"), false, []);
        Directory.Move(In("sd"), In("out"));
        Directory.CreateDirectory(In("sd"));
        kept = begun;
        var p = Page();
        await p.Look();
        await p.Resume(begun);
        Assert.That((p.Step, p.Note, kept), Is.EqualTo((PhoneStep.Halted, "[gone]", begun)));
        await p.Copy();
        Assert.That((p.Step, kept), Is.EqualTo((PhoneStep.Halted, begun)), "still out");
        Directory.Delete(In("sd"));
        Directory.Move(In("out"), In("sd"));
        await p.Copy();
        Assert.That(got?.Complete, Is.True);
    }

    [Test]
    public async Task AFullDiskIsToldAndTheCopyGoesOnWithRoom()
    {
        Client(In("sd", "Data"));
        var begun = new PhoneCopy(In("sd"), In("app", "Data"), false, []);
        free = 1_000_000;
        var p = Page();
        await p.Look();
        await p.Resume(begun);
        Assert.That((p.Step, p.Wrong), Is.EqualTo((PhoneStep.Halted, true)));
        Assert.That(p.Note, Does.StartWith("[full"));
        free = 100L << 30;
        await p.Copy();
        Assert.That(got?.Complete, Is.True);
    }

    [Test]
    public async Task ACardOfTheAppTakesTheFiles()
    {
        Client(In("sd", "Data"));
        var p = Page(card: true);
        await p.Look();
        await p.Chose(new DiskTree(In("sd")));
        Assert.That((p.HasCard, p.Card), Is.EqualTo((true, false)));
        p.SetCard(true);
        await p.Copy();
        Assert.That(got?.Folder, Is.EqualTo(In("card", "Data")));
    }

    [Test]
    public async Task AServersOwnFilesGoBesideTheOthers()
    {
        Client(In("app", "Data"));
        Client(In("sd", "Data"));
        var p = Page(second: true);
        await p.Look(go: true);
        Assert.That((got, p.Sets.Count, p.CanGo), Is.EqualTo(((GameFiles)null, 1, false)));
        await p.Chose(new DiskTree(In("sd")));
        await p.Copy();
        Assert.That(got?.Folder, Is.EqualTo(In("app", "Data2")));
    }

    /// <summary>The start of the game plays with the common files: one server's are not for the others.</summary>
    [Test]
    public async Task AServersFolderIsNotTheStarts()
    {
        Client(In("app", "Data2"));
        var p = Page(taken: In("app", "Data2"));
        await p.Look(go: true);
        Assert.That((got, p.Here, p.CanGo), Is.EqualTo(((GameFiles)null, (GameFiles)null, false)));
        await Page(inUse: In("app", "Data2"), taken: In("app", "Data2")).Look(go: true);
        Assert.That(got?.Folder, Is.EqualTo(In("app", "Data2")), "the player chose it for both");
    }

    [Test]
    public async Task OfTwoWholeSetsTheOnePlayedWithGoesOn()
    {
        Client(In("app", "Data"), true);
        Client(In("app", "Other"));
        await Page(inUse: In("app", "Other")).Look(go: true);
        Assert.That(got?.Folder, Is.EqualTo(In("app", "Other")));
    }

    /// <summary>A server's copy was left half done. The start does not take it for its own, and does not forget it either.</summary>
    [Test]
    public async Task AServersBegunCopyIsKeptApart()
    {
        Client(In("sd", "Data"));
        PhoneFiles p = null;
        var from = new Breaking(In("sd"), "Image.m2d", () => p.Stop());
        p = Page(second: true);
        await p.Look();
        await p.Chose(from);
        from.looked = true;
        await p.Copy();
        var begun = PhoneCopy.Of(kept.Text());
        Assert.That((begun.Second, begun.To), Is.EqualTo((true, In("app", "Data2"))));

        p = Page(before: begun);
        await p.Look();
        Assert.That(p.Here, Is.Null);
        await p.Chose(new DiskTree(In("sd")));
        Assert.That(p.Target, Is.EqualTo(In("app", "Data")));
        p.Back();
        Assert.That(kept, Is.EqualTo(PhoneCopy.Of(begun.Text())).Using<PhoneCopy>((a, b) => a?.Text() == b?.Text()), "still kept");
        Assert.That(released, Is.Empty, "it is read from the same folder");

        // the server's page shows it, and begins nothing by itself
        p = Page(second: true, before: begun);
        await p.Look();
        p.Offer(begun);
        Assert.That((p.Step, p.Note, p.Wrong), Is.EqualTo((PhoneStep.Halted, "[stopped]", false)));
        await p.Copy();
        Assert.That((got?.Folder, got?.Complete, kept), Is.EqualTo((In("app", "Data2"), (bool?)true, (PhoneCopy)null)));
    }

    /// <summary>Android keeps only so many of these rights for an app, and only the one of a begun copy is needed.</summary>
    [Test]
    public async Task TheRightToAFolderIsGivenBack()
    {
        Client(In("sd", "Data"));
        Client(In("usb", "Data"));
        Directory.CreateDirectory(In("photos"));
        var p = Page();
        await p.Look();
        await p.Chose(new DiskTree(In("photos")));
        Assert.That(released, Is.EqualTo(new[] { In("photos") }), "a wrong folder");
        await p.Chose(new DiskTree(In("usb")));
        await p.Chose(new DiskTree(In("sd")));
        Assert.That(released, Is.EqualTo(new[] { In("photos"), In("usb") }), "another instead");
        await p.Chose(new DiskTree(In("sd")));
        Assert.That(released, Has.Count.EqualTo(2), "the same again");
        p.Back();
        Assert.That(released, Is.EqualTo(new[] { In("photos"), In("usb"), In("sd") }), "not wanted after all");

        released.Clear();
        var from = new Breaking(In("sd"), "Image.m2d", () => p.Stop());
        await p.Chose(from);
        from.looked = true;
        await p.Copy();
        p.Close();
        Assert.That(released, Is.Empty, "the next start goes on with it");
        p = Page(before: kept);
        await p.Look();
        await p.Resume(kept);
        Assert.That((got?.Complete, kept), Is.EqualTo(((bool?)true, (PhoneCopy)null)));
        Assert.That(released, Is.EqualTo(new[] { In("sd") }), "done");
    }

    [Test]
    public async Task ThePageThatClosesGivesTheRightBack()
    {
        Client(In("sd", "Data"));
        var p = Page();
        await p.Look();
        await p.Chose(new DiskTree(In("sd")));
        p.Close();
        p.Close();
        Assert.That(released, Is.EqualTo(new[] { In("sd") }));
    }

    [Test]
    public async Task AFolderThatDoesNotOpenIsTold()
    {
        var p = Page();
        await p.Look();
        p.NotOpened();
        Assert.That((p.Step, p.Note, p.Wrong), Is.EqualTo((PhoneStep.Guide, "[not_read]", true)));
    }

    /// <summary>The player took the right to read the folder back in the phone's settings.</summary>
    [Test]
    public async Task ABegunCopyWhoseFolderIsClosedIsTold()
    {
        var begun = new PhoneCopy(In("sd"), In("app", "Data"), false, []);
        var p = Page(before: begun);
        kept = begun;
        await p.Look();
        await p.Resume(begun);
        Assert.That((p.Step, p.Note, p.Wrong, kept), Is.EqualTo((PhoneStep.Guide, "[not_read]", true, (PhoneCopy)null)));
    }

    /// <summary>The files went to the SD card, and the card is out. A folder whose name only begins alike is not the app's.</summary>
    [TestCase("card")]
    [TestCase("app-of-another")]
    public async Task ACopyToACardThatIsOutWaits(string to)
    {
        Client(In("sd", "Data"));
        var begun = new PhoneCopy(In("sd"), In(to, "Data"), false, []);
        var p = Page(before: begun);
        kept = begun;
        await p.Look();
        await p.Resume(begun);
        Assert.That((p.Step, p.Note, kept, Directory.Exists(In(to))), Is.EqualTo((PhoneStep.Halted, "[gone]", begun, false)));
        Assert.That(got, Is.Null);
    }

    /// <summary>A folder that is slow to read, or may not be read.</summary>
    sealed class Slow(string root, Func<Task> before) : IFileTree
    {
        readonly DiskTree disk = new(root);
        public string Root => root;
        public IReadOnlyList<TreeItem> List(string folder) { before().Wait(); return disk.List(folder); }
        public SafeFileHandle Open(string file) => disk.Open(file);
        public bool Delete(string file) => disk.Delete(file);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task TheLookAtAFolderCanBeLeft(bool resumed)
    {
        Client(In("sd", "Data"));
        var go = new TaskCompletionSource();
        var begun = resumed ? new PhoneCopy(In("sd"), In("app", "Data"), false, []) : null;
        var p = Page(before: begun);
        kept = begun;
        await p.Look();
        var look = p.Chose(new Slow(In("sd"), () => go.Task), begun);
        Assert.That(p.Step, Is.EqualTo(PhoneStep.Checking));
        p.Back();
        var left = resumed ? PhoneStep.Halted : PhoneStep.Guide;
        Assert.That(p.Step, Is.EqualTo(left));
        go.SetResult();
        await look;
        Assert.That((p.Step, kept), Is.EqualTo((left, begun)), "its answer comes too late");
        if (!resumed) return;
        await p.Copy();
        Assert.That(got?.Complete, Is.True);
    }

    [Test]
    public async Task AFolderThatMayNotBeReadIsTold()
    {
        Directory.CreateDirectory(In("sd"));
        var p = Page();
        await p.Look();
        await p.Chose(new Slow(In("sd"), () => throw new UnauthorizedAccessException()));
        Assert.That((p.Step, p.Note), Is.EqualTo((PhoneStep.Guide, "[not_read]")));
    }

    [Test]
    public async Task ThePageSaysWhenItReplacesFiles()
    {
        Client(In("sd", "Data"));
        Client(In("app", "Data"));
        var p = Page();
        await p.Look();
        await p.Chose(new DiskTree(In("sd")));
        Assert.That(p.Replaces, Is.False, "the same files");
        GameFilesCheckTests.Cut(In("app", "Data", "Resource/Image.m2d"), 1);
        Assert.That(p.Replaces);
        Directory.Delete(In("app", "Data"), true);
        Assert.That(p.Replaces, Is.False, "none are there");
    }

    [Test]
    public void ThePrintIsAnotherWhenAFileIs()
    {
        Client(In("Data"));
        var print = GameFiles.Print(In("Data"));
        Assert.That(GameFiles.Print(In("Data")), Is.EqualTo(print));
        GameFilesCheckTests.Cut(In("Data", "Resource/Image.m2d"), 1);
        Assert.That(GameFiles.Print(In("Data")), Is.Not.EqualTo(print));
        Assert.That(GameFiles.Print(In("none")), Is.Null);
    }

    [Test]
    public void EveryTextOfThePageIsThere()
    {
        var keys = typeof(LaunchText).GetFields().Where(f => f.Name.StartsWith("Phone")).Select(f => (string)f.GetRawConstantValue()).ToList();
        Assert.That(keys, Has.Count.GreaterThan(45));
        Assert.That(keys.Where(k => LaunchText.Of(k) == k || string.IsNullOrWhiteSpace(LaunchText.Of(k))), Is.Empty);
    }
}
