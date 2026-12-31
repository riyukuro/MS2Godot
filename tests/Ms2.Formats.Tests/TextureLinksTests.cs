using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The table from an archive entry to its converted texture (<see cref="TextureLinks"/>).</summary>
public class TextureLinksTests
{
    string dir;
    string Table => Path.Combine(dir, TextureLinks.FileName);

    [SetUp]
    public void SetUp() => dir = Directory.CreateTempSubdirectory("texlinks").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(dir, true);

    static PackSet.EntryStamp Stamp(int i) => new((ulong)i * 0x9e3779b97f4a7c15, 1000L * i, (uint)i + 1, (uint)i + 2, (uint)i + 3, 1L << 33, 638_000_000_000_000_000 + i, new UInt128((ulong)i, ~0UL));
    static TextureLinks.Link Link(int i) => TextureLinks.Link.Of(TextureStore.KeyOf(BitConverter.GetBytes(i)), i * 7);

    TextureLinks With(params int[] rows)
    {
        var t = new TextureLinks(dir);
        foreach (int i in rows) t.Add(Stamp(i), i % 2 == 1, Link(i));
        t.Write();
        return t;
    }

    static void Has(TextureLinks t, params int[] rows)
    {
        foreach (int i in rows) Assert.That(t.Find(Stamp(i), i % 2 == 1), Is.EqualTo(Link(i)), $"row {i}");
    }

    [Test]
    public void AKeyComesBackAsItWas()
    {
        for (int i = 0; i < 50; i++)
        {
            var key = TextureStore.KeyOf(BitConverter.GetBytes(i));
            Assert.That(TextureLinks.Link.Of(key, 0).Key, Is.EqualTo(key));
        }
        Assert.That(TextureLinks.Link.Of(new string('0', 40), 0).Key, Is.EqualTo(new string('0', 40)));
    }

    [Test]
    public void LinksAreThereAtTheNextStart()
    {
        Has(With(1, 2, 3), 1, 2, 3);
        Has(new TextureLinks(dir), 1, 2, 3);
        long one = new FileInfo(Table).Length;
        With(4);
        Has(new TextureLinks(dir), 1, 2, 3, 4);
        Assert.That(new FileInfo(Table).Length, Is.EqualTo(one + TextureLinks.Row), "one row more, the others not written again");
        Assert.That(new TextureLinks(dir).Find(Stamp(2), true), Is.Null, "the reduced picture is another one");
    }

    [Test]
    public void AnyOtherStampFindsNothing()
    {
        var t = With(1);
        var s = Stamp(1);
        foreach (var other in new[]
        {
            s with { Name = s.Name + 1 }, s with { Offset = s.Offset + 1 }, s with { Encoded = s.Encoded + 1 }, s with { Packed = s.Packed + 1 },
            s with { Size = s.Size + 1 }, s with { FileLength = s.FileLength + 1 }, s with { FileTime = s.FileTime + 1 }, s with { End = s.End + 1 },
        })
            Assert.That(t.Find(other, true), Is.Null, other.ToString());
        Has(t, 1);
    }

    [Test]
    public void AChangedEntryReplacesItsOldLink()
    {
        var t = With(1, 2);
        var changed = Stamp(1) with { FileTime = 5 };
        Assert.That(t.Add(changed, true, Link(9)), Is.True);
        t.Write();
        foreach (var now in new[] { t, new TextureLinks(dir) })
        {
            Assert.That(now.Find(changed, true), Is.EqualTo(Link(9)));
            Assert.That(now.Find(Stamp(1), true), Is.Null);
            Assert.That(now.Count, Is.EqualTo(2));
            Has(now, 2);
        }
        Assert.That(t.Add(changed, true, Link(9)), Is.False, "nothing new to write");
    }

    [Test]
    public void ADamagedRowIsPassedOver()
    {
        With(1, 2, 3);
        var file = File.ReadAllBytes(Table);
        for (int at = 0; at < TextureLinks.Row; at++)
        {
            var bad = (byte[])file.Clone();
            bad[TextureLinks.Head + TextureLinks.Row + at] ^= 0x10;
            File.WriteAllBytes(Table, bad);
            var t = new TextureLinks(dir);
            Has(t, 1, 3);
            Assert.That(t.Count, Is.EqualTo(2), $"byte {at}");
        }
    }

    /// <summary>A write that stopped anywhere leaves the whole rows, and the next link is found again after it.</summary>
    [Test]
    public void ACutTableKeepsItsWholeRowsAndGoesOn()
    {
        With(1, 2, 3);
        var file = File.ReadAllBytes(Table);
        for (int length = 0; length < file.Length; length += 5)
        {
            File.WriteAllBytes(Table, file.AsSpan(0, length).ToArray());
            int whole = Math.Max(0, length - TextureLinks.Head) / TextureLinks.Row;
            var rows = Enumerable.Range(1, whole).ToArray();
            Assert.That(new TextureLinks(dir).Count, Is.EqualTo(whole), $"{length} bytes");
            Has(With(8), rows);
            var next = new TextureLinks(dir);
            Has(next, rows.Append(8).ToArray());
            Assert.That(new FileInfo(Table).Length, Is.EqualTo(TextureLinks.Head + (whole + 1) * TextureLinks.Row), $"{length} bytes");
        }
    }

    [Test]
    public void AnotherVersionsTableIsDropped()
    {
        With(1, 2);
        var file = File.ReadAllBytes(Table);
        file[4]++;
        File.WriteAllBytes(Table, file);
        Assert.That(new TextureLinks(dir).Count, Is.Zero);
        With(3);
        var t = new TextureLinks(dir);
        Has(t, 3);
        Assert.That(t.Count, Is.EqualTo(1));
    }

    [Test]
    public void AFailedWriteIsMadeUpForByTheNext()
    {
        var t = new TextureLinks(dir);
        Directory.CreateDirectory(Table);   // no file can be written there
        t.Add(Stamp(1), true, Link(1));
        Assert.That(t.Write, Throws.InstanceOf<Exception>());
        Has(t, 1);
        Directory.Delete(Table);
        Assert.That(t.Add(Stamp(2), false, Link(2)), Is.True, "the failed write does not count as one that runs");
        t.Write();
        Has(new TextureLinks(dir), 1, 2);
    }

    [Test]
    public void OldRowsAreDroppedWhenTheyAreMost()
    {
        for (int round = 0; round < 4; round++)
        {
            var t = new TextureLinks(dir);
            for (int i = 0; i < 40; i++) t.Add(Stamp(i) with { FileTime = round }, false, Link(i));
            t.Write();
        }
        // 160 rows for 40 entries: more than twice as many and 64, so the next link writes the 40 and itself
        With(99);
        Assert.That(new FileInfo(Table).Length, Is.EqualTo(TextureLinks.Head + 41 * TextureLinks.Row));
        Assert.That(new TextureLinks(dir).Count, Is.EqualTo(41));
    }

    [Test]
    public void TheTableHasALimit()
    {
        var t = new TextureLinks(dir);
        for (int i = 0; i <= TextureLinks.Most; i++) t.Add(Stamp(i), false, Link(3));
        Assert.That(t.Count, Is.EqualTo(1));
        t.Write();
        Assert.That(new TextureLinks(dir).Count, Is.EqualTo(1));
    }

    [Test]
    public void LinksOfManyThreadsAreAllWritten()
    {
        var t = new TextureLinks(dir);
        Parallel.For(1, 2000, i => { if (t.Add(Stamp(i), i % 2 == 1, Link(i))) t.Write(); });
        var next = new TextureLinks(dir);
        Has(next, Enumerable.Range(1, 1999).ToArray());
        Assert.That(new FileInfo(Table).Length, Is.EqualTo(TextureLinks.Head + 1999 * TextureLinks.Row), "each once");
    }

    /// <summary>The store's own clean-up counts pictures only: the table stays.</summary>
    [Test]
    public void TheStoresTrimLeavesTheTable()
    {
        With(1);
        var store = new TextureStore(dir, 1);
        store.Write(TextureStore.KeyOf(new byte[] { 1 }), new(64, 128, false, TextureStore.Layout.Etc2Rgb8, new byte[4096]));
        store.Trim();
        Has(new TextureLinks(dir), 1);
    }
}
