using System.Diagnostics;
using Ms2.Formats.Pack;
using Maple2.File.IO.Crypto.Common;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>An archive's name table finds what a dictionary and a set of the names, both ignoring case, find.</summary>
[DataFixture]
[NonParallelizable]          // one measures what the process holds
public class NameTableTests
{
    static PackIndex.Entry E(string name, int i) => new() { Name = name, Ordinal = i, Offset = (ulong)i };

    static NameTable Table(IEnumerable<string> names) => new(names.Select(E).ToArray(), null);

    [Test]
    public void ANameIsFoundIgnoringCase()
    {
        var names = new[] { "item/0/a.xml", "Item/1/A.xml", "b.xml", "quest/\ud55c\uae00_é.xml", "ITEM/0/A.XML", "x/", "", "s/ß.xml", "s/ı.xml", "s/I.xml", "s/Σ.xml", "s/\U00010400.xml", new string('\ud55c', 400) };
        var t = Table(names);
        Assert.That(t.Count, Is.EqualTo(names.Length - 1), "one name comes twice");
        Assert.That(t.Names().First(), Is.EqualTo("item/0/a.xml"), "the first spelling stays");
        Assert.That(t[t.Find("item/0/a.xml")].Ordinal, Is.EqualTo(4), "with the later header");
        var dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < names.Length; i++) dictionary[names[i]] = i;
        foreach (var q in names.Concat(names.Select(n => n.ToUpperInvariant())).Concat(names.Select(n => n.ToLowerInvariant()))
                     .Append("s/ss.xml").Append("s/ς.xml").Append("s/i.xml").Append("\u212A").Append("a.xml").Append("item/0").Append("\ud801"))
        {
            int row = t.Find(q);
            Assert.That(row < 0 ? -1 : t[row].Ordinal, Is.EqualTo(dictionary.TryGetValue(q, out int at) ? at : -1), q);
        }
        Assert.That(t.Name(t.FindFile("A.XML")), Is.EqualTo("item/0/a.xml"), "the first of a file name");
        Assert.That(t.Name(t.FindFile("other\\B.xml")), Is.EqualTo("b.xml"), "a path asks by its file name");
        Assert.That(t.FindFile("0/"), Is.EqualTo(t.Find("x/")), "an empty file name is one as well");
        Assert.That(t.FindFile("c.xml"), Is.EqualTo(-1));
        Assert.That(Table(Array.Empty<string>()).Find("a"), Is.EqualTo(-1));
    }

    /// <summary>Each header reads as it was given: past 4 GB, of several parts, flags and versions, where a name comes twice and where none does.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public void EveryHeaderReadsAsItWasGiven(bool twice)
    {
        var entries = Enumerable.Range(0, 40).Select(i => new PackIndex.Entry
        {
            Name = twice && i == 30 ? "A/3.xml" : $"a/{i}.xml", Ordinal = i, Version = (PackVersion)(i % 3 == 0 ? PackIndex.MagicV1 : PackIndex.MagicV4),
            BufferFlag = (Encryption)(i % 4 == 0 ? 0xee000009 : 0), Offset = (ulong)i << 30 | 5, EncodedFileSize = uint.MaxValue - (uint)i,
            CompressedFileSize = (ulong)i + 7, FileSize = i == 9 ? ulong.MaxValue : (ulong)i + 8,
        }).ToArray();
        var part = entries.Select((_, i) => i % 5).ToArray();
        var t = new NameTable(entries, part);
        Assert.That(t.Count, Is.EqualTo(twice ? 39 : 40));
        for (int i = 0; i < entries.Length; i++)
            Assert.That(t[t.Find(entries[i].Name)], Is.EqualTo(new PackIndex.Head(entries[twice && i == 3 ? 30 : i], part[twice && i == 3 ? 30 : i])), $"{i}");
        t[7] = t[7] with { BufferFlag = (Encryption)0x1234 };
        Assert.That(t[7], Is.EqualTo(new PackIndex.Head(entries[7], part[7]) with { BufferFlag = (Encryption)0x1234 }));
        Assert.That(t[6], Is.EqualTo(new PackIndex.Head(entries[6], part[6])), "no other row");
    }

    /// <summary>Every character equals the ones <see cref="StringComparison.OrdinalIgnoreCase"/> has it equal to.</summary>
    [Test]
    public void EveryCharacterFoldsAsTheComparisonDoes()
    {
        var all = Enumerable.Range(1, 0xffff).Select(i => (char)i).Where(c => !char.IsSurrogate(c) && c is not ('/' or '\\')).ToList();
        var t = Table(all.Select(c => c.ToString()));
        var first = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (char c in all) first.TryAdd(c.ToString(), first.Count);
        Assert.That(t.Count, Is.EqualTo(first.Count));
        foreach (char c in all)
            if (t.Find(c.ToString()) != first[c.ToString()] || t.FindFile(c.ToString()) != first[c.ToString()]) Assert.Fail($"U+{(int)c:x4}");
    }

    /// <summary>A file name that comes in thousands of folders makes no lookup slow: a whole name does not go through them.</summary>
    [Test]
    public void ACommonFileNameIsFoundAtOnce()
    {
        const int n = 20_000;
        var clock = Stopwatch.StartNew();
        var t = Table(Enumerable.Range(0, n).Select(i => $"npc/{i}/idle_a.kf"));
        for (int i = 0; i < n; i++) if (t.Find($"npc/{i}/idle_a.kf") != i) Assert.Fail($"{i}");
        Assert.That(t.FindFile("idle_a.kf"), Is.Zero);
        Assert.That(clock.ElapsedMilliseconds, Is.LessThan(1000));       // some 10 ms; 20 s through one chain
    }

    [Test]
    public void ALookupAllocatesNothing()
    {
        var t = Table(Enumerable.Range(0, 1000).Select(i => $"item/{i % 7}/{i}.xml").Append("\ud55c\uae00/\uac00.xml"));
        int n = 0;
        long bytes = Alloc.Least(() =>
        {
            for (int i = 0; i < 100; i++) n += t.Find("ITEM/0/7.xml") + t.FindFile("8.xml") + t.Find("\ud55c\uae00/\uac00.xml") + t.Find("none");
        });
        Assert.That(bytes, Is.Zero, $"{n}");
    }

    /// <summary>The open archives of the client's data hold less than half of what the names took as strings in a dictionary and a set (155 bytes
    /// an entry), and are found as fast.</summary>
    [Test]
    [GameData]
    public void TheOpenArchivesAreSmall()
    {
        using var packs = new PackSet(DataSets.Dir());
        var archives = PackIndex.Archives(packs.DataDir).ToList();
        static long Held() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return GC.GetTotalMemory(true); }
        // in a call of its own: a debug build keeps the list, with every name as a string, to the end of the method it is made in
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int Entries(PackSet packs, IEnumerable<string> archives) => archives.Sum(a => packs.List(a).Count());
        packs.Exists(archives[0], "x");
        long before = Held();
        foreach (var a in archives) packs.Exists(a, "x");
        long held = Held() - before;
        int entries = Entries(packs, archives.Skip(1));
        var some = archives.SelectMany(a => packs.List(a).Where((_, i) => i % 50 == 0).Select(n => (a, n))).ToList();
        var old = archives.ToDictionary(a => a, a => packs.List(a).ToHashSet(StringComparer.OrdinalIgnoreCase));
        int found = 0, files = 0;
        double names = Each(() => { foreach (var (a, n) in some) if (packs.Exists(a, n)) found++; });
        double fileNames = Each(() => { foreach (var (a, n) in some) if (packs.FindByFileName(a, n) != null) files++; });
        double strings = Each(() => { foreach (var (a, n) in some) if (old[a].Contains(n.Replace('\\', '/'))) found++; });
        TestContext.Out.WriteLine($"{entries} entries, {held / 1048576.0:f1} MB held, {(double)held / entries:f0} bytes each; a name {names:f0} ns, a file name {fileNames:f0} ns, a set of strings {strings:f0} ns");
        Assert.That((found, files), Is.EqualTo((some.Count * 40, some.Count * 20)));
        Assert.That((double)held / entries, Is.LessThan(72));

        // the time of one of some, the best of twenty rounds
        double Each(Action all)
        {
            double best = double.MaxValue;
            for (int i = 0; i < 20; i++) { var clock = Stopwatch.StartNew(); all(); best = Math.Min(best, clock.Elapsed.TotalNanoseconds / some.Count); }
            return best;
        }
    }
}
