using System.Xml.Linq;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>A table whose value is no number, or that lacks one, is read as the original reads it: the row counts as 0 or as none, and the
/// table and the game go on. A server's data pack can hold any text there.</summary>
public class OddTableTests
{
    static readonly string Filler = "<!--" + string.Concat(Enumerable.Range(0, 60).Select(i => (i * 7919 % 1009).ToString())) + "-->";

    [Test]
    public void A_plural_row_without_its_name()
    {
        using var pack = new SmallPack(("string/en/stringcommon.xml", $"<ms2>{Filler}<key id='a' value='a'/></ms2>"),
            ("string/en/itemname.xml", $"<ms2>{Filler}<key id='1' name='Box'/><key id='2' name='Gem'/></ms2>"),
            ("string/en/itemnameplural.xml", $"<ms2>{Filler}<key id='1'/><key id='2' name=':s'/></ms2>"));
        using var packs = pack.Open();
        var plural = new GameStrings(packs, "en").Table("itemnameplural", "name");
        Assert.That(plural["2"], Is.EqualTo("Gems"));
        Assert.That(plural.GetValueOrDefault("1"), Is.Null.Or.Empty);
    }

    [TestCase("skill/10/10000001.xml", "10000001"), TestCase("skill/99/99999999999999.xml", null), TestCase("skill/21/2147483648.xml", null)]
    public void A_skill_file_named_with_a_number_no_skill_has(string entry, string id) => Assert.That(SkillTable.PerSkillId(entry), Is.EqualTo(id));

    [TestCase("x"), TestCase(""), TestCase("NaN"), TestCase("1e999"), TestCase("1,2")]
    public void A_minimap_with_odd_numbers(string value)
    {
        var m = MinimapInfo.Parse(XDocument.Parse($"""
            <ms2><minimap><image name="./Data/Resource/Image/Map/Minimap/00000001.dds" left="{value}" right="1479.75" top="50" bottom="1074" />
            <frustum left="-16013" right="16013" top="10008.1" bottom="-10008.1" near="10" far="100000" ortho="true" />
            <screen left="0" right="1920" top="0" bottom="1200" /><camera position="{value}" rotation="90, 45, -45" /></minimap></ms2>
            """));
        Assert.That(m.ImgLeft, Is.Zero);
        Assert.That(m.ImgRight, Is.EqualTo(1479.75));
        Assert.That(double.IsFinite(m.CamPos.X + m.CamPos.Y + m.CamPos.Z));
        Assert.That(m.CamPos.Z, Is.Zero);
    }
}
