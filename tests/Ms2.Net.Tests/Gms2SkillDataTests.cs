using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The recorded GMS2 client's data keeps one file per skill (skill/&lt;nn&gt;/&lt;id&gt;.xml, root &lt;ms2&gt; holding basic and level, the id in the file name), not skilldata/*.xml
/// with &lt;skill id&gt; rows. Without the per-skill read the skill table is empty: no cast effect, no hit effect, no damage rows.
/// Needs MS2_DATA at a GMS2 Data folder; skipped otherwise.</summary>
[DataFixture]
public class Gms2SkillDataTests {
    static PackSet Packs() {
        string data = DataSets.Dir();
        var p = new PackSet(data);
        if (!p.Exists("Xml", "skill/10/10800001.xml")) { p.Dispose(); Assert.Ignore("MS2_DATA has no per-skill GMS2 files"); }
        return p;
    }

    [Test]
    public void PerSkillFileNamesGiveTheId() {
        Assert.That(Ms2.Ui.Skills.PerSkillFile.Id("skill/10/10800001.xml"), Is.EqualTo("10800001"));
        Assert.That(Ms2.Ui.Skills.PerSkillFile.Id("skilldata/skill1.xml"), Is.Null);
        Assert.That(Ms2.Ui.Skills.PerSkillFile.Id("skill/10/sub/10800001.xml"), Is.Null);
        string w = Ms2.Ui.Skills.PerSkillFile.Wrap("skill/00/00900021.xml", "<?xml version=\"1.0\"?>\n<!-- c -->\n<ms2 feature=\"\">\n<basic/><level value=\"1\"/>\n</ms2>");
        Assert.That(w, Does.StartWith("<ms2><skill id=\"900021\" feature=\"\">").And.EndsWith("</skill></ms2>").And.Contain("<level value=\"1\"/>"));
        // a comment before the root that names <ms2, a root id of its own, and a root that is not ms2
        string c = Ms2.Ui.Skills.PerSkillFile.Wrap("skill/00/00900021.xml", "<!-- <ms2 x> -->\n<ms2 id=\"5\" feature=\"\"><level/></ms2>");
        Assert.That(c, Does.StartWith("<ms2><skill id=\"900021\" feature=\"\">").And.Not.Contain("id=\"5\""));
        int before = Ms2.Ui.Skills.PerSkillFile.UnwrappedCount;
        Assert.That(Ms2.Ui.Skills.PerSkillFile.Wrap("skill/00/00900021.xml", "<ms2x><level/></ms2x>"), Does.StartWith("<ms2x>"));
        Assert.That(Ms2.Ui.Skills.PerSkillFile.UnwrappedCount, Is.EqualTo(before + 1), "a file it cannot wrap is counted");
    }

    [Test]
    [GameData]
    public void TheTutorialSkillsHaveRowsAndDamage() {
        using var packs = Packs();
        int unwrapped = Ms2.Ui.Skills.PerSkillFile.UnwrappedCount;
        var t = Ms2.Ui.GameTables.Shared(packs, "en");
        foreach (uint id in new uint[] { 10800001, 900021, 900022, 10400011 })
            Assert.That(t.Skills.Skills.GetSkillLevelData(id, 1), Is.Not.Null, "skill " + id);
        Assert.That(t.Skills.Skills.GetSkillLevelData(10800001, 1).Motions, Is.Not.Empty);
        var attack = t.Skills.Skills.GetSkillLevelData(10800001, 1).Motions.SelectMany(m => m.Attacks).FirstOrDefault();
        Assert.That(attack, Is.Not.Null, "the motion's attack points are read");
        Assert.That(attack.Range.Distance, Is.EqualTo(800f), "the attack's range comes from its rangeProperty child");
        Assert.That(t.SkillDamage.Get(10800001, 1, 0, 0).EffectHit, Does.Contain("LuckySeven_Hit"), "the hit effect comes from the damageProperty child");
        Assert.That(t.SkillDamage.Get(10800001, 1, 0, 0), Is.Not.Null, "the first attack of the assassin's basic skill has a damage row");
        Assert.That(new Ms2.Formats.World.SkillTable(packs).Count, Is.GreaterThan(9000), "the replay and region skill table reads the per-skill files too");
        Assert.That(Ms2.Ui.Skills.PerSkillFile.UnwrappedCount, Is.EqualTo(unwrapped), "every per-skill file wraps");
    }

    [Test]
    [GameData]
    public void TheAssassinsThrownAttacksAreArrowRecordsByTheirEffect() {
        // the GMS2 client's arrow record test (@0x140467120): attackMethodType 1 or a set arrowProperty effect; the per-skill
        // files write no attackMethodType, so 900021/900022 read type 0 and fly by their effect
        using var packs = Packs();
        var t = Ms2.Ui.GameTables.Shared(packs, "en");
        foreach (uint id in new uint[] { 900021, 900022 }) {
            var a = t.Skills.Skills.GetSkillLevelData(id, 1).Motions[0].Attacks[0];
            Assert.That((a.AttackMethodType, a.Arrow.Effect, a.Gms2Row, a.ArrowRecord),
                Is.EqualTo((0, "CH/Weapon/Star/Eff_Star_Attack01_Ball_01.xml", true, true)), "skill " + id);
            Assert.That(Ms2.Ui.Hud.OwnTagMagics.MagicEffect(a), Is.EqualTo(a.Arrow.Effect), "GetArrowEffect (@0x140c356c0) has no type test");
        }
    }

    [Test]
    public void OnlyAGms2RowTakesTheArrowEffectForAnArrowRecord() {
        var e = System.Xml.Linq.XElement.Parse("<skill id=\"5\"><basic/><level value=\"1\"><motion>"
            + "<attack point=\"p0\" attackMethodType=\"2\"><arrow effect=\"E.xml\"/></attack>"
            + "<attack point=\"p1\"><arrow effect=\"\"/></attack>"
            + "<attack point=\"p2\" attackMethodType=\"1\"/></motion></level></skill>");
        foreach (bool gms in new[] { false, true }) {
            var l = Ms2.Ui.Skills.SkillData.Load(e, (x, n, _) => x.Elements(n).ToList(), gms).GetLevelData(1);
            Assert.That(l.Motions[0].Attacks.Select(a => a.ArrowRecord), Is.EqualTo(new[] { gms, false, true }), gms ? "GMS2 row" : "skilldata row");
        }
    }

    [Test]
    public void TheMotionPropertyChildMovesOntoTheMotion() {
        string r = Ms2.Formats.World.SkillTable.ToSkillRows("<level><motion>\r\n\t<motionProperty sequenceName=\"a\" motionEffect=\"E.xml\" />\r\n<attack point=\"p0\"><rangeProperty distance=\"5\" /><arrowProperty x=\"1\" /><damageProperty rate=\"2\" /></attack></motion></level>");
        Assert.That(r, Does.StartWith("<level><motion sequenceName=\"a\" motionEffect=\"E.xml\">").And.Contain("<range distance=\"5\" />").And.Contain("<arrow x=\"1\" />").And.Contain("<damage rate=\"2\" />"));
        string kms = "<level><motion motionEffect=\"E.xml\"><attack><range distance=\"5\"/></attack></motion></level>";
        Assert.That(Ms2.Formats.World.SkillTable.ToSkillRows(kms), Is.SameAs(kms), "rows without a Property child are left as they are");
    }

    [Test]
    public void TheLevelsMagicControlMovesIntoBasic() {
        // skilldata keeps magicControl in basic (stateskill.cpp:496-497 tests the skill's block); the per-skill files write it per level
        string r = Ms2.Formats.World.SkillTable.ToSkillRows("<ms2><basic><kinds/></basic><level value=\"1\"><magicControl enable=\"1\" moveSpeed=\"450\" /></level><level value=\"2\"><magicControl enable=\"3\" /></level></ms2>");
        var basic = System.Xml.Linq.XElement.Parse(r).Element("basic");
        Assert.That((string)basic.Element("magicControl")?.Attribute("enable"), Is.EqualTo("1"), "the first level's element");
        Assert.That((string)basic.Element("magicControl").Attribute("moveSpeed"), Is.EqualTo("450"));
        string own = "<ms2><basic><magicControl enable=\"2\"/></basic><level value=\"1\"><magicControl enable=\"1\"/></level></ms2>";
        Assert.That(System.Xml.Linq.XElement.Parse(Ms2.Formats.World.SkillTable.ToSkillRows(own)).Element("basic").Elements("magicControl").Select(e => (string)e.Attribute("enable")),
            Is.EqualTo(new[] { "2" }), "a basic with its own element keeps it alone");
    }

    [Test]
    public void MagicControlLevelsAgreeComparesEveryLevel() {
        bool Agree(string x) => Ms2.Formats.World.SkillTable.MagicControlLevelsAgree(System.Xml.Linq.XElement.Parse(x));
        Assert.That(Agree("<ms2><level><magicControl enable=\"1\" moveSpeed=\"450\"/></level><level><magicControl moveSpeed=\"450\" enable=\"1\"/></level></ms2>"), Is.True, "same attributes in another order");
        Assert.That(Agree("<ms2><level/><level/></ms2>"), Is.True, "no level holds one");
        Assert.That(Agree("<ms2><level><magicControl enable=\"1\"/></level><level><magicControl enable=\"3\"/></level></ms2>"), Is.False, "a later level differs");
        Assert.That(Agree("<ms2><level><magicControl enable=\"1\"/></level><level/></ms2>"), Is.False, "a later level has none");
        Assert.That(Agree("<ms2><level/><level><magicControl enable=\"1\"/></level></ms2>"), Is.False, "only a later level has one");
    }

    [GameData]
    [Test]
    public void EveryGms2MagicControlSkillHasTheSameElementInAllLevels() {
        // the per-skill copy takes the first level's magicControl for the skill; that is exact only while the levels agree
        using var packs = Packs();
        var found = new List<string>();
        foreach (string entry in packs.List("Xml").Where(n => Ms2.Formats.World.SkillTable.PerSkillId(n) != null)) {
            string text = Ms2.Formats.Text.PackXml.Text(packs.Read("Xml", entry));
            if (text.IndexOf("<magicControl", StringComparison.Ordinal) < 0) continue;
            string id = Ms2.Formats.World.SkillTable.PerSkillId(entry);
            found.Add(id);
            Assert.That(Ms2.Formats.World.SkillTable.MagicControlLevelsAgree(System.Xml.Linq.XDocument.Parse(text).Root), Is.True, "skill " + id + ": its levels' magicControl differ");
        }
        Assert.That(found, Does.Contain("10600211"), "the GMS2 data's magicControl skill is in the list");
    }

    [GameData]
    [Test]
    public void TheGms2MagicControlSkillIsMagicControlInBothTables() {
        // 10600211 is the GMS2 data's one magicControl skill (enable 1 in each level, none in basic): without the move both tables
        // read enable 0 and the cast takes the lift's carry and the controller step
        using var packs = Packs();
        Assert.That(new Ms2.Formats.World.SkillTable(packs).StateMove(10600211).MagicControl, Is.True, "the replay and own-move table");
        Assert.That(Ms2.Ui.GameTables.Shared(packs, "en").Skills.GetSkillData(10600211)?.MagicControlEnable, Is.EqualTo(1), "the skill data table");
    }

    [Test]
    public void PairedPropertyTagsAndMotionsWithAttributesMapToo() {
        var d = System.Xml.Linq.XDocument.Parse("<level><motion a=\"1\" sequenceName=\"own\"><motionProperty sequenceName=\"x\" b=\"2\"><k/></motionProperty><attack><rangeProperty distance=\"5\"><r/></rangeProperty><damageProperty rate=\"2\"></damageProperty></attack></motion></level>");
        Ms2.Formats.World.SkillTable.ToSkillRows(d);
        var m = d.Root.Element("motion");
        Assert.That((string)m.Attribute("a"), Is.EqualTo("1"));
        Assert.That((string)m.Attribute("b"), Is.EqualTo("2"), "the property child's attribute moves up");
        Assert.That((string)m.Attribute("sequenceName"), Is.EqualTo("own"), "the motion's own attribute wins");
        Assert.That(m.Element("k"), Is.Not.Null, "its children move up");
        Assert.That(m.Element("attack").Element("range").Element("r"), Is.Not.Null, "a paired tag keeps its children");
        Assert.That(m.Element("attack").Element("damage"), Is.Not.Null);
        Assert.That(d.Descendants().Count(e => e.Name.LocalName is "rangeProperty" or "arrowProperty" or "damageProperty" or "motionProperty"), Is.Zero);
        Assert.That(Ms2.Formats.World.SkillTable.ToSkillRows("<level><motion><motionProperty"), Is.EqualTo("<level><motion><motionProperty"), "text that does not parse is left as it is");
    }

    /// <summary>The shapes of the real files (the numbers are printed): none of the four Property elements is left after the mapping, and every motionProperty sat inside a motion.</summary>
    [Test]
    [GameData]
    public void TheRealFilesHaveNoPropertyElementLeft() {
        using var packs = Packs();
        int files = 0, motions = 0, bare = 0, withProp = 0, attrOnly = 0, selfClosing = 0, pairedProp = 0, strayMp = 0, left = 0;
        foreach (var e in packs.List("Xml").Where(n => Ms2.Formats.World.SkillTable.PerSkillId(n) != null)) {
            string text = Ms2.Formats.Text.PackXml.Text(packs.Read("Xml", e));
            files++;
            System.Xml.Linq.XDocument d;
            try { d = System.Xml.Linq.XDocument.Parse(text); } catch { continue; }
            foreach (var m in d.Descendants("motion")) {
                motions++;
                var mp = m.Elements("motionProperty").ToList();
                if (mp.Count > 0) withProp++; else if (m.HasAttributes) attrOnly++;
                if (mp.Count > 0 && !m.HasAttributes) bare++;
            }
            foreach (var x in d.Descendants().Where(x => x.Name.LocalName is "rangeProperty" or "arrowProperty" or "damageProperty" or "pauseProperty" or "motionProperty")) {
                if (x.HasElements || x.Nodes().Any()) pairedProp++; else selfClosing++;
                if (x.Name.LocalName == "motionProperty" && x.Parent?.Name.LocalName != "motion") strayMp++;
            }
            Ms2.Formats.World.SkillTable.ToSkillRows(d);
            left += d.Descendants().Count(x => x.Name.LocalName is "rangeProperty" or "arrowProperty" or "damageProperty" or "pauseProperty" or "motionProperty");
        }
        TestContext.Out.WriteLine($"files {files} motions {motions} motionProperty-child {withProp} (bare motion {bare}) attributes-only {attrOnly} property elements empty {selfClosing} with content {pairedProp} motionProperty outside a motion {strayMp} left after mapping {left}");
        Assert.That(strayMp, Is.Zero);
        Assert.That(left, Is.Zero);
    }

    [Test]
    public void TheSkillTableReadsOnceWhenThreadsAskTogether() {
        int reads = 0;
        var t = new Ms2.Ui.Skills.SkillDataTable(() => { System.Threading.Interlocked.Increment(ref reads); System.Threading.Thread.Sleep(50);
            return new[] { System.Xml.Linq.XDocument.Parse("<ms2><skill id=\"5\"><basic/><level value=\"1\"/></skill></ms2>") }; },
            (_, _, _) => new List<System.Xml.Linq.XElement>());
        System.Threading.Tasks.Parallel.For(0, 8, i => { if (i == 0) t.Load(); else Assert.That(t.GetSkillData(5), Is.Not.Null); });
        Assert.That(reads, Is.EqualTo(1), "one read, the others wait for it");
    }
}
