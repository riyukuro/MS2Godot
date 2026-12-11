using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The GM item create window (uiitemoptioncreatedialog as UIItemOptionCreateDialog, UI 0x4ecd): OnLoadInit's ids
/// (@0x1412d2750), the callbacks (vfunc_28 @0x1412d2980), UpdateItemList (@0x1412d3c10), UpdateRankCombo (@0x1412d33b0) and the
/// create send (FUN_1412d2e50).</summary>
[DataFixture]
public class ItemOptionCreateDialogTests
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

    sealed class Rig
    {
        public ItemOptionCreateDialogController C = new();
        public List<ItemCreateBody> Sent = new();
        public UiModel Model;
        public UiHost Host;
        public Player Player;

        public Rig()
        {
            Packs();
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            C.Send = p => Sent.Add(((ItemCreateRequest)p).Body);
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Player = p;
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) Player.Tick();
        }

        public int Rows(string child) => Host.Child(child) is { } c && Host.Get(c, "dataProvider") is { } dp && !Rt.IsNullish(dp) ? Rt.ToInt32(Host.Get(dp, "length")) : -1;
        public string Label(string child, int i) => Rt.ToString(Host.Get(Host.Invoke(Host.Get(Host.Child(child), "dataProvider"), "requestItemAt", i), "label"));
    }

    [Test, GameData]
    public void LoadReadsTheItemNameIdsAndAnswersEveryCallback()
    {
        var r = new Rig();
        Assert.That(r.Model.Tables.ItemNameIds(), Is.Not.Empty);
        Assert.That(r.C.Rank, Is.EqualTo(1));
        Assert.That(r.Host.Child("m_items"), Is.Not.Null);
        Assert.That(r.Host.Child("m_itemGrade"), Is.Not.Null);
        foreach (var n in new[] { "OnItemChange", "OnItemRank", "OnGroupChange", "OnCreateItem", "OnSearchItem", "OnOptionInit" })
            Assert.That(r.C.OnCallback(n, Array.Empty<object>()), Is.True, n);
        Assert.That(r.C.OnCallback("OnSomethingElse", new object[] { 1 }), Is.False);
        Assert.That(r.Sent, Is.Empty, "no arguments: nothing sent");
    }

    [Test, GameData]
    public void SearchKeepsTheLabelsHoldingTheTextAndGroupsFilterByType()
    {
        var r = new Rig();
        var items = r.Model.Tables.Items;
        int consumable = r.Model.Tables.ItemNameIds().First(id => items.Get(id) is { Type: 2 });
        string text = "[" + consumable + "]";
        Assert.That(r.C.OnCallback("OnSearchItem", new object[] { text }), Is.True);
        Assert.That(r.C.ListedIds, Does.Contain(consumable));
        Assert.That(r.Rows("m_items"), Is.EqualTo(r.C.ListedIds.Count));
        Assert.That(r.Label("m_items", 0), Does.StartWith(text + " [").And.Contain("[Lv."));

        r.C.OnCallback("OnGroupChange", new object[] { "CONSUME" });
        Assert.That(r.C.ListedIds, Does.Contain(consumable));
        Assert.That(r.C.ListedIds.All(id => items.Get(id).Type is 2 or 0x18), Is.True);
        r.C.OnCallback("OnGroupChange", new object[] { "SKILL" });
        Assert.That(r.C.ListedIds.All(id => items.Get(id).IsSkillItem), Is.True);
        r.C.OnCallback("OnGroupChange", new object[] { "CP" });
        Assert.That(r.C.ListedIds, Is.Not.Empty, "a slot group lists the one-slot models with that slot");
        Assert.That(r.C.ListedIds.All(id => r.Model.Tables.ItemModels.Get(items.Get(id).ItemPreset) is { } m && m.SlotTypes.Count < 2), Is.True);
    }

    [Test, GameData]
    public void RankComboOffersTheItemsRankOrOneToSix()
    {
        var r = new Rig();
        var items = r.Model.Tables.Items;
        var ids = r.Model.Tables.ItemNameIds();
        int rankless = ids.First(id => items.Get(id) is { Rank: 0 }), ranked = ids.First(id => items.Get(id) is { Rank: > 0 });
        r.C.OnCallback("OnItemChange", new object[] { (uint)rankless, 3u });
        Assert.That(r.C.ComboRanks, Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6 }));
        Assert.That(r.Rows("m_itemGrade"), Is.EqualTo(6));
        Assert.That(Rt.ToInt32(r.Host.Get(r.Host.Child("m_itemGrade"), "selectedIndex")), Is.EqualTo(2));
        r.C.OnCallback("OnItemChange", new object[] { (uint)ranked, 1u });
        Assert.That(r.C.ComboRanks, Is.EqualTo(new[] { items.Get(ranked).Rank }));
        Assert.That(r.C.Rank, Is.EqualTo(items.Get(ranked).Rank));
    }

    [Test, GameData]
    public void CreateSendsTheItemWithTheCountOneForEquipment()
    {
        var r = new Rig();
        var items = r.Model.Tables.Items;
        var ids = r.Model.Tables.ItemNameIds();
        int equip = ids.First(id => items.Get(id) is { IsEquip: true }), other = ids.First(id => items.Get(id) is { Type: 2 });
        r.C.OnCallback("OnCreateItem", new object[] { (uint)equip, 5u, 4u });
        r.C.OnCallback("OnCreateItem", new object[] { (uint)other, 0u, 2u });
        r.C.OnCallback("OnCreateItem", new object[] { 0u, 5u, 1u });
        Assert.That(r.Sent, Has.Count.EqualTo(2), "an unknown item sends nothing");
        Assert.That((r.Sent[0].ItemId, r.Sent[0].Count, r.Sent[0].Rarity, r.Sent[0].E), Is.EqualTo((equip, 1, (byte)4, 0)));
        Assert.That((r.Sent[1].ItemId, r.Sent[1].Count, r.Sent[1].Rarity), Is.EqualTo((other, 1, (byte)2)));
    }

    [Test, GameData]
    public void TheItemNameIdsAreTheFeatureRowsOnePerId()
    {
        Packs();
        var ids = GameTables.Shared(packs, "en").ItemNameIds();
        Assert.That(ids, Is.Not.Empty);
        Assert.That(ids, Is.Unique, "FUN_14028faa0 keeps one row per id");
    }

    [Test]
    public void TheHotkeyOpensTheWindowForAGmAlone()
    {
        Assert.That(ItemOptionCreateDialogController.HotkeyOpens(0), Is.False, "a player: the retail build has no item maker hotkey");
        Assert.That(ItemOptionCreateDialogController.HotkeyOpens(UserCommands.GmCommandLevel - 1), Is.False);
        Assert.That(ItemOptionCreateDialogController.HotkeyOpens(UserCommands.GmCommandLevel), Is.True, "a GM account");
    }
}
