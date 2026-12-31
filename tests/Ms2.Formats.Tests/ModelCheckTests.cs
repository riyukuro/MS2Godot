using System.Buffers.Binary;
using System.Text;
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

    [Test, GameData]
    public void The_games_own_models_pass() => Pass(20);

    [Test, GameData, Explicit("every model: about 20 s")]
    public void Every_model_of_the_game_passes() => Pass(1);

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
        // props of the map editor of another version, which no map has and the client can not read either
        Assert.That(refused.Where(r => !r.Contains("triggerslibrary/gamebryodata/generic/props/", StringComparison.OrdinalIgnoreCase)), Is.Empty);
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
                long before = GC.GetAllocatedBytesForCurrentThread();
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
                long made = GC.GetAllocatedBytesForCurrentThread() - before;
                if (made > 40L * (whole.Length + (1 << 20))) lock (bad) bad.Add($"{f.Name} {seed}: {made} bytes made of {whole.Length}");
            }
        });
        TestContext.Out.WriteLine($"{files.Count} files: {read} copies read, {refused} refused");
        Assert.That(bad, Is.Empty);
        Assert.That(refused, Is.GreaterThan(files.Count * 2));
        Assert.That(read, Is.GreaterThan(files.Count * 2));
    }

    /// <summary>A model of nodes; each holds the ones named.</summary>
    static byte[] Nodes(int count, Func<int, int[]> children)
    {
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        w.Write(Encoding.ASCII.GetBytes("Gamebryo File Format, Version 20.6.5.0\n"));
        w.Write(0x14060500u);
        w.Write((byte)1);
        w.Write(0u);
        w.Write(count);
        w.Write((ushort)1);
        w.Write(6);
        w.Write(Encoding.ASCII.GetBytes("NiNode"));
        for (int i = 0; i < count; i++) w.Write((ushort)0);
        for (int i = 0; i < count; i++) w.Write(82 + 4 * children(i).Length);
        w.Write(1);
        w.Write(4);
        w.Write(4);
        w.Write(Encoding.ASCII.GetBytes("node"));
        w.Write(0);
        for (int i = 0; i < count; i++)
        {
            w.Write(0);                                 // name
            w.Write(0);                                 // extra data
            w.Write(-1);                                // controller
            w.Write((ushort)14);
            for (int k = 0; k < 3; k++) w.Write(0f);
            for (int k = 0; k < 9; k++) w.Write(k % 4 == 0 ? 1f : 0f);
            w.Write(1f);
            w.Write(0);                                 // properties
            w.Write(-1);                                // collision
            var held = children(i);
            w.Write(held.Length);
            foreach (int c in held) w.Write(c);
            w.Write(0);                                 // effects
        }
        w.Write(1);
        w.Write(0);
        return m.ToArray();
    }

    static void Check(byte[] b) => ServerPackRules.CheckContent("a.nif", b, new NifSpec(NifEnv.NifXml()));

    /// <summary>The deepest model that is let in is read on a stack half as large as the smallest one a system gives a thread of the game.</summary>
    [Test]
    public void The_deepest_model_needs_little_stack()
    {
        byte[] b = Nodes(NifGraph.MaxDepth, i => i + 1 < NifGraph.MaxDepth ? [i + 1] : []);
        Exception fault = null;
        var t = new Thread(() => { try { Check(b); } catch (Exception e) { fault = e; } }, 512 << 10);
        t.Start();
        t.Join();
        Assert.That(fault, Is.Null);
    }

    [Test]
    public void Blocks_that_hold_each_other_without_end_are_refused()
    {
        void Refused(byte[] b, string why) => Assert.That(() => Check(b), Throws.TypeOf<ServerPackException>().With.Message.Contains(why));
        Refused(Nodes(NifGraph.MaxDepth + 1, i => i < NifGraph.MaxDepth ? [i + 1] : []), "129 deep");
        Refused(Nodes(200_000 / 82, i => i + 1 < 200_000 / 82 ? [i + 1] : []), "deep");
        Refused(Nodes(3, i => [(i + 1) % 3]), "holds itself");
        Refused(Nodes(2, i => i == 0 ? [1] : [1]), "holds itself");
        Refused(Nodes(60, i => i < 59 ? [i + 1, i + 1] : []), "blocks and");
        Refused(Nodes(2, i => i == 0 ? [2] : []), "names block 2 of 2");
        Refused(Nodes(2, i => i == 0 ? [-2] : []), "names block -2 of 2");
        Check(Nodes(2, i => i == 0 ? [1, -1] : []));
    }

    [Test]
    public void A_count_larger_than_the_file_takes_no_memory()
    {
        byte[] b = Nodes(1, _ => []);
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

/// <summary>Copies of a file with damage that a seed picks.</summary>
static class Damaged
{
    /// <summary>One change, in one copy of four two to five: a byte, a bit, a cut, a number at the ends of its range, a stretch that is copied
    /// or filled.</summary>
    public static byte[] Copy(byte[] whole, int seed)
    {
        var r = new Random(seed);
        var b = (byte[])whole.Clone();
        int At(int room) { int m = Math.Max(1, b.Length - room); return r.Next(3) == 0 ? r.Next(Math.Min(m, 3000)) : r.Next(m); }
        for (int n = r.Next(4) == 0 ? r.Next(2, 6) : 1; n > 0 && b.Length > 8; n--)
            switch (r.Next(9))
            {
                case 0: b[At(1)] = (byte)r.Next(256); break;
                case 1: b[At(1)] ^= (byte)(1 << r.Next(8)); break;
                case 2: Array.Resize(ref b, r.Next(1, b.Length)); break;
                case 3 or 4:
                    int[] odd = [-1, int.MaxValue, int.MinValue, 0, 1, 65535, 1 << 20, 1 << 24, 1 << 28, b.Length, b.Length / 4, r.Next(64)];
                    BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(At(4)), odd[r.Next(odd.Length)]);
                    break;
                case 5:
                    float[] far = [float.NaN, float.PositiveInfinity, float.MaxValue, -1e30f, 1e9f, -1f];
                    BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(At(4)), far[r.Next(far.Length)]);
                    break;
                case 6:
                    var near = b.AsSpan(At(4), 4);
                    BinaryPrimitives.WriteInt32LittleEndian(near, BinaryPrimitives.ReadInt32LittleEndian(near) + r.Next(-3, 4));
                    break;
                case 7:
                    int len = r.Next(1, Math.Min(64, b.Length));
                    b.AsSpan(r.Next(b.Length - len + 1), len).ToArray().CopyTo(b, r.Next(b.Length - len + 1));
                    break;
                default:
                    len = r.Next(1, Math.Min(256, b.Length));
                    b.AsSpan(r.Next(b.Length - len + 1), len).Fill((byte)(r.Next(3) switch { 0 => 0, 1 => 255, _ => r.Next(256) }));
                    break;
            }
        return b;
    }
}
