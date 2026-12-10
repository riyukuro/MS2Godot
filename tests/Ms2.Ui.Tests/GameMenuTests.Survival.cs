using System.Xml.Linq;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The Mushking Royale menu entry: definition 50 "survivalmap" (the restored client's gameeventmanagercli.cpp:877-889) toggles the
/// lobby 0x4fc0, or the pass window 0x4fc1 with feature 160 on; with feature 158 on the game set's ContentsGroup gets the child 50
/// after its IndividualBattle child (gameeventmanagercli.cpp:408-432), once.
/// </summary>
public partial class GameMenuTests
{
    const string SurvivalXml = "<ms2><menuSet type='game'><menu id='ContentsGroup'><child id='Ranking'/><child id='IndividualBattle'/><child id='Pet'/></menu>" +
        "<menu id='CharacterGroup'/></menuSet><menuSet type='gamePad'><menu id='GamePad_ContentsGroup'><child id='SurvivalMap'/></menu></menuSet></ms2>";

    static GameMenuTable SurvivalTable(string xml, params int[] on) => new(XDocument.Parse(xml), f => on.Contains(f), _ => true);

    static int[] ChildIds(GameMenuTable t, int top) => t.FindTopItem(top).Children.Select(c => c.Id).ToArray();

    [Test]
    public void SurvivalEntryOpensTheLobbyOrThePassWindow()
    {
        Assert.That(SurvivalTable(SurvivalXml).Find(50)?.UiId, Is.EqualTo(0x4fc0));
        Assert.That(SurvivalTable(SurvivalXml, 160).Find(50)?.UiId, Is.EqualTo(0x4fc1));
        Assert.That(SurvivalTable(SurvivalXml).FindIdByUiId(0x4fc0), Is.EqualTo(50));
    }

    [Test]
    public void SurvivalChildGoesAfterIndividualBattleWithItsFeature()
    {
        var off = SurvivalTable(SurvivalXml);
        Assert.That(off.FindTopId(50), Is.EqualTo(0));
        var on = SurvivalTable(SurvivalXml, 158);
        Assert.That(on.FindTopId(50), Is.EqualTo(1002));
        Assert.That(ChildIds(on, 1002), Is.EqualTo(new[] { 29, 19, 50, 39 }));
        Assert.That(ChildIds(on, 1001), Is.Empty);
        // a group that already holds it keeps one; one without IndividualBattle gets it at its end
        var held = SurvivalTable("<ms2><menuSet type='game'><menu id='ContentsGroup'><child id='SurvivalMap'/><child id='IndividualBattle'/></menu></menuSet></ms2>", 158);
        Assert.That(ChildIds(held, 1002).Count(i => i == 50), Is.EqualTo(1));
        var end = SurvivalTable("<ms2><menuSet type='game'><menu id='ContentsGroup'><child id='Ranking'/></menu></menuSet></ms2>", 158);
        Assert.That(ChildIds(end, 1002).Last(), Is.EqualTo(50));
    }

    [Test]
    [GameData]
    public void SurvivalEntryOnTheDataSet()
    {
        var t = GameMenuTable.Load(Packs(), FeatureOn);
        bool menu = FeatureOn(158), pass = FeatureOn(160);
        TestContext.Out.WriteLine($"feature 158 {menu}, 160 {pass}, top of 50: {t.FindTopId(50)}");
        Assert.That(t.Find(50)?.UiId, Is.EqualTo(pass ? 0x4fc1 : 0x4fc0));
        if (menu) Assert.That(t.FindTopId(50), Is.EqualTo(1002));
        Assert.That(t.FindTopItem(1002)?.Children.Count(c => c.Id == 50) ?? 0, Is.LessThanOrEqualTo(1));
    }
}
