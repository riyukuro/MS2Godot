using System.Buffers.Binary;
using System.Text;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The check of a server pack's models: every model of the game passes it, and a file with changed bytes is refused or read,
/// with no other end, no loop without one and no memory that the file's size does not explain.</summary>
[DataFixture]
public class ModelCheckTests
{
    static List<(string Archive, string Name)> Models(string dir, PackSet packs) =>
        PackIndex.Archives(dir).Where(a => a.StartsWith("Resource/", StringComparison.OrdinalIgnoreCase))
            .SelectMany(a => packs.List(a).Where(ServerPackRules.IsModel).Select(n => (a, n))).ToList();

    static readonly ParallelOptions Eight = new() { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount) };

    // props of the map editor of another version, which no map has and the client can not read either
    const string Unreadable = "triggerslibrary/gamebryodata/generic/props/";

    [Test, GameData]
    public void The_games_own_models_pass() => Pass(20);

    [Test, GameData, Explicit("every model: about 20 s")]
    public void Every_model_of_the_game_passes() => Pass(1);

    /// <summary>A map's grids are laid over all of its models: a point far out would make them without an end. A point that is no
    /// number is dropped by the reader itself, with its triangles.</summary>
    [Test, GameData]
    public void A_model_with_a_point_far_outside_is_refused([Values(-1e30f, 2_000_000f)] float far)
    {
        string dir = DataSets.Dir();
        var spec = new NifSpec(NifEnv.NifXml());
        using var packs = new PackSet(dir);
        int tried = 0;
        foreach (var (archive, name) in Models(dir, packs).Where(f => f.Name.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)
            && !f.Name.Contains(Unreadable, StringComparison.OrdinalIgnoreCase)))
        {
            byte[] b = packs.Read(archive, name);
            if (ModelData.Load(NifFile.Load(spec, b)).Meshes.FirstOrDefault(m => !m.Skinned && m.Positions is { Length: >= 9 } && m.Positions.Take(3).All(v => v != 0)) is not { } mesh) continue;
            byte[] points = System.Runtime.InteropServices.MemoryMarshal.AsBytes(mesh.Positions.AsSpan(0, 9)).ToArray();
            if (b.AsSpan().IndexOf(points) < 0) continue;
            ModelCheck.Check(spec, name, b);
            // a morphing mesh has its points twice in the file
            for (int at; (at = b.AsSpan().IndexOf(points)) >= 0;) BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at), far);
            Assert.That(() => ModelCheck.Check(spec, name, b), Throws.TypeOf<InvalidDataException>().With.Message.Contains("from its origin"), name);
            if (++tried == 3) return;
        }
        Assert.Fail($"{tried} models with a point to move");
    }

    static void Pass(int every)
    {
        string dir = DataSets.Dir();
        var spec = new NifSpec(NifEnv.NifXml());
        using var packs = new PackSet(dir);
        var files = Models(dir, packs).Where((_, i) => i % every == 0).ToList();
        Assert.That(files, Has.Count.GreaterThan(60_000 / every));
        var refused = new List<string>();
        Parallel.ForEach(files, Eight, f =>
        {
            try { ServerPackRules.CheckContent(f.Name, packs.Read(f.Archive, f.Name), spec); }
            catch (ServerPackException e) { lock (refused) refused.Add(e.Message); }
        });
        foreach (string r in refused) TestContext.Out.WriteLine(r);
        Assert.That(refused.Where(r => !r.Contains(Unreadable, StringComparison.OrdinalIgnoreCase)), Is.Empty);
        Assert.That(refused, every == 1 ? Has.Count.EqualTo(9) : Has.Count.LessThan(10));
    }

    [Test, GameData]
    public void A_damaged_model_is_refused_or_read()
    {
        string dir = DataSets.Dir();
        var spec = new NifSpec(NifEnv.NifXml());
        using var packs = new PackSet(dir);
        var files = Models(dir, packs).Where((_, i) => i % 150 == 7).ToList();
        int read = 0, refused = 0;
        var bad = new List<string>();
        Parallel.ForEach(files, Eight, f =>
        {
            byte[] whole = packs.Read(f.Archive, f.Name);
            for (int seed = 0; seed < 8; seed++)
            {
                byte[] b = Damaged.Copy(whole, seed);
                long before = GC.GetAllocatedBytesForCurrentThread(); // alloc-window: one read against a limit of megabytes
                try
                {
                    ModelCheck.Check(spec, f.Name, b);
                    Interlocked.Increment(ref read);
                }
                catch (InvalidDataException e)
                {
                    Interlocked.Increment(ref refused);
                    if (e.InnerException is { } inner && !NifFile.Damaged(inner)) lock (bad) bad.Add($"{f.Name} {seed}: {inner}");
                }
                long made = GC.GetAllocatedBytesForCurrentThread() - before; // alloc-window: one read against a limit of megabytes
                if (made > 40L * (whole.Length + (1 << 20))) lock (bad) bad.Add($"{f.Name} {seed}: {made} bytes made of {whole.Length}");
            }
        });
        TestContext.Out.WriteLine($"{files.Count} files: {read} copies read, {refused} refused");
        Assert.That(bad, Is.Empty);
        Assert.That(refused, Is.GreaterThan(files.Count * 2));
        Assert.That(read, Is.GreaterThan(files.Count * 2));
    }

    static void Check(byte[] b) => ServerPackRules.CheckContent("a.nif", b, new NifSpec(NifEnv.NifXml()));

    [Test]
    public void The_text_keys_of_a_sequence_are_limited()
    {
        KfAnimation Keys(int n) => new() { Duration = 1, TextKeys = Enumerable.Repeat((0.5, "p0"), n).ToList() };
        var met = new ModelCheck.Met();
        ModelCheck.Clip(Keys(ModelCheck.MaxTextKeys), ref met);
        Assert.That(met.TextKeys, Is.EqualTo(ModelCheck.MaxTextKeys));
        Assert.That(() => ModelCheck.Clip(Keys(ModelCheck.MaxTextKeys + 1), ref met), Throws.TypeOf<InvalidDataException>().With.Message.Contains("text keys"));
    }

    /// <summary>The deepest model that is let in is read on a stack half as large as the smallest one a system gives a thread of the game.</summary>
    [Test]
    public void The_deepest_model_needs_little_stack()
    {
        NifEnv.NifXml();  // skips here when there is none, not inside the thread
        byte[] b = PackFolder.Nodes(NifGraph.MaxDepth, i => i + 1 < NifGraph.MaxDepth ? [i + 1] : []);
        Exception fault = null;
        var t = new Thread(() => { try { Check(b); } catch (Exception e) { fault = e; } }, 512 << 10);
        t.Start();
        t.Join();
        Assert.That(fault, Is.Null);
    }

    [Test]
    public void Blocks_that_hold_each_other_without_end_are_refused()
    {
        NifEnv.NifXml();  // skips here when there is none, not inside the assertion
        void Refused(byte[] b, string why) => Assert.That(() => Check(b), Throws.TypeOf<ServerPackException>().With.Message.Contains(why));
        Refused(PackFolder.Nodes(NifGraph.MaxDepth + 1, i => i < NifGraph.MaxDepth ? [i + 1] : []), "129 deep");
        Refused(PackFolder.Nodes(200_000 / 82, i => i + 1 < 200_000 / 82 ? [i + 1] : []), "deep");
        Refused(PackFolder.Nodes(3, i => [(i + 1) % 3]), "holds itself");
        Refused(PackFolder.Nodes(2, i => i == 0 ? [1] : [1]), "holds itself");
        Refused(PackFolder.Nodes(60, i => i < 59 ? [i + 1, i + 1] : []), "blocks and");
        Refused(PackFolder.Nodes(2, i => i == 0 ? [2] : []), "names block 2 of 2");
        Refused(PackFolder.Nodes(2, i => i == 0 ? [-2] : []), "names block -2 of 2");
        Check(PackFolder.Nodes(2, i => i == 0 ? [1, -1] : []));
    }

    [Test]
    public void A_count_larger_than_the_file_takes_no_memory()
    {
        byte[] b = PackFolder.Nodes(1, _ => []);
        var spec = new NifSpec(NifEnv.NifXml());
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(b.Length - 16), 0x1fffffff);        // the children
        void Read() { try { ModelCheck.Check(spec, "a.nif", b); } catch (InvalidDataException) { return; } Assert.Fail("it was read"); }
        Read();
        Assert.That(Alloc.Least(Read), Is.LessThan(100_000));
    }

    /// <summary>What a chain of references costs, counted by hand.</summary>
    [Test]
    public void The_cost_of_references_is_every_way_down()
    {
        var g = new NifGraph();
        g.Of(4);
        // 0 holds 1 twice and 2; 1 holds 3, 2 holds 3
        foreach (var (block, held) in ((int, int)[])[(0, 1), (0, 1), (0, 2), (1, 3), (2, 3), (3, -1)]) { g.At(block); g.Ref(held); }
        Assert.That(g.Check([(0, 1), (0, 10), (0, 100), (0, 1000)]), Is.EqualTo(new NifGraph.Cost(3, 1 + 2 + 1 + 3, 1 + 20 + 100 + 3000)));
        Assert.That(() => g.Of(NifGraph.MaxFileBlocks + 1), Throws.TypeOf<InvalidDataException>());
    }
}
