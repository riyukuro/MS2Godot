using System.Runtime.CompilerServices;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The common emotion groups are the same files for the face items and the npcs: read once, equal parts held once.</summary>
[DataFixture]
public class EmotionCommonGroupsTests
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static string[] Names(PackSet packs) => packs.List("Xml").Where(e => e.StartsWith("emotion/common/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal))
        .Select(e => e[15..^4]).ToArray();

    [Test]
    [GameData]
    public void BothLibrariesHaveTheSameCommonGroups()
    {
        using var packs = new PackSet(DataSets.Dir());
        var items = new EmotionTable(packs, EmotionTable.Item);
        var npcs = new EmotionTable(packs, EmotionTable.Npc);
        var names = Names(packs);
        Assert.That(names, Is.Not.Empty);
        foreach (var n in names)
        {
            Assert.That(items.CommonGroup(n), Is.Not.Null, n);
            Assert.That(npcs.CommonGroup(n), Is.SameAs(items.CommonGroup(n)), n);
        }
    }

    [Test]
    [GameData]
    public void EqualAnimationsAreOneObject()
    {
        using var packs = new PackSet(DataSets.Dir());
        var items = new EmotionTable(packs, EmotionTable.Item);
        var one = new Dictionary<string, EmotionTextureAnimation>();
        int uses = 0;
        foreach (var n in Names(packs))
        {
            var g = items.CommonGroup(n);
            foreach (var t in g.Names.Select(e => g.Find(e).Texture).Where(t => t != null))
            {
                uses++;
                var key = t.Target + "|" + t.LoopFrame + "|" + string.Join("|", t.Frames);
                if (!one.TryAdd(key, t)) Assert.That(one[key], Is.SameAs(t), key);
            }
        }
        TestContext.Out.WriteLine($"{uses} animations, {one.Count} different");
        Assert.That(uses, Is.GreaterThan(one.Count), "some emotions show the same animation");
    }
}
