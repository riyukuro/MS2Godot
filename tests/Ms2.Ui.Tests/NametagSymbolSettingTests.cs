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
}
