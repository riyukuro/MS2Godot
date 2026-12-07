using System;
using System.Collections.Generic;
using Ms2.Formats.Text;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[DataFixture]
public sealed class NoticePvpStringTests
{
    [Test]
    public void PvpStringIds_CoversAll31ClientEntries()
    {
        Assert.That(PvpStringIds.Count, Is.EqualTo(31));
        Assert.That(PvpStringIds.Key(0), Is.EqualTo("s_empty_string_PVP"));
        Assert.That(PvpStringIds.Key(1), Is.EqualTo("s_dualwin1"));
        Assert.That(PvpStringIds.Key(12), Is.EqualTo("s_dualwinnermessage"));
        Assert.That(PvpStringIds.Key(30), Is.EqualTo("s_teamprepare"));
        Assert.That(PvpStringIds.Key(-1), Is.Null);
        Assert.That(PvpStringIds.Key(31), Is.Null);
    }

    [Test, GameData]
    public void NoticeController_Kind3ResolvesAndFormatsPvpStringsFromGameData()
    {
        var tables = new GameTables(TestData.Packs(DataSets.Dir()), "kr", "en");
        Assert.That(tables.PvpTexts.Count, Is.GreaterThanOrEqualTo(25));

        int withPlaceholder = -1;
        foreach (var kv in tables.PvpTexts)
            if (kv.Value.Contains("{0}")) { withPlaceholder = kv.Key; break; }
        Assert.That(withPlaceholder, Is.GreaterThan(0));

        var notices = new NoticeController { Tables = tables };
        Assert.That(notices.Text(new StringIdText(true, 3, 12, Array.Empty<string>(), "")), Is.Not.Empty);

        string formatted = notices.Text(new StringIdText(true, 3, withPlaceholder, new[] { "Hero" }, ""));
        Assert.That(formatted, Is.Not.Empty);
        Assert.That(formatted, Does.Contain("Hero"));

        string routed = null;
        notices.ChatLine = (msg, _) => routed = msg;
        notices.OnNotice(new NoticeMessage(4, 1, new StringIdText(true, 3, withPlaceholder, new[] { "Hero" }, ""), 0, 0));
        Assert.That(routed, Does.Contain("Hero"));
    }

    [Test]
    public void NoticeController_Kind5Flags40_InvokesForcedQuitBeforeMessageBox()
    {
        var order = new List<string>();
        var notices = new NoticeController
        {
            ForcedQuit = () => order.Add("quit"),
            MessageBox = (text, tag) => order.Add($"box:{text}:{tag}"),
        };

        notices.OnNotice(new NoticeMessage(5, 0x40, new StringIdText(false, 0, 0, Array.Empty<string>(), "disconnected"), 0, 0));
        Assert.That(order, Is.EqualTo(new[] { "quit", "box:disconnected:" }));
    }
}
