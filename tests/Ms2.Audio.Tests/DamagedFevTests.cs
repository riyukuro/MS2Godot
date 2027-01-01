using System.Text;
using Ms2.Audio;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// A damaged sound project: a negative chunk size, name length or point count moved the reader back, so the parse read the
/// same bytes for ever. Each size is refused before it is used. The project here is a small whole one, damaged one size at a
/// time.
/// </summary>
public class DamagedFevTests
{
    /// <summary>A project file in pieces; every size it writes is remembered by name, for the damage.</summary>
    sealed class Project
    {
        readonly MemoryStream o = new();
        public readonly Dictionary<string, int> At = new();
        public Project I(int v, string name = null)
        {
            if (name != null) At[name] = (int)o.Position;
            o.Write(BitConverter.GetBytes(v));
            return this;
        }
        public Project S(int v) { o.Write(BitConverter.GetBytes((ushort)v)); return this; }
        public Project Raw(string s) { o.Write(Encoding.ASCII.GetBytes(s)); return this; }
        public Project Zero(int n) { o.Write(new byte[n]); return this; }
        /// <summary>A length (with its closing zero) and the text.</summary>
        public Project Text(string s, string name) => I(s.Length + 1, name).Raw(s + "\0");
        public Project Chunk(string tag, Project body)
        {
            Raw(tag); I((int)body.o.Length, tag);
            foreach (var (k, v) in body.At) At[k] = v + (int)o.Position;
            o.Write(body.o.ToArray());
            if ((o.Length & 1) != 0) o.WriteByte(0);
            return this;
        }
        public byte[] Bytes => o.ToArray();
    }

    static readonly string[] Strings = ["group", "event", "(distance)", "def"];

    /// <summary>What a test puts into the whole project: another string table, more events in front of its own, this many sound definitions, how
    /// many of the first play at once, bytes behind the music, and the definitions the project says it has.</summary>
    sealed record More(Project Strings = null, int Events = 0, Action<Project> Event = null, int Defs = 1, int Spawned = 0, Action<Project> End = null, int? Objects = null);

    static Project Names(params string[] all)
    {
        var strr = new Project().I(all.Length, "strings");
        for (int i = 0, at = 0; i < all.Length; at += all[i++].Length + 1) strr.I(at);
        foreach (var s in all) strr.Raw(s + "\0");
        return strr;
    }

    static Project Whole(More more = null)
    {
        more ??= new More();
        var strr = more.Strings ?? Names(Strings);

        var lgcy = new Project().Zero(8).Text("proj", "project name").I(1, "banks").I(1, "bank languages")
            .Zero(8).Zero(8).I(-1).Text("bank", "bank name");
        // the category tree: a master with one child
        lgcy.Text("master", "category name").Zero(16).I(1, "sub categories").Text("sfx", "sub category name").Zero(16).I(0);
        // one group with one user property of each kind, and one layered 3D event
        lgcy.I(1, "top groups").I(0)
            .I(2, "properties").Text("a", "property name").I(0).I(5).Text("b", "second property name").I(2).Text("text", "property text")
            .I(0, "sub groups").I(1 + more.Events, "events");
        for (int i = 0; i < more.Events; i++) more.Event(lgcy);
        lgcy.I(8).I(1).Zero(0x34 - 8).I(0x10 | 0x04000000).Zero(0xa8 - 0x38);
        lgcy.I(1, "layers").I(0).I(1 << 16).I(1 | 0 << 16);
        return Finish(strr, lgcy, more);
    }

    static Project Finish(Project strr, Project lgcy, More more)
    {
        // the layer's 10 bytes are u32 flags, u16 parameter, u16 sounds, u16 envelopes: written above as flags, (0, 1), then the
        // envelope count with the first half of the sound; the 58 byte sound ends the odd halves
        lgcy.Zero(56);
        lgcy.I(-1).I(0).I(0).I(0xc).I(0).I(1, "points").I(0).Zero(8);
        lgcy.I(1, "parameters").I(2).I(0).I(0).I(BitConverter.SingleToInt32Bits(100f)).Zero(16);
        lgcy.I(0, "event properties").I(1, "categories").Text("master/sfx", "event category");
        // the sound definitions' one property record, then the definitions: silent ones
        lgcy.I(1).Zero(12).I(more.Spawned).Zero(SoundProperties.Size - 16);
        lgcy.I(more.Defs);
        for (int i = 0; i < more.Defs; i++) lgcy.I(3).I(0).I(1).I(2).I(100);
        // the music: one segment with its sound bank (these sizes count their own 8 byte heads)
        lgcy.I(56).Raw("comp").I(48).Raw("sgms").I(40).Raw("sgmd").I(1).I(1).Raw("smp ").Text("segment", "segment bank name").I(0).I(0);
        more.End?.Invoke(lgcy);

        var p = new Project().Raw("RIFF").I(0).Raw("FEV ").Raw("FMT ").I(4).I(0).Raw("LIST").I(0).Raw("PROJ");
        p.Chunk("OBCT", new Project().I(1, "objects").I(17).I(more.Objects ?? more.Defs));
        p.Chunk("LANG", new Project().I(1, "languages").Text("Korea", "language name").I(0));
        p.Chunk("EPRP", new Project().I(1, "envelope points").I(0).I(BitConverter.SingleToInt32Bits(0.5f)).I(0));
        p.Chunk("LGCY", lgcy);
        p.Chunk("STRR", strr);
        return p;
    }

    static string[] Sizes => Whole().At.Keys.ToArray();

    /// <summary>Loads on its own thread: a loop that never ends fails the test instead of stopping the run.</summary>
    static (FevProject Fev, Exception Error) Load(byte[] bytes)
    {
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"damaged-{Guid.NewGuid():N}.fev");
        File.WriteAllBytes(path, bytes);
        try
        {
            FevProject fev = null; Exception err = null;
            var t = new Thread(() => { try { fev = FevProject.Load(path); } catch (Exception e) { err = e; } }) { IsBackground = true };
            t.Start();
            Assert.That(t.Join(TimeSpan.FromSeconds(10)), Is.True, "the parse did not end");
            return (fev, err);
        }
        finally { File.Delete(path); }
    }

    [Test]
    public void TheWholeProjectIsRead()
    {
        var (fev, err) = Load(Whole().Bytes);
        Assert.That(err, Is.Null);
        var ev = fev.AllEvents.Single();
        Assert.Multiple(() =>
        {
            Assert.That(ev.Name, Is.EqualTo("event"));
            Assert.That(ev.Group, Is.EqualTo("proj/group"));
            Assert.That(ev.Category, Is.EqualTo("master/sfx"));
            Assert.That(ev.Rolloff, Is.Not.Null);
        });
    }

    /// <summary>Every size of the project, damaged: negative ones (among them those that step back exactly onto the same
    /// chunk or record) and one too large for the file.</summary>
    [Test]
    public void ABadSizeIsRefused([ValueSource(nameof(Sizes))] string size,
        [Values(-1, -4, -8, -9, -24, int.MinValue, int.MaxValue, 0x00ffffff)] int value)
    {
        var p = Whole();
        var b = p.Bytes;
        BitConverter.GetBytes(value).CopyTo(b, p.At[size]);
        var (fev, err) = Load(b);
        Assert.That(fev, Is.Null, "a damaged project is not used");
        Assert.That(err, Is.InstanceOf<InvalidDataException>());
        Assert.That(err.Message, Does.StartWith("FEV: bad size"));
    }

    /// <summary>The length of these texts counts their closing zero, so there is none of 0.</summary>
    [TestCase("project name")]
    [TestCase("bank name")]
    [TestCase("segment bank name")]
    public void ANameWithNoLengthIsRefused(string size)
    {
        var p = Whole();
        var b = p.Bytes;
        BitConverter.GetBytes(0).CopyTo(b, p.At[size]);
        var (fev, err) = Load(b);
        Assert.That(fev, Is.Null, "a damaged project is not used");
        Assert.That(err, Is.InstanceOf<InvalidDataException>());
        Assert.That(err.Message, Is.EqualTo($"FEV: bad size 0 at {p.At[size]}"));
    }

    /// <summary>Groups nested without an end: refused, as no catch stops a thread that is out of stack.</summary>
    [Test]
    public void EndlessNestingIsRefused()
    {
        var p = Whole();
        var b = p.Bytes;
        int at = p.At["top groups"] + 4;
        var o = new MemoryStream(); var w = new BinaryWriter(o);
        for (int i = 0; i < 200_000; i++) { w.Write(0); w.Write(0); w.Write(1); w.Write(0); }
        var deep = b[..at].Concat(o.ToArray()).Concat(b[at..]).ToArray();
        BitConverter.GetBytes(BitConverter.ToInt32(b, p.At["LGCY"]) + (int)o.Length).CopyTo(deep, p.At["LGCY"]);
        var (_, err) = Load(deep);
        Assert.That(err, Is.InstanceOf<InvalidDataException>());
        Assert.That(err.Message, Does.Contain("nested"));
    }

    /// <summary>An event of one sound of the first definition.</summary>
    static void Simple(Project o) => o.I(0x10).I(1).Zero(0xa8 - 8).I(0).I(0).Zero(50).I(0).I(0);

    /// <summary>An event of one layer with this many sounds, each of the next definition.</summary>
    static void Layered(Project o, int sounds)
    {
        o.I(8).I(1).Zero(0xa8 - 8).I(1).I(0).S(0).S(sounds).S(0);
        for (int i = 0; i < sounds; i++) o.I(i).Zero(54);
        o.I(0).I(0).I(0);
    }

    static void Refused(More more, string why)
    {
        var (fev, err) = Load(Whole(more).Bytes);
        Assert.That(fev, Is.Null, "the project is not used");
        Assert.That(err, Is.InstanceOf<InvalidDataException>());
        Assert.That(err.Message, Does.Contain(why));
    }

    /// <summary>Texts that share their bytes: a table of n places in one run of n characters would make n times n of them.</summary>
    [Test]
    public void TextsLaidOverEachOtherAreRefused()
    {
        const int n = 20_000;
        var strr = new Project().I(n);
        for (int i = 0; i < n; i++) strr.I(i);
        Refused(new More(strr.Raw(new string('a', n) + "\0")), "texts laid over each other");
    }

    /// <summary>Groups in groups, each path the one before with one more long name.</summary>
    [Test]
    public void ALongGroupPathIsRefused()
    {
        // the project's own group gets the long name, too long with the project's in front
        Refused(new More(Names([new string('g', FevProject.MaxGroupPath - 4), .. Strings[1..]])), "a group path");
        var (fev, err) = Load(Whole(new More(Names([new string('g', FevProject.MaxGroupPath - 5), .. Strings[1..]]))).Bytes);
        Assert.That(err, Is.Null);
        Assert.That(fev.ProjectCost.GroupPath, Is.EqualTo(FevProject.MaxGroupPath));
    }

    [Test]
    public void ManyEventsOfOneNameAreRefused()
    {
        var (fev, err) = Load(Whole(new More(Events: FevProject.MaxSameName - 1, Event: Simple)).Bytes);
        Assert.That(err, Is.Null);
        Assert.That(fev.EventsInGroup("proj/group"), Has.Count.EqualTo(FevProject.MaxSameName));
        Refused(new More(Events: FevProject.MaxSameName, Event: Simple), "events of one name");
    }

    [Test]
    public void AnEventOfManySoundsIsRefused()
    {
        const int most = FevProject.MaxEventDefs;
        var (fev, err) = Load(Whole(new More(Events: 1, Event: o => Layered(o, most), Defs: most + 1)).Bytes);
        Assert.That(err, Is.Null);
        Assert.That(fev.ProjectCost.EventDefs, Is.EqualTo(most));
        Refused(new More(Events: 1, Event: o => Layered(o, most + 1), Defs: most + 1), "an event of more than");
    }

    /// <summary>Many places that point at one long table of definitions, which is wrong only at its end.</summary>
    [Test]
    public void AnEndlessSearchForTheDefinitionsIsRefused() => Refused(new More(Objects: 4000, End: o =>
    {
        const int places = 200;
        for (int n = places; n > 0; n--) o.I(n).Zero(SoundProperties.Size - 4);
        // the last place counts one record: its table stands a record's length behind it
        o.Zero(4).I(4000);
        for (int i = 0; i < 3999; i++) o.I(3).I(0).I(0);
        o.I(-1).I(0).I(0);
    }), "no end to the search");

    [TestCase(0, 1)]
    [TestCase(3, 3)]
    [TestCase(int.MaxValue, FevProject.MaxSpawned)]
    public void ADefinitionPlaysAFewSoundsAtOnce(int written, int read)
    {
        var (fev, err) = Load(Whole(new More(Spawned: written, Events: 1, Event: Simple)).Bytes);
        Assert.That(err, Is.Null);
        Assert.That(fev.Defs[0].Properties.MaxSpawned, Is.EqualTo(read));
    }

    /// <summary>A name of the music that would run on into the next chunk of the file.</summary>
    [Test]
    public void ASegmentsBankNameEndsInItsChunk()
    {
        var p = Whole();
        var b = p.Bytes;
        BitConverter.GetBytes(40).CopyTo(b, p.At["segment bank name"]);
        var (fev, err) = Load(b);
        Assert.That(fev, Is.Null);
        Assert.That(err.Message, Is.EqualTo($"FEV: bad size 40 at {p.At["segment bank name"]}"));
    }
}

/// <summary>The game's own sound project against the limits of its reader, and copies of it with changed bytes.</summary>
[DataFixture]
public class DamagedGameFevTests
{
    static string File() => Path.Combine(DataSets.Dir(), "Sound", "MS2Sound.fev");

    [Test, GameData]
    public void The_games_project_is_far_from_every_limit()
    {
        var c = FevProject.Load(File()).ProjectCost;
        TestContext.Out.WriteLine(c);
        Assert.Multiple(() =>
        {
            Assert.That(c.Texts, Is.GreaterThan(0).And.LessThan(FevProject.MaxTexts / 4.0));
            Assert.That(c.GroupPath, Is.GreaterThan(0).And.LessThan(FevProject.MaxGroupPath / 4));
            Assert.That(c.SameName, Is.GreaterThan(0).And.LessThan(FevProject.MaxSameName / 4));
            Assert.That(c.EventDefs, Is.GreaterThan(0).And.LessThan(FevProject.MaxEventDefs / 4));
            Assert.That(c.DefSearch, Is.GreaterThan(0).And.LessThan(FevProject.MaxDefSearch / 4.0));
            Assert.That(c.Spawned, Is.GreaterThan(0).And.LessThanOrEqualTo(FevProject.MaxSpawned / 4));
        });
    }

    /// <summary>Loaded or refused with an exception, in a time and a memory that the file's size explains.</summary>
    [Test, GameData]
    public void A_damaged_project_is_refused_or_read()
    {
        byte[] whole = System.IO.File.ReadAllBytes(File());
        string dir = Path.Combine(Path.GetTempPath(), "ms2-fev-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var bad = new List<string>();
        int read = 0, refused = 0, next = -1;
        long most = 0;
        double longest = 0;
        void Run()
        {
            for (int seed; (seed = Interlocked.Increment(ref next)) < 160;)
            {
                string path = Path.Combine(dir, seed + ".fev");
                System.IO.File.WriteAllBytes(path, Damaged.Copy(whole, seed));
                long before = GC.GetAllocatedBytesForCurrentThread(), from = System.Diagnostics.Stopwatch.GetTimestamp(); // alloc-window: one read against a limit of megabytes
                try { FevProject.Load(path); Interlocked.Increment(ref read); }
                catch (Exception e) when (e is not OutOfMemoryException) { Interlocked.Increment(ref refused); }
                catch (OutOfMemoryException) { lock (bad) bad.Add($"{seed}: out of memory"); }
                long made = GC.GetAllocatedBytesForCurrentThread() - before; // alloc-window: one read against a limit of megabytes
                double took = System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalSeconds;
                System.IO.File.Delete(path);
                lock (bad)
                {
                    (most, longest) = (Math.Max(most, made), Math.Max(longest, took));
                    if (made > 20L * whole.Length) bad.Add($"{seed}: {made} bytes made");
                }
            }
        }
        try
        {
            // an endless loop fails the test instead of stopping the run
            var threads = Enumerable.Range(0, Math.Min(6, Environment.ProcessorCount)).Select(_ => new Thread(Run) { IsBackground = true }).ToList();
            threads.ForEach(t => t.Start());
            var end = DateTime.UtcNow.AddMinutes(3);
            foreach (var t in threads) Assert.That(t.Join(TimeSpan.FromSeconds(Math.Max(1, (end - DateTime.UtcNow).TotalSeconds))), Is.True, $"a copy up to {next} did not end");
        }
        finally { Directory.Delete(dir, true); }
        TestContext.Out.WriteLine($"{read} copies read, {refused} refused; at most {most >> 20} MB made and {longest:0.00} s");
        Assert.That(bad, Is.Empty);
        Assert.That(refused, Is.GreaterThan(10));
        Assert.That(read, Is.GreaterThan(10));
    }
}
