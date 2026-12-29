using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The npcs' emotion groups are read by the workers that read the npcs' models while the frames ask for groups read before.</summary>
[DataFixture]
[NonParallelizable]
public class EmotionTableParallelReadTests
{
    /// <summary>Holds the read of one entry until it is let go.</summary>
    sealed class Hold(string entry) : PackSet.IReadWatch, IDisposable
    {
        public readonly ManualResetEventSlim Reached = new(), Go = new();
        public void Begin(string archive, string name)
        {
            if (!name.Equals(entry, StringComparison.OrdinalIgnoreCase)) return;
            Reached.Set();
            Go.Wait(TimeSpan.FromSeconds(30));
        }
        public void End() { }
        public void Dispose() { Go.Set(); }
    }

    [TearDown]
    public void NoWatch() => PackSet.Watch = null;

    [Test]
    [GameData]
    public void AGroupBeingReadHoldsNoReadOfAnother()
    {
        using var packs = new PackSet(DataSets.Dir());
        var npcs = new EmotionTable(packs, EmotionTable.Npc);
        var ids = packs.List("Xml").Where(e => e.StartsWith("emotion/npc/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal))
            .Select(e => uint.TryParse(Path.GetFileNameWithoutExtension(e), out uint id) ? id : 0).Where(i => i != 0).Order().Take(3).ToArray();
        Assert.That(ids, Has.Length.EqualTo(3), "the npcs' emotion files");
        var kept = npcs.Group(ids[0]);
        using var hold = new Hold(npcs.Entry(ids[1]));
        PackSet.Watch = hold;
        var slow = Task.Run(() => npcs.Group(ids[1]));
        Assert.That(hold.Reached.Wait(TimeSpan.FromSeconds(20)), Is.True, "the slow read began");
        var other = Task.Run(() => (npcs.Group(ids[0]), npcs.Group(ids[2])));
        bool free = other.Wait(TimeSpan.FromSeconds(10));
        hold.Go.Set();
        Assert.That(free, Is.True, "a group read before, and a third one, are given while the slow read lasts");
        Assert.That(other.Result.Item1, Is.SameAs(kept));
        Assert.That(slow.Result, Is.SameAs(npcs.Group(ids[1])), "read once");
    }
}
