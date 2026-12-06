using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UINameTagSymbolSettingDialog (uinametagsymbolsettingdialog.cpp) over its movie (needs MS2_DATA): the rows the table
/// gives the player, the OK that sends Insignia, the cancel, and the table's order and hidden rule.</summary>
[NonParallelizable]   // sets MsTime's process-wide zone
[DataFixture]
public class NametagSymbolSettingTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static void Packs()
    {
        if (packs != null) return;
        packs = TestData.Packs(DataSets.Dir());
        src = TestData.Movies(packs);
    }

    static readonly NametagSymbols.Player Level21 = new(21, 0, 0, Array.Empty<uint>(), 0);

    static (NametagSymbolSettingController c, UiHost host, List<IOutPacket> sent) Open(ushort current = 0)
    {
        Packs();
        var sent = new List<IOutPacket>();
        var c = new NametagSymbolSettingController { Player = () => Level21, Current = () => current, Send = sent.Add };
        if (packs.FindByFileName("Resource/Gfx", c.Movie + ".gfx") == null) Assert.Ignore("no " + c.Movie + " in this data");
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        p.Translate = k => k.TrimStart('$');
        var host = new UiHost(p, c, new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true });
        Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 10; i++) p.Tick();
        return (c, host, sent);
    }

    [Test]
    [GameData]
    public void TheListHoldsTheTableRowsThatAreNotHidden()
    {
        var (c, h, _) = Open();
        var t = c.Model.Tables.NametagSymbols;
        var expected = t.Ids.Where(id => t.Get(id) != null && !t.IsHiddenFor(id, Level21)).ToList();
        Assert.That(expected, Is.Not.Empty);
        Assert.That(c.Rows, Is.EqualTo(expected), "table order, hidden rows left out");
        var dp = h.Get(h.Child("m_list"), "dataProvider");
        Assert.That(Rt.ToInt32(h.Get(dp, "length")), Is.EqualTo(expected.Count));
    }

    [Test]
    [GameData]
    public void TheWornSymbolIsSelected()
    {
        var (c0, _, _) = Open();
        if (c0.Rows.Count < 2) Assert.Ignore("fewer than two symbols");
        ushort wear = c0.Rows[1];
        var (c, h, _) = Open(wear);
        Assert.That(Rt.ToInt32(h.Get(h.Child("m_list"), "selectedIndex")), Is.EqualTo(1));
        Assert.That(c.Rows[1], Is.EqualTo(wear));
    }

    [Test]
    [GameData]
    public void OkSendsTheKnownIdAndCloses()
    {
        var (c, _, sent) = Open();
        ushort id = c.Rows[0];
        Assert.That(c.OnCallback("onOk", new object[] { (int) id }), Is.True);
        Assert.That(sent, Is.EqualTo(new IOutPacket[] { new InsigniaRequest(id) }));
        Assert.That(c.IsClosed, Is.True);
    }

    [Test]
    [GameData]
    public void OkWithAnUnknownIdSendsNothing()
    {
        var (c, _, sent) = Open();
        Assert.That(c.Model.Tables.NametagSymbols.Exists(0x7ffe), Is.False);
        Assert.That(c.OnCallback("onOk", new object[] { 0x7ffe }), Is.True);
        Assert.That(sent, Is.Empty);
    }

    [Test]
    [GameData]
    public void CancelClosesWithoutSending()
    {
        var (c, _, sent) = Open();
        Assert.That(c.OnCallback("onCancel", Array.Empty<object>()), Is.True);
        Assert.That(sent, Is.Empty);
        Assert.That(c.IsClosed, Is.True);
    }

    [Test]
    [GameData]
    public void AHiddenSymbolIsOneWithHideSymbolAndAnUnmetCondition()
    {
        Packs();
        var t = new GameTables(packs, "en").NametagSymbols;
        foreach (var id in t.Ids)
        {
            var s = t.Get(id)!;
            Assert.That(t.IsHiddenFor(id, Level21), Is.EqualTo(s.HideSymbol != 0 && t.CheckCondition(id, Level21) == 0), $"symbol {id}");
        }
        Assert.That(t.Exists(t.Ids.FirstOrDefault()), Is.EqualTo(t.Ids.Count > 0));
    }

    [Test]
    [GameData]
    public void EachConditionFollowsTheClientRuleAtItsEdge()
    {
        // CheckCondition (@0x1406c5d60, nametagsymboltable.cpp:236): every condition the data uses, met at its threshold and
        // not met one step under it. Server time 2024-06-15; the birthday is the same month or the next one.
        Packs();
        var t = new GameTables(packs, "en").NametagSymbols;
        var titles = t.Ids.Select(t.Get).Where(x => x.Condition == NametagSymbols.Condition.Title).Select(x => x.Code).ToArray();
        long now = new DateTimeOffset(2024, 6, 15, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        long june = new DateTimeOffset(2000, 6, 10, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        long july = new DateTimeOffset(2000, 7, 15, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        var met = new NametagSymbols.Player(50, 100, 50, titles, 1000, now, now + 1, june, 2, 5, new[] { (t.EnchantItemGrade, t.EnchantLevel) });
        var under = new NametagSymbols.Player(49, 99, 49, Array.Empty<uint>(), 999, now, now, july, 1, 4,
            new[] { (t.EnchantItemGrade - 1, t.EnchantLevel), (t.EnchantItemGrade, t.EnchantLevel - 1) });
        var saved = Ms2.Net.MsTime.Save();
        try
        {
            Ms2.Net.MsTime.SetTimeZone(-32400, 0);
            var seen = new HashSet<NametagSymbols.Condition>();
            foreach (var id in t.Ids)
            {
                var c = t.Get(id).Condition;
                seen.Add(c);
                bool rule = NametagSymbols.IsEvaluated(c) && c is not (NametagSymbols.Condition.TencentVip or NametagSymbols.Condition.Tgp)
                    && (c != NametagSymbols.Condition.ReturnUser || t.MentoringShowIcon);
                Assert.That(t.CheckCondition(id, met), Is.EqualTo(rule ? 1u : 0u), $"symbol {id} {c} met");
                Assert.That(t.CheckCondition(id, under), Is.Zero, $"symbol {id} {c} one step under");
            }
            TestContext.Out.WriteLine("conditions: " + string.Join(",", seen));
            Assert.That(seen, Is.Not.Empty);
            Assert.That(NametagSymbols.IsEvaluated(NametagSymbols.Condition.Burning), Is.False, "the burning widget is not fed");
            foreach (var id in t.Ids.Where(i => t.Get(i).Condition == NametagSymbols.Condition.Birthday))
                Assert.That(t.CheckCondition(id, met with { Birthday = 0 }), Is.Zero, "no birthday set");
            foreach (var id in t.Ids.Where(i => t.Get(i).Condition == NametagSymbols.Condition.SurvivalLevel))
                Assert.That(t.IconRanked(id, met with { SurvivalLevel = 30 }), Is.EqualTo(t.Get(id).Icon + "_25"), "the survival step under 30");
        }
        finally { Ms2.Net.MsTime.Restore(saved); }
    }
}
