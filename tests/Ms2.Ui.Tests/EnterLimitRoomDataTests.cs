using System.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The rooms the enter limit notices 13 and 17 (ShowEnterLimitMessage, uidungeonroomdialog.cpp:2240-2257) read: every row of the data.</summary>
[DataFixture]
public class EnterLimitRoomDataTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    [Test]
    [GameData]
    public void EveryRoomsLimitAchievementAndEffectsReachTheNotice()
    {
        packs ??= new PackSet(DataSets.Dir());
        tables ??= GameTables.Shared(packs, "en");
        int withAchieve = 0, withEffects = 0;
        foreach (var data in tables.DungeonRooms.RoomList)
        {
            var room = data;
            if (data.LimitAchieveId != 0)
            {
                withAchieve++;
                var text = EnterLimitNotice.Text(13, room, id => tables.Common(id) ?? "", k => tables.Common(k) ?? "", id => "<ach" + id + ">");
                Assert.That(text, Does.Contain("<ach" + data.LimitAchieveId + ">"), "limit 13 of room " + data.Id);
            }
            if (data.LimitAdditionalEffects.Count != 0)
            {
                withEffects++;
                var text = EnterLimitNotice.Text(17, room, id => tables.Common(id) ?? "", k => tables.Common(k) ?? "", effectName: id => "<e" + id + ">");
                foreach (var id in data.LimitAdditionalEffects)
                {
                    Assert.That(text, Does.Contain("[<e" + id + ">] "), "limit 17 of room " + data.Id);
                    Assert.That(tables.AdditionalDescription(id, 1, "name"), Is.Not.Null.And.Not.Empty, "the level 1 name of effect " + id);
                }
            }
        }
        TestContext.Out.WriteLine($"rooms with a limit achievement: {withAchieve}, with limit effects: {withEffects}");
    }

    [Test]
    [GameData]
    public void EveryReasonTheServerSendsShowsAText()
    {
        packs ??= new PackSet(DataSets.Dir());
        tables ??= GameTables.Shared(packs, "en");
        var room = tables.DungeonRooms.RoomList.First();
        foreach (int reason in new[] { 12, 13, 14, 15, 16, 17, 18 })
        {
            var text = EnterLimitNotice.Text(reason, room, id => tables.Common(id) ?? "", k => tables.Common(k) ?? "", id => "<a>", id => "<e>");
            Assert.That(text, Is.Not.Null.And.Not.Empty, "the notice of enter limit " + reason);
        }
    }
}
