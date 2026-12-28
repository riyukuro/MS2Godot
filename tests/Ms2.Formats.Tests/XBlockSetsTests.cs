using System.Text;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

[DataFixture]
public class XBlockSetsTests
{
    const string Head = "<game><entitySet>", Tail = "</entitySet></game>";

    static XEntity One(string props) => XBlock.Parse(Encoding.UTF8.GetBytes(Head + "<entity id=\"a\" modelName=\"m\" name=\"n\">" + props + "</entity>" + Tail)).Entities.Single();

    [Test]
    public void A_plain_property_is_no_list()
    {
        var e = One("<property name=\"Position\"><set value=\"1,2,3\"/></property><property name=\"NpcList\"><set index=\"5\" value=\"2\"/><set index=\"6\" value=\"1\"/></property>"
            + "<property name=\"P\"><set value=\"a\"/><set value=\"b\"/></property>");
        Assert.That(e.Props["Position"], Is.EqualTo("1,2,3"));
        Assert.That(e.Sets.Keys, Is.EquivalentTo(new[] { "NpcList", "P" }));
        Assert.That(e.Sets["NpcList"], Is.EqualTo(new[] { ("5", "2"), ("6", "1") }));
        Assert.That(e.Props["NpcList"], Is.EqualTo("2"), "the first one");
        Assert.That(e.Sets["P"], Is.EqualTo(new[] { ((string)null, "a"), ((string)null, "b") }));
    }

    /// <summary>The properties somebody reads as a list name an index in every field, so none of them is passed over.</summary>
    [Test, GameData]
    public void The_lists_that_are_read_have_an_index()
    {
        using var packs = new PackSet(DataSets.Dir());
        var files = packs.List(XBlock.Archive).Where(e => e.StartsWith("xblock/") && e.EndsWith(".xblock")).ToArray();
        int lists = 0, without = 0;
        Parallel.ForEach(files, file =>
        {
            foreach (var e in XBlock.Parse(packs.Read(XBlock.Archive, file)).Entities)
                foreach (var key in new[] { "AttachedObjects", "NpcList", "AlwaysAffectedByLight", "NeverAffectedByLight" })
                    if (e.Sets.ContainsKey(key)) Interlocked.Increment(ref lists);
                    else if (e.Props.TryGetValue(key, out var v) && v.Length > 0) Interlocked.Increment(ref without);
        });
        TestContext.Out.WriteLine($"{files.Length} fields, {lists} lists, {without} without an index");
        Assert.That(without, Is.Zero);
        Assert.That(lists, Is.GreaterThan(1000));
    }
}
