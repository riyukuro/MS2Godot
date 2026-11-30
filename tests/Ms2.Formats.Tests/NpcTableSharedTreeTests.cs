using System.Xml.Linq;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// NpcTable.ParseRow reads a row of PerFileTable.Rows' document, which is shared and read by several tables at once (the
/// GMS2 per-file npc rows keep their basic attributes in a child &lt;basic&gt;): the rows parsed from several threads at once
/// read the basic attributes and leave the shared tree as it was.
/// </summary>
public class NpcTableSharedTreeTests
{
    static XDocument Doc(int count)
    {
        var root = new XElement("ms2");
        for (int k = 1; k <= count; k++)
            root.Add(new XElement("npc", new XAttribute("id", k),
                new XElement("environment", new XAttribute("kind", 1),
                    new XElement("basic", new XAttribute("class", 3), new XAttribute("level", 40 + k % 7), new XAttribute("kind", 9),
                        new XAttribute("friendly", 2), new XAttribute("hpBar", 1), new XAttribute("portrait", "p" + k)),
                    new XElement("model", new XAttribute("kfm", "m" + k)))));
        return new XDocument(root);
    }

    [Test]
    public void ParallelFirstParsesReadBasicAndLeaveTheSharedTree()
    {
        var doc = Doc(2000);
        string before = doc.ToString(SaveOptions.DisableFormatting);
        var rows = doc.Root!.Elements("npc").ToArray();
        var none = Array.Empty<EffectDummy>();
        var results = new NpcRow[8][];
        var tasks = new Task[results.Length];
        for (int t = 0; t < tasks.Length; t++)
        {
            int slot = t;
            tasks[t] = Task.Factory.StartNew(() =>
            {
                var mine = new NpcRow[rows.Length];
                for (int k = 0; k < rows.Length; k++) mine[k] = NpcTable.ParseRow(rows[k], none);
                results[slot] = mine;
            }, TaskCreationOptions.LongRunning);
        }
        // a corrupted XLinq attribute list spins forever: fail instead of hanging the test host
        Assert.That(Task.WaitAll(tasks, TimeSpan.FromSeconds(60)), Is.True, "the parallel parses did not finish");
        Assert.That(doc.ToString(SaveOptions.DisableFormatting), Is.EqualTo(before), "ParseRow changed the shared tree");
        foreach (var mine in results)
            for (int k = 0; k < rows.Length; k++)
            {
                var r = mine[k];
                Assert.That((r.Id, r.Class, r.Level, r.Kind, r.Friendly, r.HpBar, r.Portrait, r.Kfm),
                    Is.EqualTo((k + 1, 3, 40 + (k + 1) % 7, 1, 2, true, "p" + (k + 1), "m" + (k + 1))), $"row {k + 1}");
            }
    }
}
