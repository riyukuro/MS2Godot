using System.Xml.Linq;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// <see cref="KfCompanionKeys"/>: the keys MS2's NiTextKeyExtraData::LoadBinary appends from the kfm's companion xml
/// (NiTextKeyExtraData.cpp:59-75, read by FUN_1414a90c0, ms2animationservice.cpp:349-405).
/// </summary>
[DataFixture]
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

    /// <summary>A text that stands on many keys is told at each of them as often as it stands there, so the keys of a sequence are limited: a
    /// server's file can have millions.</summary>
    [Test]
    public void ASequenceTakesSoManyKeysAndNoMore()
    {
        string xml = "<ms2><A>" + string.Concat(Enumerable.Repeat("<key text=\"p0\" time=\"1\"/>", KfCompanionKeys.MaxKeys + 5)) + "</A><B><key text=\"p1\" time=\"1\"/></B></ms2>";
        foreach (var map in (Dictionary<string, List<(double, string)>>[])[KfCompanionKeys.Parse(XDocument.Parse(xml)), KfCompanionKeys.Read(new StringReader(xml))])
            Assert.That((map["A"].Count, map["B"].Count), Is.EqualTo((KfCompanionKeys.MaxKeys, 1)));
    }

    static string Flat(Dictionary<string, List<(double time, string text)>> map) =>
        map == null ? "null" : string.Join("\n", map.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => m.Key + ": " + string.Join(", ", m.Value.Select(k => FormattableString.Invariant($"{k.time:R} {k.text}")))));

    [TestCase(Xml)]
    [TestCase("<other><Attack_01_A><key text=\"p0\" time=\"1\"/></Attack_01_A></other>")]
    [TestCase("<ms2><A /><A><key text=\"p0\" time=\"0.3\"/></A><B><key text=\"\" time=\"1\"/></B><B><key text=\"end\" time=\"2\"/></B></ms2>")]
    [TestCase("<?xml version=\"1.0\"?><!-- c --><ms2>t<A><in><key text=\"deep\" time=\"1\"/></in><key time=\"2\"/><key text=\"a&amp;b\"/><key text=\"x\" time=\"y\"/></A><!-- d --></ms2>")]
    public void TheForwardReaderGivesTheDocumentsKeys(string xml) =>
        Assert.That(Flat(KfCompanionKeys.Read(new StringReader(xml))), Is.EqualTo(Flat(KfCompanionKeys.Parse(XDocument.Parse(xml)))));

    /// <summary>Every companion xml of the packs whose kfms the game plays: read forward and as a document.</summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryCompanionXmlReadsTheSameForwardAsItsDocument(string env)
    {
        using var packs = new PackSet(DataSets.DirOf(env));
        int files = 0, keys = 0;
        var fails = new List<string>();
        foreach (var archive in new[] { "Resource/Model/Character", "Resource/Model/Npc", "Resource/Model/Item", "Resource/Model/Map" })
        {
            var kfms = packs.List(archive).Where(e => e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)).Select(KfCompanionKeys.XmlEntry)
                .Where(x => packs.Exists(archive, x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Parallel.ForEach(kfms, new ParallelOptions { MaxDegreeOfParallelism = 4 }, x =>
            {
                string read = Flat(KfCompanionKeys.Load(packs, archive, x)), doc = Flat(KfCompanionKeys.Parse(PackXml.Parse(packs.Read(archive, x))));
                Interlocked.Increment(ref files); Interlocked.Add(ref keys, doc.Length);
                if (read != doc) lock (fails) fails.Add(archive + "/" + x);
            });
        }
        TestContext.Out.WriteLine($"{files} companion files");
        Assert.That(files, Is.GreaterThan(0));
        Assert.That(keys, Is.GreaterThan(0));
        Assert.That(fails, Is.Empty);
        Assert.That(KfCompanionKeys.Load(packs, "Resource/Model/Character", "male/no_such.xml"), Is.Null);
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
