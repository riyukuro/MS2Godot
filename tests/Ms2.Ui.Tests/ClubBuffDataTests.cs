using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The club buff table (CClubDataTable::LoadClubBuff, Table/clubBuff.xml) and the club buff box's list (FUN_141a05f30) on each
/// data set: every row is found by its id and by its effect, and each row with level data gives a dropdown row with its name
/// and icon. Needs MS2_DATA; the CI's two data sets run it on both regions.
/// </summary>
[DataFixture]
public class ClubBuffDataTests
{
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables() => tables ??= GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");

    [Test, GameData]
    public void EveryClubBuffIsFoundByIdAndEffect()
    {
        var t = Tables().ClubBuffs;
        Assert.That(t.Rows, Is.Not.Empty);
        Assert.That(t.Rows.Select(r => r.Id), Is.Ordered.And.Unique);
        Assert.That(t.First, Is.SameAs(t.Rows[0]));
        foreach (var r in t.Rows)
        {
            Assert.That(r.EffectId, Is.GreaterThan(0), $"row {r.Id}: the effect id with its trailing blank");
            Assert.That(t.FindById(r.Id), Is.SameAs(r));
            Assert.That(t.FindByEffect(r.EffectId, r.EffectLevel), Is.SameAs(r));
        }
        Assert.That(t.FindById(0), Is.Null);
    }

    [Test, GameData]
    public void TheClubBuffBoxListsEveryBuffWithItsNameAndIcon()
    {
        var tb = Tables();
        var m = new UiModel(tb) { HasLocalPlayer = true };
        var first = tb.ClubBuffs.First;
        var box = new MessageBoxData(0x25) { Extra = "clubbuff", BuffId = first.EffectId, BuffLevel = first.EffectLevel, BuffDesc = "d" };
        var o = box.FillObj(false, false, m);
        var list = ((List<object>)o["dropdownList"]).Cast<Dictionary<string, object>>().ToList();
        Assert.That(list, Has.Count.EqualTo(tb.ClubBuffs.Rows.Count), "every buff has its level data");
        for (int i = 0; i < list.Count; i++)
        {
            var r = tb.ClubBuffs.Rows[i];
            Assert.That(list[i]["effectID"], Is.EqualTo((uint)r.EffectId));
            Assert.That(list[i]["level"], Is.EqualTo(r.EffectLevel));
            Assert.That((string)list[i]["label"], Is.Not.Empty, $"buff {r.EffectId} name");
            Assert.That((string)list[i]["buffIcon"], Is.Not.Empty, $"buff {r.EffectId} icon");
        }
        Assert.That(o["buffDesc"], Is.EqualTo("d"));
        Assert.That((string)o["buffIcon"], Is.EqualTo(list[0]["buffIcon"]));
    }
}
