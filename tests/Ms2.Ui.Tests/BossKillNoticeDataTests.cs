using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The boss kill and assist chat lines (UIMessengerBrowser::FUN_141a22ee0 uimessenger.cpp:2983, FUN_141a22fc0 :2994) over every
/// npc of class 3, 4, 6 and 7 of the data (needs MS2_DATA; the CI's two data sets run it on both regions).
/// </summary>
[DataFixture]
public class BossKillNoticeDataTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static NpcTable npcs { get => npcsBySet.Value; set => npcsBySet.Value = value; }
    static readonly PerDataSet<NpcTable> npcsBySet = new();

    static UiModel Model()
    {
        var m = HudTests.Model();
        if (packs == null)
        {
            packs = TestData.Packs(DataSets.Dir());
            npcs = NpcTable.For(packs, "en");
        }
        return m;
    }

    [Test]
    [GameData]
    public void AKillIsAKillerAndAnNpcNameInASystemLine()
    {
        var m = Model();
        var log = new MessengerBrowser { Model = m };
        string fmt = m.Tables.Common(BossKillNotice.MessageId);
        Assert.That(fmt, Is.Not.Empty);
        var boss = npcs.Rows.First(r => r.Friendly == 0 && r.Class == 4 && m.Tables.NpcName(r.Id).Length > 0);
        log.AddBossKillNotice("Killer", boss.Id);
        Assert.That(log.Logs.Last().Kind, Is.EqualTo(TalkKind.SystemNotice));
        Assert.That(log.Logs.Last().Msg, Does.Contain("Killer").And.Contain(m.Tables.NpcName(boss.Id)));
    }

    [Test]
    [GameData]
    public void AnAssistBonusIsAnNpcNameInASystemLine()
    {
        var m = Model();
        var log = new MessengerBrowser { Model = m };
        Assert.That(m.Tables.Common(BossAssistNotice.MessageId), Is.Not.Empty);
        var boss = npcs.Rows.First(r => r.Friendly == 0 && r.Class == 4 && m.Tables.NpcName(r.Id).Length > 0);
        log.AddBossAssistNotice(boss.Id);
        Assert.That(log.Logs.Last().Kind, Is.EqualTo(TalkKind.SystemNotice));
        Assert.That(log.Logs.Last().Msg, Does.Contain(m.Tables.NpcName(boss.Id)));
    }

    [Test]
    [GameData]
    public void AnUnknownNpcStillGivesALine()
    {
        var m = Model();
        var log = new MessengerBrowser { Model = m };
        Assert.DoesNotThrow(() => log.AddBossKillNotice("Killer", 2_000_000_000));
        Assert.DoesNotThrow(() => log.AddBossAssistNotice(2_000_000_000));
    }

    [Test]
    [GameData]
    public void EveryClass3467NpcOfTheDataNamesItsKillLine()
    {
        var m = Model();
        var log = new MessengerBrowser { Model = m };
        int checkedCount = 0, unnamed = 0;
        foreach (var r in npcs.Rows.Where(r => r.Class is 3 or 4 or 6 or 7))
        {
            string name = m.Tables.NpcNameWithTitle(r.Id);
            if (name.Length == 0) { unnamed++; continue; }   // an npc the string tables don't name has no line text to check
            log.AddBossKillNotice("Killer", r.Id);
            Assert.That(log.Logs.Last().Msg, Does.Contain(name), $"npc {r.Id}");
            log.AddBossAssistNotice(r.Id);
            Assert.That(log.Logs.Last().Msg, Does.Contain(name), $"npc {r.Id}");
            checkedCount++;
        }
        TestContext.WriteLine($"class 3/4/6/7 npcs with a name: {checkedCount}, without: {unnamed}");
        Assert.That(checkedCount, Is.GreaterThan(0));
    }
}
