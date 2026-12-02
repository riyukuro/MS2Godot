using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UITalkManager::FUN_141b1fcf0's talk ui checks (uitalkcinematic.cpp:1419-1426): CNpc::GetTalkUiId of every npc, the dialog's
/// vfunc_73 through CUIService::FUN_141adc7f0, and the close of the shop dialog 0x4e3b.
/// </summary>
[DataFixture]
public class TalkUiGateTests
{
    sealed class Log
    {
        public readonly List<string> Calls = new();
        public TalkUiGate Gate(Func<string, bool> limited = null, Func<int, bool> shutdown = null, bool storeOpen = false, bool dead = false) => new()
        {
            DialogLimited = n => { Calls.Add("limited " + n); return limited?.Invoke(n) ?? false; },
            ContentShutdown = c => { Calls.Add("shutdown " + c.ToString("x")); return shutdown?.Invoke(c) ?? false; },
            StoreOpen = () => { Calls.Add("storeOpen"); return storeOpen; },
            OwnDead = () => { Calls.Add("dead"); return dead; },
            Notice = k => Calls.Add("notice " + k),
            Box = id => Calls.Add("box " + id.ToString("x")),
            CloseDialog = id => Calls.Add("close " + id.ToString("x")),
        };
    }

    [Test]
    public void ANpcWithoutATalkUiChecksNothing()
    {
        var log = new Log();
        Assert.That(log.Gate().Start(0), Is.True);
        Assert.That(log.Calls, Is.Empty);
    }

    [Test]
    public void TheShopDialogCloses_AfterItsCheckPasses()
    {
        var log = new Log();
        Assert.That(log.Gate().Start(0x4e3b), Is.True);
        Assert.That(log.Calls, Is.EqualTo(new[] { "limited ShopDialog", "close 4e3b" }), "the dialog's check first, then RequestCloseDialog(0x4e3b)");
    }

    [Test]
    public void ARefusedShopIsNotClosed()
    {
        var log = new Log();
        Assert.That(log.Gate(limited: n => n == "ShopDialog").Start(0x4e3b), Is.False);
        Assert.That(log.Calls, Is.EqualTo(new[] { "limited ShopDialog", "notice s_tutorial_dialog_limit" }));
    }

    [TestCase(0x4e4a, "MailSendDialog")]
    [TestCase(0x4f55, "BirthdayCardDialog")]
    [TestCase(0x4f50, "AllianceQuestDialog")]
    public void TheBaseDialogsOnlyAskTheGuideLimit(int uiId, string typeName)
    {
        var log = new Log();
        Assert.That(log.Gate().Start(uiId), Is.True);
        Assert.That(log.Calls, Is.EqualTo(new[] { "limited " + typeName }), "no close besides the shop, no state read");
        log.Calls.Clear();
        Assert.That(log.Gate(limited: n => n == typeName).Start(uiId), Is.False);
        Assert.That(log.Calls, Is.EqualTo(new[] { "limited " + typeName, "notice " + GuideManager.DialogLimitNotice }));
    }

    [Test]
    public void TheBankChecksShutdownThenItsOpenState_ThenTheGuideLimit()
    {
        var log = new Log();
        Assert.That(log.Gate().Start(0x4e47), Is.True);
        Assert.That(log.Calls, Is.EqualTo(new[] { "shutdown c", "storeOpen", "limited StoreDialog" }));

        log.Calls.Clear();
        Assert.That(log.Gate(shutdown: c => c == 0xc, storeOpen: true).Start(0x4e47), Is.False);
        Assert.That(log.Calls, Is.EqualTo(new[] { "shutdown c", "notice " + CommonStringIds.Key(0x2f7) }), "content shutdown 0xc shows 0x2f7 and wins over an open bank");

        log.Calls.Clear();
        Assert.That(log.Gate(storeOpen: true).Start(0x4e47), Is.False);
        Assert.That(log.Calls, Is.EqualTo(new[] { "shutdown c", "storeOpen", "box 9e" }), "an open bank shows the box 0x9e");
    }

    [Test]
    public void TheBlackMarketChecksShutdownThenDeath_ThenTheGuideLimit()
    {
        var log = new Log();
        Assert.That(log.Gate().Start(0x4e97), Is.True);
        Assert.That(log.Calls, Is.EqualTo(new[] { "shutdown 7", "dead", "limited BlackMarketDialog" }));

        log.Calls.Clear();
        Assert.That(log.Gate(shutdown: c => c == 7, dead: true).Start(0x4e97), Is.False);
        Assert.That(log.Calls, Is.EqualTo(new[] { "shutdown 7", "notice " + CommonStringIds.Key(0x2f7) }));

        log.Calls.Clear();
        Assert.That(log.Gate(dead: true).Start(0x4e97), Is.False);
        Assert.That(log.Calls, Is.EqualTo(new[] { "shutdown 7", "dead", "notice " + TalkUiGate.DeadKey }));
    }

    [Test]
    public void EveryTalkUiIdHasATypeName()
    {
        foreach (int id in new[] { 0x4e3b, 0x4e47, 0x4e4a, 0x4e97, 0x4f55, 0x4f50 }) Assert.That(TalkUiGate.TypeNameOf(id), Is.Not.Null, $"0x{id:x}");
        Assert.That(TalkUiGate.TypeNameOf(0), Is.Null);
    }

    /// <summary>CNpc::GetTalkUiId (unit_14108e1e0_npcactorandvibrate.cpp:1327-1347) over CNpcData::GetNpcType (npcdata.cpp:893), written out from the raw kind.</summary>
    static int Oracle(int kind, Func<int, bool> officer)
    {
        int type = kind == 1 || (kind > 10 && kind < 30) ? 1 : kind >= 30 && kind < 40 ? 4 : kind;
        switch (type)
        {
            case 3: return 0x4e4a;
            case 2: return 0x4e47;
            case 1: return 0x4e3b;
            case 0x56: return 0x4e97;
            case 0x58: return 0x4f55;
            default: return officer(type) ? 0x4f50 : 0;
        }
    }

    void EveryNpcTypeMapsToTheClientsUiId()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var tables = new GameTables(packs, "en");
        var rows = NpcTable.For(packs).Rows.ToList();
        var perId = new SortedDictionary<int, int>();
        var wrong = new List<string>();
        // with nothing shut down, limited, open or dead, the gate refuses no npc of the data (a quest, shop or bank npc still talks)
        var idle = new TalkUiGate { DialogLimited = _ => false };
        foreach (var row in rows)
        {
            int want = Oracle(row.Kind, tables.Fame.IsOfficerNpc);
            int got = NpcTalkUi.UiIdOf(row.NpcType, tables.Fame.IsOfficerNpc);
            perId[got] = perId.GetValueOrDefault(got) + 1;
            if (want != got) wrong.Add($"npc {row.Id} kind {row.Kind}: want 0x{want:x}, got 0x{got:x}");
            if (got != 0 && TalkUiGate.TypeNameOf(got) == null) wrong.Add($"npc {row.Id}: no type name for 0x{got:x}");
            if (!idle.Start(got)) wrong.Add($"npc {row.Id}: refused by an idle gate");
        }
        TestContext.WriteLine($"{rows.Count} npcs: " + string.Join(", ", perId.Select(p => $"0x{p.Key:x} x{p.Value}")));
        Assert.That(wrong, Is.Empty);
        Assert.That(perId.Keys, Does.Contain(0x4e3b), "the data has shop npcs");
        Assert.That(perId.Keys, Does.Contain(0x4e47), "the data has bank npcs");
        Assert.That(perId.Keys, Does.Contain(0), "the data has npcs without a talk ui");
        Assert.That(rows, Is.Not.Empty);
    }

    [Test, GameData("kms")] public void EveryNpcTypeMapsToTheClientsUiId_Kms() => EveryNpcTypeMapsToTheClientsUiId();
    [Test, GameData("gms2")] public void EveryNpcTypeMapsToTheClientsUiId_Gms2() => EveryNpcTypeMapsToTheClientsUiId();

    void TheRefusalTextsExist()
    {
        var tables = new GameTables(TestData.Packs(DataSets.Dir()), "en");
        foreach (string key in new[] { CommonStringIds.Key(0x2f7), CommonStringIds.Key(TalkUiGate.StoreOpenBox), TalkUiGate.DeadKey, GuideManager.DialogLimitNotice })
        {
            Assert.That(key, Is.Not.Null);
            Assert.That(tables.Common(key), Is.Not.Null.And.Not.Empty, key);
        }
    }

    [Test, GameData("kms")] public void TheRefusalTextsExist_Kms() => TheRefusalTextsExist();
    [Test, GameData("gms2")] public void TheRefusalTextsExist_Gms2() => TheRefusalTextsExist();
}
