using System.Numerics;
using Ms2.Formats.Text;
using Ms2.Formats.Tests;
using Ms2.Formats.World;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The small tables read from the file's bytes, with everything a row may hold that the game's own files rarely do: single quotes,
/// entities, comments, spaces and signs before a number, an empty and a missing attribute, lists with an empty part, one id twice. Each is
/// asked twice, of a file the byte reader takes and of one that goes to the document reader (a DOCTYPE): both give the same values.
/// </summary>
[NonParallelizable]
[TestFixture("")]
[TestFixture("<!DOCTYPE ms2>")]
public class OddTableRowsTests(string head)
{
    string Doc(string rows) => $"\uFEFF<?xml version=\"1.0\" encoding=\"utf-8\"?>\n{head}<!-- a > b --><ms2>{rows}</ms2>\n<!-- end -->";
    const string Off = "feature='NoSuchFeature_'", Elsewhere = "locale=\"XX\"";

    TableXml Read(string rows)
    {
        var x = TableXml.Read(System.Text.Encoding.UTF8.GetBytes(Doc(rows)));
        Assert.That(x.Plain, Is.EqualTo(head == ""), "the reader this case is for");
        return x;
    }

    [Test]
    public void MagicPaths()
    {
        using var x = Read("""
            <type id=' +7'><!-- c --><move delayTime=" 1.5 " vel='-2e1' distance='x' fireNode='a &amp; &#x41;&lt;' fireFixedPosition="1,-2,,+3," fireOffsetPosition="1,2"
              direction="" controlValue0=",4, 5,6" controlValue1="1,2,3,4" controlEndOffsetValue="1,x,3" explosionByDestroy="NO" piercingAttackInterval="-1"/><other/>
              <move rotation="" direction="0,0,2" catmullrom="3abc" ignoreCancelAtSpawnTime="yes" lookAtType="4294967297"></move></type>
            <type id="8"><move vel="1"/></type><type id="8"><move vel="2"/></type><type id="9"/><type id="0"><move vel="5"/></type><x><type id="10"><move/></type></x>
            """);
        var t = new MagicPathTable(x);
        var a = t.Get(7, 0);
        Assert.Multiple(() =>
        {
            Assert.That((a.DelayTime, a.Velocity, a.Distance, a.LifeTime), Is.EqualTo((1.5f, -20f, 0f, 0f)));
            Assert.That(a.FireNode, Is.EqualTo("a & A<"));
            Assert.That(a.FireFixed, Is.EqualTo(new Vector3(1, -2, 3)), "empty parts do not count");
            Assert.That(a.FireOffset, Is.EqualTo(Vector3.Zero), "two parts are no point");
            Assert.That(a.Direction, Is.EqualTo(Vector3.UnitY), "an empty direction is the constructor's");
            Assert.That(a.Control0, Is.EqualTo(new Vector3(4, 5, 6)));
            Assert.That(a.Control1, Is.EqualTo(Vector3.Zero), "four parts are no point");
            Assert.That(a.ControlEnd, Is.EqualTo(new Vector3(1, 0, 3)));
            Assert.That((a.Rotation, a.ExplosionByDestroy, a.PiercingAttackInterval), Is.EqualTo((1, false, uint.MaxValue)));
        });
        var b = t.Get(7, 1);
        Assert.Multiple(() =>
        {
            Assert.That((b.Rotation, b.CatmullRom, b.LookAtType, b.IgnoreCancelAtSpawnTime, b.ExplosionByDestroy), Is.EqualTo((0, 3, 1, true, true)));
            Assert.That(b.Direction, Is.EqualTo(Vector3.UnitZ));
            Assert.That(b.FireNode, Is.Empty);
            Assert.That(t.Get(7, 2), Is.EqualTo(a), "two moves");
            Assert.That(t.Get(8, 0).Velocity, Is.EqualTo(2), "the last row of an id counts");
            Assert.That(t.Get(9, 0), Is.Null);
            Assert.That(t.Get(10, 0), Is.Null, "a type below another element is none");
            Assert.That(t.Get(0, 0).Velocity, Is.Zero, "id 0 is the empty path");
        });
    }

    [Test]
    public void MergeOptions()
    {
        const string rows = """
            <mergeOption id='5'><slot part=' 13'><option optionName='pap' min='-1' idx0_max=' +4' idx1_max="9" idx2_max="" idx3_max="12"/></slot>
              <slot part='13'><option optionName='pap' idx0_max="99"/></slot><slot part="14"><option optionName='nothing' idx0_max="1"/></slot><slot><option optionName='a&amp;b'/></slot></mergeOption>
            <mergeOption id=''><slot part='13'/></mergeOption>
            <mergeOption id='6'><mergeStep><slot part="1"><option optionName="pap_rate_base" idx0="0.0125, 2 " idx1="3"/></slot></mergeStep><mergeStep><slot part='2'/></mergeStep></mergeOption>
            """;
        using var x = Read(rows);
        using var materials = Read("<mergeOption id=\"22\"><slot part=\"\"><option optionName='pap' idx0_max='7'/></slot></mergeOption>");
        var t = new ItemMergeOptionTable(x, (p, c, _) => p.Elements(c).ToList(), n => n == "pap" ? 4 : -1, n => n == "a&b" ? 21 : 0, materials);
        IReadOnlyList<ItemMergeOptionTable.Option> Find(int id, int part) =>
            t.Find(new ItemData { Type = 1, Subtype = part }, new ItemData { Id = 1, Type = 0x13, Subtype = 1, Param1 = id });
        Assert.Multiple(() =>
        {
            Assert.That(Find(5, 13), Is.EqualTo(new[] { new ItemMergeOptionTable.Option(4, 0, 0, 9, 5, 9) }), "the first slot of a part counts, up to its first empty step");
            Assert.That(Find(5, 14), Is.Null, "an option of no known name");
            Assert.That(Find(5, 0), Is.EqualTo(new[] { new ItemMergeOptionTable.Option(-1, 21, 0, 0, 0, 0) }));
            Assert.That(Find(6, 1), Is.EqualTo(new[] { new ItemMergeOptionTable.Option(4, 0, 13, 2000, 13, 2000) }));
            Assert.That(Find(6, 2), Is.Empty);
            Assert.That(Find(0, 13), Is.Null, "a row without an id is no row");
            Assert.That(t.Find(null, new ItemData { Id = 22, Type = 0x13, Subtype = 22 }), Is.EqualTo(new[] { new ItemMergeOptionTable.Option(4, 0, 1, 7, 1, 7) }));
        });
    }

    [Test]
    public void BreakIngredientsRewardPreviewsAndQuestScripts()
    {
        using var pack = new SmallPack(
            ("table/itembreakingredient.xml", Doc($"""
                <item ItemID=' 1' IngredientItemID1='&#49;0' IngredientCount1=" +2" IngredientItemID2="11" IngredientCount2="3" IngredientItemID3="12" IngredientItemID4="13" IngredientCount4="1"/>
                <item ItemID="2" {Off} IngredientItemID1="10" IngredientCount1="1"/><item ItemID="3" {Elsewhere} IngredientItemID1="10" IngredientCount1="1"/>
                <item ItemID="4" feature='' locale="" IngredientItemID1="10" IngredientCount1="1"/><item ItemID="4"/><item ItemID="" IngredientItemID1="10" IngredientCount1="1"/>
                """)),
            ("table/rewardpreview_boss.xml", Doc("<preview id='x'><item itemID='1'/></preview><preview id=' -1'/><preview id='0'><item itemID='2'/></preview>")),
            ("table/rewardpreview_dungeon.xml", Doc($"""
                <preview id="0"><item itemID="1"/></preview><preview id="7"><item itemID="9"/></preview><preview id='7'><!-- the later row counts -->
                  <item itemID='20' grade="-1" count=" 3x" itemTag='NEW' reqJobs="1,,x,20," reqLevel="10-70000"/><item itemID="21" {Off}/><item itemID="22" {Elsewhere}/><item itemID='23' reqLevel='1-2-3'/></preview>
                """)),
            ("script/quest/questscript_a.xml", Doc("""
                <quest id=" 5 "><script id="100"><content text='one'/></script><script id="200"><content/><content/></script></quest><quest id="0"><script id="1"/></quest><quest id="5x"><script id="1"/></quest>
                """)),
            ("script/quest/questscript_b.xml", "<ms2><quest id=\"6\"><script id=\"1\"/></quest><quest id="),
            ("script/quest/questscript_c.xml", Doc("<quest id='5'><script id='200'><content/></script><script><content/></script></quest>")));
        using var packs = pack.Open();

        var parts = new ItemBreakIngredientTable(packs, GachaBoxTable.Empty);
        Assert.Multiple(() =>
        {
            Assert.That(parts.BreakItem(1), Is.EqualTo(new[] { (10, 2), (11, 3) }), "up to the first without a count");
            Assert.That(parts.BreakItem(2), Is.Null, "a feature that is off");
            Assert.That(parts.BreakItem(3), Is.Null, "another locale");
            Assert.That(parts.BreakItem(4), Is.Empty, "the last row of an id counts");
            Assert.That(parts.BreakItem(0), Is.Null);
        });

        var rewards = new RewardPreviewTable(packs);
        Assert.That(rewards.BossIds, Is.EqualTo(new[] { -1, 0 }));
        Assert.That(rewards.DungeonIds, Is.EqualTo(new[] { 7 }));
        var items = rewards.GetDungeon(7);
        Assert.Multiple(() =>
        {
            Assert.That(items.Select(i => i.ItemId), Is.EqualTo(new[] { 20, 23 }));
            Assert.That((items[0].Rank, items[0].Count, items[0].Tag), Is.EqualTo((-1, 3, RewardPreviewItemTag.New)));
            Assert.That(items[0].ReqJobs, Is.EqualTo(new[] { 1, 0, 0, 20, 0 }));
            Assert.That((items[0].ReqLevelLow, items[0].ReqLevelHigh), Is.EqualTo((10, 70000 & 0xffff)));
            Assert.That((items[1].ReqLevelLow, items[1].ReqLevelHigh, items[1].ReqJobs.Count), Is.EqualTo((0, 0, 0)));
        });

        var quests = new QuestScriptTable(packs, (e, c, k) => FeatureElements.Collect(packs, e, c, k));
        Assert.Multiple(() =>
        {
            Assert.That(quests.QuestIds(), Is.EqualTo(new[] { 5 }), "a broken file is left out whole");
            Assert.That(quests.ScriptIds(5), Does.Contain(100).And.Contain(200));
            Assert.That(quests.Find(5, 200).Contents, Has.Count.EqualTo(1), "the later file's script counts");
            Assert.That(quests.Find(5, 100).Contents, Has.Count.EqualTo(1));
        });
    }
}
