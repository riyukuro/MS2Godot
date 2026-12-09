using System.Xml.Linq;
using Ms2.Formats.Model;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// <see cref="KfCompanionKeys"/>: the keys MS2's NiTextKeyExtraData::LoadBinary appends from the kfm's companion xml
/// (NiTextKeyExtraData.cpp:59-75, read by FUN_1414a90c0, ms2animationservice.cpp:349-405).
/// </summary>
public class KfCompanionKeysTests
{
    const string Xml = """
        <ms2>
          <Attack_01_A>
            <key text="p0" time="0.36" />
            <key text="" time="0.5" />
            <key text="p1" time="0.8" />
          </Attack_01_A>
          <Attack_01_A>
            <key text="p9" time="0.1" />
          </Attack_01_A>
          <attack_02_a>
            <key text="p0" time="0.2" />
          </attack_02_a>
        </ms2>
        """;

    [Test]
    public void TheXmlIsTheKfmsNameInItsFolder()
    {
        Assert.That(KfCompanionKeys.XmlEntry("02020082_m_redmask/02020082_M_RedMask.kfm"), Is.EqualTo("02020082_m_redmask/02020082_M_RedMask.xml"));
        Assert.That(KfCompanionKeys.XmlEntry("a.b/model"), Is.EqualTo("a.b/model.xml"), "a dot in the folder is not the extension");
    }

    [Test]
    public void TheFirstElementOfEachNameByCaseKeepsItsKeysWithText()
    {
        var map = KfCompanionKeys.Parse(XDocument.Parse(Xml));
        Assert.That(map["Attack_01_A"], Is.EqualTo(new List<(double, string)> { (0.36f, "p0"), (0.8f, "p1") }), "times in float, as NiTextKey");
        Assert.That(map.ContainsKey("Attack_02_A"), Is.False, "the element name is matched by case");
        Assert.That(map["attack_02_a"], Is.EqualTo(new List<(double, string)> { (0.2f, "p0") }));
        Assert.That(KfCompanionKeys.Parse(XDocument.Parse("<other><Attack_01_A><key text=\"p0\" time=\"1\"/></Attack_01_A></other>")), Is.Empty,
            "a root other than ms2");
    }

    [Test]
    public void AFirstElementWithoutKeysHidesALaterOneOfItsName()
    {
        // FUN_1414a90c0 takes pRoot->FirstChild(kAnim) and counts its keys: none there means none, whatever follows
        var map = KfCompanionKeys.Parse(XDocument.Parse(
            "<ms2><Attack_01_A /><Attack_01_A><key text=\"p0\" time=\"0.3\"/></Attack_01_A><Idle_A><key text=\"\" time=\"1\"/></Idle_A>"
            + "<Idle_A><key text=\"end\" time=\"2\"/></Idle_A></ms2>"));
        Assert.That(map.ContainsKey("Attack_01_A"), Is.False);
        Assert.That(map.ContainsKey("Idle_A"), Is.False, "the first one's key had no text");
    }

    [Test]
    public void TheKfsKeysComeFirstThenTheXmlsOfTheKfsName()
    {
        var map = KfCompanionKeys.Parse(XDocument.Parse(Xml));
        var own = new List<(double, string)> { (0, "start"), (1.2, "end") };
        Assert.That(KfCompanionKeys.Join(own, @".\Attack_01_A.kf", map),
            Is.EqualTo(new List<(double, string)> { (0, "start"), (1.2, "end"), (0.36f, "p0"), (0.8f, "p1") }));
        Assert.That(KfCompanionKeys.Join(own, "Idle_A.kf", map), Is.EqualTo(own));
        Assert.That(KfCompanionKeys.Join(own, "Attack_01_A.kf", null), Is.EqualTo(own));
    }
}
