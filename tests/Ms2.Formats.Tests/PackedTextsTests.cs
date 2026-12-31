using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Names kept packed (<see cref="PackedTexts{K}"/>) read as they were given, whatever their order, length and letters.</summary>
public class PackedTextsTests
{
    [Test]
    public void EveryTextReadsAsItWasGiven()
    {
        var rows = new Dictionary<uint, string>
        {
            [40000000] = "a sword", [7] = "", [uint.MaxValue] = new string('x', 127), [3] = new string('y', 128), [5] = new string('\u00e9', 20_000),
            [0] = "a sword", [12] = "line\nline", [13] = "\u6f22\u5b57 \U0001F600",
        };
        var packed = new PackedTexts<uint>(rows);
        Assert.That(packed.Count, Is.EqualTo(rows.Count));
        Assert.That(packed.Ids.ToArray(), Is.EqualTo(rows.Keys.Order()));
        foreach (var (id, text) in rows) Assert.That(packed.Get(id), Is.EqualTo(text), $"{id}");
        foreach (uint id in new uint[] { 1, 6, 14, uint.MaxValue - 1 }) Assert.That(packed.Get(id), Is.Null, $"{id}");
    }

    [Test]
    public void ATableWithoutRowsHasNoText()
    {
        var packed = new PackedTexts<ulong>(new Dictionary<ulong, string>());
        Assert.That(packed.Count, Is.Zero);
        Assert.That(packed.Get(1), Is.Null);
    }
}
