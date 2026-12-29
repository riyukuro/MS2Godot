using System.Security.Cryptography;
using System.Text;
using Ms2.Formats.Update;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>An update of a game folder, cut off after every single change it makes.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class UpdatePlaceTests : IDisposable
{
    const string Repo = "someone/game", OldTag = "client-0000000a1", NewTag = "client-0000000b2";
    readonly string root = Directory.CreateTempSubdirectory("ms2-update-").FullName;
    int runs;

    public void Dispose() => Directory.Delete(root, true);

    static readonly Dictionary<string, string> OldFiles = new()
    {
        ["MS2Godot.x86_64"] = "exe old", ["MS2Godot.pck"] = "pack old", ["MS2Godot.update.pck"] = "switch old", ["README.txt"] = "read old", ["GONE.txt"] = "gone",
        ["data_x/MS2Godot.dll"] = "dll old", ["data_x/same.dll"] = "same", ["data_x/gone.dll"] = "gone", ["data_x/sub/gone2.dll"] = "gone2",
        ["nifxml/nif.xml"] = "nif", ["dropped/tool.sh"] = "tool", ["dropped/changed.txt"] = "as shipped",
    };
    static readonly Dictionary<string, string> NewFiles = new()
    {
        ["MS2Godot.x86_64"] = "exe new", ["MS2Godot.pck"] = "pack new", ["MS2Godot.update.pck"] = "switch new", ["README.txt"] = "read new", ["ADDED.txt"] = "added",
        ["data_x/MS2Godot.dll"] = "dll new", ["data_x/same.dll"] = "same", ["data_x/more/added.dll"] = "added", ["nifxml/nif.xml"] = "nif", ["extra/a.txt"] = "a",
    };
    static readonly Dictionary<string, string> Players = new()
    {
        ["Data/Xml.m2d"] = "game data", ["notes.txt"] = "mine", ["data_x/my.txt"] = "mine too", ["data_x/sub/mine.txt"] = "deep", ["denoiser/pt_denoiser.so"] = "plugin",
        ["dropped/own/x.txt"] = "own", ["dropped/changed.txt"] = "changed by hand", ["MS2_DATA.txt"] = "path",
    };

    static void Lay(string dir, Dictionary<string, string> files)
    {
        foreach (var (name, text) in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, name)));
            File.WriteAllText(Path.Combine(dir, name), text);
        }
    }

    static string ListOf(string tag, Dictionary<string, string> files, string repository = Repo, long time = 0) =>
        $"# x\ntag {tag}\n" + (time == 0 ? "" : $"time {time}\n") + (repository == null ? "" : $"repository {repository}\n") + string.Concat(files.Select(f =>
            $"file {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(f.Value))).ToLowerInvariant()} {f.Value.Length} - {f.Key}\n"));

    (string Game, string User) Fresh(bool list = true)
    {
        string game = Path.Combine(root, "run" + ++runs, "game"), user = Path.Combine(root, "run" + runs, "user");
        Lay(game, OldFiles);
        Lay(game, Players);
        if (list) File.WriteAllText(Path.Combine(game, PackageList.FileName), ListOf(OldTag, OldFiles));
        return (game, user);
    }

    static void Unpacked(string game)
    {
        string to = Path.Combine(game, UpdatePlace.Folder, "new");
        Lay(to, NewFiles);
        File.WriteAllText(Path.Combine(to, PackageList.FileName), ListOf(NewTag, NewFiles));
    }

    static bool Has(string dir, Dictionary<string, string> files) => files.All(f => File.Exists(Path.Combine(dir, f.Key)) && File.ReadAllText(Path.Combine(dir, f.Key)) == f.Value);

    /// <summary>What a start from the game folder runs: "old", "new", "switch" (the new one from its folder); fails when it is not whole.</summary>
    static string Starts(string game, string when)
    {
        Assert.IsTrue(File.Exists(Path.Combine(game, "MS2Godot.x86_64")), when + ": no program");
        string pack = File.ReadAllText(Path.Combine(game, "MS2Godot.pck"));
        foreach (var (name, text) in Players)
            if (!name.StartsWith("data_x/") && !name.StartsWith("dropped/")) Assert.IsTrue(File.ReadAllText(Path.Combine(game, name)) == text, when + ": " + name);
        switch (pack)
        {
            case "pack old":
                Assert.IsTrue(Has(game, OldFiles.Where(f => f.Key != "dropped/changed.txt").ToDictionary()), when + ": the old version is not whole");
                return "old";
            case "switch new":
                Assert.IsTrue(Has(Path.Combine(game, UpdatePlace.Folder, "new"), NewFiles), when + ": the switch leads to a version that is not whole");
                return "switch";
            case "pack new":
                Assert.IsTrue(Has(game, NewFiles), when + ": the new version is not whole");
                return "new";
            default: throw new AssertionException(when + ": pack " + pack);
        }
    }

    sealed class Cut : Exception;

    sealed class Cutter(int at)
    {
        public int Count;
        public int Again;
        public string Last = "";
        /// <summary>Cut before the new version's first page was noted: such a version is taken for broken.</summary>
        public bool Unproven, First;
        public void Before(string step)
        {
            Last = step;
            if (++Count != at && Count != Again) return;
            Unproven |= First;
            throw new Cut();
        }
    }

    /// <summary>Clients start one after the other until the folder is still, the first of them with the cutter.</summary>
    static void Play(string game, string user, Cutter cut, Func<UpdateFiles> files, bool newWorks = true)
    {
        bool sent = false;
        var now = DateTime.UtcNow;
        for (int start = 0; start < 12; start++)
        {
            now += TimeSpan.FromMinutes(5);
            string which = sent ? "switch" : Starts(game, $"start {start} after {cut.Last}");
            sent = false;
            string from = which == "switch" ? Path.Combine(game, UpdatePlace.Folder, "new") : game;
            var place = new UpdatePlace(from, user, files()) { Before = cut.Before };
            try
            {
                var first = place.AtStart(1, now);
                if (first == UpdateStart.GoToNew) { sent = true; continue; }
                if (which == "switch")
                {
                    if (!newWorks) continue;        // it dies before its first page
                    cut.First = true;
                    place.Started();
                    cut.First = false;
                    Assert.AreEqual(UpdateSwap.Done, place.Swap());
                }
                else if (!Directory.Exists(Path.Combine(game, UpdatePlace.Folder))) return;
            }
            catch (Cut) { cut.First = false; }
            finally { place.Hold.Dispose(); }
        }
        Assert.Fail("the folder does not come to rest after " + cut.Last);
    }

    sealed class NoLinks : UpdateFiles { public override bool Link(string from, string to) => false; }

    static void AssertUpdated(string game, Cutter cut)
    {
        if (cut.Unproven)
        {
            Assert.AreEqual("old", Starts(game, "end"));
            Assert.IsTrue(Has(game, OldFiles.Where(f => f.Key != "dropped/changed.txt").Concat(Players).ToDictionary()));
            Assert.IsFalse(Directory.Exists(Path.Combine(game, UpdatePlace.Folder)));
            return;
        }
        Assert.AreEqual("new", Starts(game, "end"));
        Assert.IsTrue(Has(game, Players));
        var expected = NewFiles.Keys.Concat(Players.Keys).Append(PackageList.FileName).Order(StringComparer.Ordinal);
        var there = Directory.GetFiles(game, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(game, f).Replace('\\', '/')).Order(StringComparer.Ordinal);
        Assert.AreEqual(expected, there);
    }

    [TestCase(false), TestCase(true)]
    public void CutOffAfterEveryChangeItEndsWhole(bool copies)
    {
        UpdateFiles Files() => copies ? new NoLinks() : new UpdateFiles();
        int all = 0;
        for (int at = 0; at <= all; at++)
        {
            var (game, user) = Fresh();
            Unpacked(game);
            var first = new UpdatePlace(game, user, Files());
            first.Ready(PackageList.Read(first.New));
            first.Hold.Dispose();
            var cut = new Cutter(at);
            Play(game, user, cut, Files);
            AssertUpdated(game, cut);
            if (at == 0) all = cut.Count;
        }
        Assert.That(all, Is.InRange(30, 200));
    }

    [Test]
    public void CutOffTwiceItEndsWholeToo()
    {
        for (int at = 1; at <= 60; at += 3)
            for (int second = 1; second <= 12; second += 2)
            {
                var (game, user) = Fresh();
                Unpacked(game);
                var first = new UpdatePlace(game, user);
                first.Ready(PackageList.Read(first.New));
                first.Hold.Dispose();
                var cut = new Cutter(at) { Again = at + second };
                Play(game, user, cut, () => new UpdateFiles());
                AssertUpdated(game, cut);
            }
    }

    [Test]
    public void AVersionThatDoesNotStartIsTakenAwayAndNotTakenAgain()
    {
        var (game, user) = Fresh();
        Unpacked(game);
        var first = new UpdatePlace(game, user);
        first.Ready(PackageList.Read(first.New));
        first.Hold.Dispose();
        Play(game, user, new Cutter(0), () => new UpdateFiles(), newWorks: false);
        Assert.AreEqual("old", Starts(game, "end"));
        Assert.IsTrue(Has(game, Players));
        var after = new UpdatePlace(game, user);
        Assert.AreEqual(UpdateBar.Refused, after.Bar(NewTag, Repo, 0));
        Assert.AreEqual(UpdateBar.Refused, after.Offers(NewTag, Repo));
        Assert.AreEqual(UpdateBar.None, after.Bar("client-0000000c3", Repo, 0));
    }

    [Test]
    public void APackageThatIsNotNewerIsNotTaken()
    {
        var (game, user) = Fresh();
        File.WriteAllText(Path.Combine(game, PackageList.FileName), ListOf(OldTag, OldFiles, time: 1000));
        Unpacked(game);
        string list = Path.Combine(game, UpdatePlace.Folder, "new", PackageList.FileName);
        var place = new UpdatePlace(game, user);
        foreach (long time in new[] { 999, 1000 })
        {
            File.WriteAllText(list, ListOf(NewTag, NewFiles, time: time));
            Assert.IsNull(Assert.Throws<UpdateRefusedException>(() => place.Ready(PackageList.Read(place.New))).InTheWay);
        }
        File.WriteAllText(list, ListOf(NewTag, NewFiles, time: 1001));
        place.Ready(PackageList.Read(place.New));
        // while it waits the player unpacks a still newer version over the folder by hand
        Lay(game, OldFiles);
        File.WriteAllText(Path.Combine(game, PackageList.FileName), ListOf("client-0000000c3", OldFiles, time: 1002));
        Assert.AreEqual(UpdateStart.AsAlways, place.AtStart(1, DateTime.UtcNow));
        Assert.IsFalse(Directory.Exists(place.Work));
        Assert.AreEqual("old", Starts(game, "by hand"));
        place.Hold.Dispose();
    }

    [Test]
    public void AVersionThatEndsByItselfBeforeItsFirstPageGetsThreeStarts()
    {
        var (game, user) = Fresh();
        Unpacked(game);
        var first = new UpdatePlace(game, user);
        first.Ready(PackageList.Read(first.New));
        Assert.IsTrue(first.Send(7));       // the button
        first.Hold.Dispose();
        for (int i = 0; i < 3; i++)
        {
            if (i > 0)
            {
                var old = new UpdatePlace(game, user);
                Assert.AreEqual(UpdateStart.GoToNew, old.AtStart(1, DateTime.UtcNow));
                old.Hold.Dispose();
            }
            var next = new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user);
            next.AtStart(1, DateTime.UtcNow);
            next.NotYet();
            next.Hold.Dispose();
        }
        var after = new UpdatePlace(game, user);
        Assert.AreEqual(UpdateStart.WentBack, after.AtStart(1, DateTime.UtcNow));
        Assert.IsTrue(after.IsRefused(NewTag));
        Assert.AreEqual("old", Starts(game, "after three"));
        after.Hold.Dispose();
    }

    /// <summary>The new version was started and killed before its first page, and the player starts the game again at once.</summary>
    [Test]
    public void AVersionThatWasKilledCanBeStartedAgainWithoutADownload()
    {
        var (game, user) = Fresh();
        Unpacked(game);
        var place = new UpdatePlace(game, user);
        place.Ready(PackageList.Read(place.New));
        Assert.AreEqual(UpdateStart.GoToNew, place.AtStart(1, DateTime.UtcNow));
        Assert.AreEqual(UpdateStart.AsAlways, place.AtStart(1, DateTime.UtcNow));
        Assert.AreEqual(NewTag, place.Waiting);
        Assert.AreEqual(UpdateBar.None, place.MakeRoom(NewTag, DateTime.UtcNow, out bool waits));
        Assert.IsTrue(waits);
        Assert.IsTrue(place.Send(7));
        var next = new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user);
        Assert.AreEqual(7, next.SentBy);
        Assert.IsNull(next.Waiting);
        place.Hold.Dispose();
        next.Started();
        Assert.AreEqual(UpdateSwap.Done, next.Swap());
        Assert.AreEqual("new", Starts(game, "again"));
        next.Hold.Dispose();
    }

    [TestCase("ready", 0), TestCase("tried", 1), TestCase("started", 0)]
    public void AVersionThatWaitsMakesRoomForANewerOne(string step, int minutes)
    {
        const string Newer = "client-0000000c3";
        var (game, user) = Fresh();
        Unpacked(game);
        var place = new UpdatePlace(game, user);
        place.Ready(PackageList.Read(place.New));
        if (step != "ready") Assert.IsTrue(place.Send(7));
        if (step == "started") new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user).Started();
        if (step == "tried")
        {
            Assert.AreEqual(UpdateBar.OtherCopy, place.MakeRoom(Newer, DateTime.UtcNow, out _));       // the other client may be on its way
            Assert.IsTrue(Directory.Exists(place.New));
        }
        using (var other = new GameFolderHold(user, game))
        {
            Assert.IsTrue(other.Share());
            Assert.AreEqual(UpdateBar.OtherCopy, place.MakeRoom(Newer, DateTime.UtcNow.AddMinutes(minutes), out _));
            Assert.IsTrue(Directory.Exists(place.New));
        }
        Assert.AreEqual(UpdateBar.None, place.MakeRoom(Newer, DateTime.UtcNow.AddMinutes(minutes), out bool waits));
        Assert.IsFalse(waits);
        Assert.IsFalse(Directory.Exists(place.Work));
        Assert.AreEqual("old", Starts(game, "room made"));
        place.Hold.Dispose();
    }

    /// <summary>A client of the old version that was there before the files changed: the new version's folder is all the game there is.</summary>
    [Test]
    public void AHalfReplacedFolderIsNeverClearedAway()
    {
        var (game, user) = Fresh();
        File.WriteAllText(Path.Combine(game, PackageList.FileName), ListOf(OldTag, OldFiles, time: 1000));
        Unpacked(game);
        File.WriteAllText(Path.Combine(game, UpdatePlace.Folder, "new", PackageList.FileName), ListOf(NewTag, NewFiles, time: 1001));
        var first = new UpdatePlace(game, user);
        first.Ready(PackageList.Read(first.New));
        first.Hold.Dispose();
        var next = new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user) { Before = step => { if (step == "pack") throw new Cut(); } };
        next.Started();
        Assert.Throws<Cut>(() => next.Swap());
        next.Hold.Dispose();
        Assert.AreEqual("switch", Starts(game, "cut"));
        var old = new UpdatePlace(game, user);
        Assert.AreEqual(UpdateBar.None, old.MakeRoom("client-0000000c3", DateTime.UtcNow, out bool waits));
        Assert.IsTrue(waits);
        Assert.AreEqual(UpdateStart.GoToNew, old.AtStart(1, DateTime.UtcNow));
        Assert.AreEqual("switch", Starts(game, "after"));
        old.Hold.Dispose();
    }

    /// <summary>The small pack (tools/release/update_pack.py) reads them there.</summary>
    [Test]
    public void AStartInTheMiddleHasTheEnginesArguments()
    {
        var (game, user) = Fresh();
        Unpacked(game);
        var first = new UpdatePlace(game, user);
        first.Ready(PackageList.Read(first.New));
        first.Hold.Dispose();
        string note = Path.Combine(game, UpdatePlace.Folder, "engine-args");
        var next = new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user) { EngineArguments = ["--rendering-driver", "d3d12", "--log-file", "a b.txt"], Before = step => { if (step == "pack") throw new Cut(); } };
        next.Started();
        Assert.Throws<Cut>(() => next.Swap());
        next.Hold.Dispose();
        Assert.AreEqual("switch", Starts(game, "cut"));
        Assert.AreEqual("--rendering-driver\nd3d12\n--log-file\na b.txt", File.ReadAllText(note));
    }

    [Test]
    public void WhileAnotherClientRunsNothingIsReplaced()
    {
        var (game, user) = Fresh();
        Unpacked(game);
        using var other = new GameFolderHold(user, game);
        Assert.IsTrue(other.Share());
        var place = new UpdatePlace(game, user);
        Assert.AreEqual(UpdateBar.OtherCopy, place.Bar(NewTag, Repo, 0));
        place.Ready(PackageList.Read(place.New));
        Assert.AreEqual(UpdateStart.AsAlways, place.AtStart(1, DateTime.UtcNow));      // the old version runs a second time
        place.Hold.Dispose();
        var next = new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user);
        next.Started();
        Assert.AreEqual(UpdateSwap.OtherCopy, next.Swap());
        Assert.AreEqual("old", Starts(game, "held"));
        other.Dispose();
        Assert.AreEqual(UpdateSwap.Done, next.Swap());
        Assert.AreEqual("new", Starts(game, "free"));
    }

    /// <summary>The small file lies in each user's own folder; the game folder is the same one, by whatever path.</summary>
    [Test]
    public void AnotherUsersClientInTheSameFolderIsSeen()
    {
        if (!OperatingSystem.IsLinux()) return;
        var (game, user) = Fresh();
        Unpacked(game);
        string link = game + "-link";
        Directory.CreateSymbolicLink(link, game);
        using var other = new GameFolderHold(user + "2", link);
        var place = new UpdatePlace(game, user);
        Assert.IsTrue(other.Share());
        Assert.IsTrue(place.Hold.Share());
        Assert.AreEqual(UpdateBar.OtherCopy, place.Bar(NewTag, Repo, 0));
        place.Ready(PackageList.Read(place.New));
        place.Hold.Dispose();
        var next = new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user);
        next.Started();
        Assert.AreEqual(UpdateSwap.OtherCopy, next.Swap());
        Assert.AreEqual("old", Starts(game, "held"));
        Assert.IsTrue(next.Hold.Share());
        Assert.IsFalse(other.TakeAlone());
        other.Dispose();
        Assert.IsTrue(next.Hold.TakeAlone());
        Assert.IsFalse(other.Share());
        next.Hold.Dispose();
        Assert.AreEqual(UpdateSwap.Done, next.Swap());
        Assert.AreEqual("new", Starts(game, "free"));
        next.Hold.Dispose();
    }

    /// <summary>The other client is a process of its own here, and is killed.</summary>
    [Test]
    public void TheHoldOfAnotherProcessEndsWithIt()
    {
        if (!OperatingSystem.IsLinux()) return;
        var (game, user) = Fresh();
        using var hold = new GameFolderHold(user, game);
        using var other = System.Diagnostics.Process.Start("flock", ["--shared", "--no-fork", game, "sleep", "60"]);
        try
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => { bool alone = hold.TakeAlone(); hold.Dispose(); return !alone; }, 10000), "the other process is not seen");
            Assert.IsTrue(hold.Share());
        }
        finally { other.Kill(); other.WaitForExit(); }
        Assert.IsTrue(hold.TakeAlone());
    }

    /// <summary>A program that is being started has the lock too for a moment, until it runs.</summary>
    [Test]
    public void AHoldGivenBackIsFreeWhileProgramsAreStarted()
    {
        if (!OperatingSystem.IsLinux()) return;
        var (game, user) = Fresh();
        using var hold = new GameFolderHold(user, game);
        using var over = new CancellationTokenSource();
        var starts = Task.Run(() => { while (!over.IsCancellationRequested) System.Diagnostics.Process.Start("true").Dispose(); });
        int bad = 0;
        for (var time = System.Diagnostics.Stopwatch.StartNew(); time.ElapsedMilliseconds < 1500;)
        {
            if (!hold.TakeAlone()) bad++;
            hold.Dispose();
        }
        over.Cancel();
        starts.Wait();
        Assert.AreEqual(0, bad);
    }

    /// <summary>Windows' rule: a file another program holds is neither renamed nor replaced, nor is a folder with it.</summary>
    sealed class Held(string part) : UpdateFiles
    {
        public bool Free;
        void Look(string path) { if (!Free && (path.EndsWith(part) || Directory.Exists(path) && Directory.GetFiles(path, "*", SearchOption.AllDirectories).Any(f => f.EndsWith(part)))) throw new IOException("held"); }
        public override void Move(string from, string to) { Look(from); if (File.Exists(to)) Look(to); base.Move(from, to); }
        public override void MoveFolder(string from, string to) { Look(from); base.MoveFolder(from, to); }
    }

    [TestCase("game/MS2Godot.pck", "old"), TestCase("same.dll", "old"), TestCase("game/README.txt", "switch"), TestCase("my.txt", "switch"), TestCase("game/MS2Godot.x86_64", "switch")]
    public void AFileThatIsHeldIsLeftForLater(string part, string runs)
    {
        var (game, user) = Fresh();
        Unpacked(game);
        var first = new UpdatePlace(game, user);
        first.Ready(PackageList.Read(first.New));
        first.Hold.Dispose();
        var files = new Held(part.Replace('/', Path.DirectorySeparatorChar));
        var place = new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user, files);
        place.Started();
        Assert.AreEqual(UpdateSwap.Later, place.Swap());
        Assert.AreEqual(runs, Starts(game, "held"));
        files.Free = true;
        Assert.AreEqual(UpdateSwap.Done, place.Swap());
        place.Hold.Dispose();
        Assert.AreEqual("new", Starts(game, "free"));
    }

    [TestCase("ADDED.txt", "ADDED.txt"), TestCase("extra", "extra"), TestCase("data_x/more", "data_x/more"), TestCase("ADDED.txt/x", "ADDED.txt"), TestCase("extra/a.txt", "extra/a.txt")]
    public void APlayersFileInTheWayIsToldBeforeTheRestart(string mine, string told)
    {
        var (game, user) = Fresh();
        Lay(game, new() { [mine] = "mine", ["extra2/b.txt"] = "mine too" });
        Unpacked(game);
        var place = new UpdatePlace(game, user);
        Assert.AreEqual(told, Assert.Throws<UpdateRefusedException>(() => place.Ready(PackageList.Read(place.New))).InTheWay);
        Assert.IsNull(place.Waiting);
        File.Delete(Path.Combine(game, mine));
        if (Directory.Exists(Path.Combine(game, told))) Directory.Delete(Path.Combine(game, told));
        place.Ready(PackageList.Read(place.New));
        place.Hold.Dispose();
    }

    [Test]
    public void APlayersFileInTheWayStopsItBeforeAnythingIsTouched()
    {
        var (game, user) = Fresh();
        Unpacked(game);
        var first = new UpdatePlace(game, user);
        first.Ready(PackageList.Read(first.New));
        File.WriteAllText(Path.Combine(game, "ADDED.txt"), "mine");       // while it waits
        first.Hold.Dispose();
        var place = new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user);
        place.Started();
        Assert.AreEqual(UpdateSwap.Barred, place.Swap());
        Assert.AreEqual("ADDED.txt", place.InTheWay);
        Assert.AreEqual("old", Starts(game, "barred"));
        Assert.AreEqual("mine", File.ReadAllText(Path.Combine(game, "ADDED.txt")));
    }

    [Test]
    public void WithoutAListNothingIsOfferedAndNothingOfUnknownOriginGoes()
    {
        var (game, user) = Fresh(list: false);
        Assert.AreEqual(UpdateBar.NotAPackage, new UpdatePlace(game, user).Bar(NewTag, Repo, 0));
        Unpacked(game);
        var first = new UpdatePlace(game, user);
        first.Ready(PackageList.Read(first.New));
        first.Hold.Dispose();
        Play(game, user, new Cutter(0), () => new UpdateFiles());
        Assert.AreEqual("new", Starts(game, "end"));
        Assert.IsTrue(Has(game, Players));
        Assert.IsTrue(Has(game, OldFiles.Where(f => !NewFiles.ContainsKey(f.Key) && f.Key != "dropped/changed.txt").ToDictionary()));
    }

    [Test]
    public void APackageOfAnotherMakerIsNotUpdated()
    {
        var (game, user) = Fresh();
        var place = new UpdatePlace(game, user);
        Assert.AreEqual(UpdateBar.None, place.Bar(NewTag, Repo, 0));
        Assert.AreEqual(UpdateBar.NotAPackage, place.Bar(NewTag, "other/game", 0));
        Assert.AreEqual(UpdateBar.NoRoom, place.Bar(NewTag, Repo, long.MaxValue));
        File.WriteAllText(Path.Combine(game, PackageList.FileName), ListOf(OldTag, OldFiles, repository: null));
        Assert.AreEqual(UpdateBar.NotAPackage, place.Bar(NewTag, Repo, 0));
    }

    [Test]
    public void TheBannerMayAskWhileTheWorkerLooksAtTheFolder()
    {
        var (game, user) = Fresh();
        var place = new UpdatePlace(game, user);
        var before = Directory.GetFileSystemEntries(game).OrderBy(f => f).ToArray();
        using var stop = new CancellationTokenSource();
        var asks = Task.Run(() => { while (!stop.IsCancellationRequested) if (place.Offers(NewTag, Repo) != UpdateBar.None) return false; return true; });
        for (int i = 0; i < 300; i++) Assert.AreEqual(UpdateBar.None, place.Bar(NewTag, Repo, 0));
        stop.Cancel();
        Assert.IsTrue(asks.Result);
        Assert.AreEqual(before, Directory.GetFileSystemEntries(game).OrderBy(f => f).ToArray());
        Assert.AreEqual(UpdateBar.NotAPackage, place.Offers(NewTag, "other/game"));
    }

    /// <summary>The player starts the game while the new version puts itself in place: that start waits, and then begins again with whole files.</summary>
    [TestCase("pack", "switch"), TestCase("folder extra", "switch"), TestCase("", "new")]
    public void AStartWhileTheFilesAreReplacedWaitsAndBeginsAgain(string end, string runs)
    {
        var (game, user) = Fresh();
        Unpacked(game);
        var first = new UpdatePlace(game, user);
        first.Ready(PackageList.Read(first.New));
        first.Hold.Dispose();
        using ManualResetEventSlim halfway = new(), on = new();
        var next = new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user) { Before = step => { if (step == "file ADDED.txt") { halfway.Set(); on.Wait(10000); } if (step == end) throw new Cut(); } };
        next.Started();
        var swap = Task.Run(() => { try { next.Swap(); } catch (Cut) { } });
        Assert.IsTrue(halfway.Wait(10000));
        var second = new UpdatePlace(game, user);
        var started = DateTime.UtcNow.AddHours(1);       // so only the waiting tells
        var start = Task.Run(() => second.AtStart(1, DateTime.UtcNow, since: started));
        Assert.IsFalse(start.Wait(400), "it did not wait");
        on.Set();
        Assert.AreEqual(UpdateStart.Again, start.Result);
        swap.Wait();
        second.Hold.Dispose();
        Assert.AreEqual(runs, Starts(game, "waited"));
        next.Hold.Dispose();
    }

    [Test]
    public void AStartJustBeforeTheFilesWereReplacedBeginsAgainOnce()
    {
        var (game, user) = Fresh();
        Unpacked(game);
        var first = new UpdatePlace(game, user);
        first.Ready(PackageList.Read(first.New));
        first.Hold.Dispose();
        var before = DateTime.UtcNow.AddSeconds(-1);
        var next = new UpdatePlace(Path.Combine(game, UpdatePlace.Folder, "new"), user);
        next.Started();
        Assert.AreEqual(UpdateSwap.Done, next.Swap());
        var place = new UpdatePlace(game, user);
        Assert.AreEqual(UpdateStart.Again, place.AtStart(1, DateTime.UtcNow, since: before));      // beside the new version, which still runs
        next.Hold.Dispose();
        Assert.AreEqual(UpdateStart.Again, place.AtStart(1, DateTime.UtcNow, since: before));
        Assert.AreEqual(UpdateStart.AsAlways, place.AtStart(1, DateTime.UtcNow, since: DateTime.UtcNow.AddSeconds(1)));
        Assert.IsFalse(Directory.Exists(place.Work));
        place.Hold.Dispose();
    }

    [Test]
    public void AStartWithATicketRunsAsItIs()
    {
        var (game, user) = Fresh();
        Unpacked(game);
        var place = new UpdatePlace(game, user);
        place.Ready(PackageList.Read(place.New));
        Assert.AreEqual(UpdateStart.AsAlways, place.AtStart(1, DateTime.UtcNow, mayGo: false));
        Assert.AreEqual(NewTag, place.Waiting);
        Assert.AreEqual(UpdateStart.GoToNew, place.AtStart(1, DateTime.UtcNow));
        Assert.AreEqual(UpdateStart.AsAlways, place.AtStart(1, DateTime.UtcNow));      // it may still be on its way
        Assert.AreEqual(UpdateStart.WentBack, place.AtStart(1, DateTime.UtcNow.AddMinutes(2)));
    }

    [Test]
    public void ALinkedProgramFolderIsLeftAlone()
    {
        if (OperatingSystem.IsWindows()) return;     // links need a right there
        var (game, user) = Fresh();
        Directory.Move(Path.Combine(game, "data_x"), Path.Combine(root, "elsewhere"));
        Directory.CreateSymbolicLink(Path.Combine(game, "data_x"), Path.Combine(root, "elsewhere"));
        Assert.AreEqual(UpdateBar.Link, new UpdatePlace(game, user).Bar(NewTag, Repo, 0));
    }

    [Test]
    public void AFileMarkedReadOnlyIsReplacedAndDeleted()
    {
        var (game, user) = Fresh();
        Unpacked(game);
        var first = new UpdatePlace(game, user);
        first.Ready(PackageList.Read(first.New));
        first.Hold.Dispose();
        foreach (string f in new[] { "MS2Godot.x86_64", "README.txt", "GONE.txt", "data_x/MS2Godot.dll" }) new FileInfo(Path.Combine(game, f)).IsReadOnly = true;
        var cut = new Cutter(0);
        Play(game, user, cut, () => new UpdateFiles());
        AssertUpdated(game, cut);
    }

    [Test]
    public void AFolderInTheUpdatesOwnIsKnown()
    {
        string g = Path.Combine(root, "g"), w = Path.Combine(g, UpdatePlace.Folder);
        Assert.IsTrue(UpdatePlace.IsIn(w, w) && UpdatePlace.IsIn(w, w + Path.DirectorySeparatorChar) && UpdatePlace.IsIn(w, Path.Combine(w, "new")));
        Assert.IsFalse(UpdatePlace.IsIn(w, g) || UpdatePlace.IsIn(w, w + "2") || UpdatePlace.IsIn(w, root));
    }

    [Test]
    public void TheGameFolderOfANewVersionIsTheOneItGoesTo()
    {
        string game = Path.Combine(root, "g");
        Assert.AreEqual(game, UpdatePlace.GameFolderOf(game));
        Assert.AreEqual(game, UpdatePlace.GameFolderOf(Path.Combine(game, UpdatePlace.Folder, "new")));
        Assert.AreEqual(Path.Combine(game, "new"), UpdatePlace.GameFolderOf(Path.Combine(game, "new")));
    }
}
