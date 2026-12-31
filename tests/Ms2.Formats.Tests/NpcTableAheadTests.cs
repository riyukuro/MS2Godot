using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The npc rows of a data set whose files hold many of them each: how often a file is passed over for the rows of several npcs
/// (<see cref="NpcTable.Ahead"/>), and for the marks of a field's portals (<see cref="MinimapIcons.MinimapNpcOf"/>).</summary>
[NonParallelizable]   // RowFiles.Passes counts for the process
public class NpcTableAheadTests
{
    static string Rows(int first, int count) =>
        $"<ms2>{string.Concat(Enumerable.Range(first, count).Select(id => $"<npc id=\"{id}\"><environment kind=\"2\"><model kfm=\"{id}\"/></environment></npc>"))}</ms2>";

    static SmallPack Small() => new(("npcdata/110.xml", Rows(11000001, 40)), ("npcdata/210.xml", Rows(21000001, 40)),
        ("string/en/npcfunctionname.xml", "<ms2><key id=\"11000009\" name=\"a\"/><key id=\"11000040\" name=\"b\"/></ms2>"));

    /// <summary>The npcs a file is opened for take no pass of their own; those asked for later take one together, and an npc that is not in the
    /// data takes none. The rows are the ones each npc gets alone.</summary>
    [Test]
    public void NpcsAskedForTogetherTakeOnePass()
    {
        using var small = Small();
        using var packs = small.Open();
        var npcs = new NpcTable(packs);
        int before = RowFiles.Passes;
        int[] first = { 11000030, 21000002, 11000004, 11000030, 0, -5, 11000099, 99900001 }, later = { 11000020, 11000003, 11000004, 21000040 };
        npcs.Ahead(first);
        foreach (int id in first) npcs.Find(id);
        Assert.That(RowFiles.Passes, Is.EqualTo(before));
        npcs.Ahead(later);
        foreach (int id in later) npcs.Find(id);
        Assert.That(RowFiles.Passes, Is.EqualTo(before + 2));      // one for each of the two files
        foreach (int id in first.Concat(later).Distinct())
            Assert.That(npcs.Find(id)?.Kfm, Is.EqualTo(id is 11000099 or 99900001 or <= 0 ? null : $"{id}"));
        Assert.That(npcs.Ids().Count(), Is.EqualTo(80));
    }

    /// <summary>A portal's mark is its field's first npc with a function name: the rows of the npcs before it, which have none, are not
    /// read. The mark is the same npc, and none stands for a field without such a one.</summary>
    [Test]
    public void ThePortalMarkReadsOnlyTheNpcItShows()
    {
        using var small = Small();
        using var packs = small.Open();
        var npcs = new NpcTable(packs);
        var fields = new Dictionary<int, List<int>> { [1] = Enumerable.Range(11000001, 40).ToList(), [2] = Enumerable.Range(21000001, 40).ToList() };
        var icons = new MinimapIcons(packs, npcs, new GameStrings(packs, "en"), fields, Array.Empty<int>());
        npcs.Find(11000001);                                       // the file is open
        npcs.Find(21000001);
        int before = RowFiles.Passes;
        Assert.That(icons.PortalNpc(3, 1)?.Id, Is.EqualTo(11000009));
        Assert.That(RowFiles.Passes, Is.EqualTo(before + 1));
        Assert.That(icons.PortalNpc(3, 2), Is.Null);
        Assert.That(RowFiles.Passes, Is.EqualTo(before + 1));
        Assert.That(icons.MinimapNpcOf(11000040, 1)?.Id, Is.EqualTo(11000040));
        Assert.That(icons.MinimapNpcOf(11000040, 2), Is.Null);
    }
}
