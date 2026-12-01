using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The per-field rule flags the dungeon and field rules read: &lt;ui fallDamage&gt; (CFieldDataCli::vfunc, fielddatacli.cpp:227;
/// the ctor's value is 1, PCBase::SendFallDamage sends nothing where it is 0, pcbase.cpp:4357).
/// </summary>
[DataFixture]
public class FieldRuleFlagsTests
{
    /// <summary>Every field reads fallDamage as the number of its default environment's &lt;ui&gt; (1 where absent or not a number).</summary>
    [Test, GameData]
    public void EveryFieldReadsItsFallDamage()
    {
        using var packs = new PackSet(RcGap.Data(DataSets.Var));
        int fields = 0, off = 0;
        var wrong = new List<string>();
        foreach (var fd in FieldData.Document(packs).Root.Elements("fieldData"))
        {
            var f = FieldData.FromEntry(fd);
            if (f == null) continue;
            fields++;
            var ui = FieldData.DefaultEnvironment(fd).Element("ui");
            var s = (string)ui?.Attribute("fallDamage");
            bool want = s == null || !int.TryParse(s.Trim(), out int n) || n != 0;
            if (!want) off++;
            if (f.FallDamage != want) wrong.Add($"{f.Id} fallDamage=\"{s}\": FallDamage {f.FallDamage}, want {want}");
        }
        TestContext.Out.WriteLine($"{DataSets.Var}: {fields} fields, {off} with fallDamage 0");
        foreach (var w in wrong.Take(20)) TestContext.Out.WriteLine(w);
        Assert.That(fields, Is.GreaterThan(1000));
        Assert.That(off, Is.GreaterThan(0), "some field turns fall damage off");
        Assert.That(wrong, Is.Empty);
    }

    /// <summary>Every field reads homeReturnable as the number of its default environment's &lt;property&gt; (1 where absent or not a number).</summary>
    [Test, GameData]
    public void EveryFieldReadsItsHomeReturnable()
    {
        using var packs = new PackSet(RcGap.Data(DataSets.Var));
        int fields = 0, off = 0;
        var wrong = new List<string>();
        foreach (var fd in FieldData.Document(packs).Root.Elements("fieldData"))
        {
            var f = FieldData.FromEntry(fd);
            if (f == null) continue;
            fields++;
            var env = FieldData.DefaultEnvironment(fd);
            var s = (string)(env.Element("property") ?? fd.Element("property"))?.Attribute("homeReturnable");
            bool want = s == null || !int.TryParse(s.Trim(), out int n) || n != 0;
            if (!want) off++;
            if (f.HomeReturnable != want) wrong.Add($"{f.Id} homeReturnable=\"{s}\": HomeReturnable {f.HomeReturnable}, want {want}");
        }
        TestContext.Out.WriteLine($"{DataSets.Var}: {fields} fields, {off} with homeReturnable 0");
        foreach (var w in wrong.Take(20)) TestContext.Out.WriteLine(w);
        Assert.That(fields, Is.GreaterThan(1000));
        Assert.That(off, Is.GreaterThan(0), "some field forbids the home return");
        Assert.That(wrong, Is.Empty);
    }
}
