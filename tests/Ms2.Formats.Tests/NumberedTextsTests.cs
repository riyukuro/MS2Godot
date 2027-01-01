using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// String table rows by number (<see cref="NumberedTexts"/>): they answer as the dictionary they are made from, by key, by number
/// and listed in its order, and the shared tables hold no key string and no second table for the asks by number.
/// </summary>
[DataFixture]
public class NumberedTextsTests
{
    static void SameRows(IReadOnlyDictionary<string, string> rows, IReadOnlyDictionary<string, string> expected, string what)
    {
        Assert.That(rows.Count, Is.EqualTo(expected.Count), what);
        Assert.That(rows.SequenceEqual(expected), Is.True, what + ": the rows in their order");
        Assert.That(rows.Keys.SequenceEqual(expected.Keys), Is.True, what + ": keys");
        Assert.That(rows.Values.SequenceEqual(expected.Values), Is.True, what + ": texts");
        var asks = expected.Keys.SelectMany(k => new[] { k, "0" + k, k.TrimStart('0'), k.PadLeft(8, '0'), " " + k, "-" + k, k + "0" }).Append("").Append("word").Append("99999999999");
        foreach (var key in asks.Distinct())
        {
            bool has = expected.TryGetValue(key, out var text);
            if (rows.ContainsKey(key) != has || rows.TryGetValue(key, out var got) != has || !ReferenceEquals(got, text)) Assert.Fail($"{what}: row '{key}'");
        }
    }

    [Test]
    public void MadeRowsAnswerAsTheirDictionary()
    {
        var cases = new Dictionary<string, Dictionary<string, string>>
        {
            ["ascending"] = new() { ["0"] = "zero", ["7"] = "seven", ["10"] = null, ["2147483647"] = "most" },
            ["filled"] = new() { ["00000007"] = "seven", ["00000000"] = "zero", ["123456789"] = "nine digits", ["02040998"] = "x", ["2040998"] = "y" },
            ["mixed"] = new() { ["word"] = "w", ["5"] = "five", ["2147483648"] = "too large", ["3"] = "", ["-4"] = "less", ["9"] = "nine", ["8"] = "eight" },
        };
        foreach (var (what, rows) in cases)
        {
            var made = NumberedTexts.Of(rows);
            Assert.That(made, Is.InstanceOf<NumberedTexts>(), what);
            SameRows(made, rows, what);
            Assert.That(NumberedTexts.Of(made), Is.SameAs(made), what);
        }
        Assert.That(((NumberedTexts)NumberedTexts.Of(cases["mixed"])).Ids,
            Is.EquivalentTo(new Dictionary<int, string> { [5] = "five", [-4] = "less", [9] = "nine", [8] = "eight" }));
        var words = new Dictionary<string, string> { ["a"] = "x", ["b"] = "y", ["1"] = "z" };
        Assert.That(NumberedTexts.Of(words), Is.SameAs(words), "word keys stay a dictionary");
        Assert.That(NumberedTexts.Of(null), Is.Null);
    }

    static readonly string[] Names = { "itemname", "npcname", "npctitle", "mapname", "jobname", "titlename", "interactname", "maptiledesc", "skillname", "achievename" };

    [Test]
    [GameData]
    public void SharedTablesAnswerAsTheTableRead()
    {
        using var packs = new PackSet(DataSets.Dir());
        var strings = new GameStrings(packs, "en");
        foreach (var name in Names)
        {
            var read = strings.Table(name, "name");
            if (name == "mapname") read = DesignLabField.WithMapName(read);
            var shared = strings.Shared(name);
            Assert.That(shared.SequenceEqual(read), Is.True, name);
            var ids = new Dictionary<int, string>();
            foreach (var (key, text) in read)
                if (!string.IsNullOrEmpty(text) && int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)) ids[id] = text;
            var byNumber = strings.SharedIds(name);
            Assert.That(byNumber.Count, Is.EqualTo(ids.Count), name);
            Assert.That(byNumber.OrderBy(r => r.Key).SequenceEqual(ids.OrderBy(r => r.Key)), Is.True, name + " by number");
        }
    }

    [Test]
    [GameData]
    public void SharedTablesHoldNoKeyAndNoSecondTable()
    {
        using var packs = new PackSet(DataSets.Dir());
        var strings = new GameStrings(packs, "en");
        foreach (var name in Names)
        {
            var shared = strings.Shared(name);
            Assert.That(shared, Is.InstanceOf<NumberedTexts>(), name);
            Assert.That(strings.SharedIds(name), Is.SameAs(((NumberedTexts)shared).Ids), name + ": one table for both asks");
            var read = strings.Table(name, "name");
            // alloc-window: the size of one made table against a limit thousands of bytes above it
            long before = GC.GetAllocatedBytesForCurrentThread();
            var made = NumberedTexts.Of(read);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            TestContext.Out.WriteLine($"{DataSets.Var}: {name} {made.Count} rows, {bytes} bytes made");
            // 12 bytes a row are kept (a key string and two dictionary entries were over 90); a source out of order costs a sort more
            Assert.That(bytes, Is.LessThan(2000 + made.Count * 48L), name);
        }
    }
}
