using System.Xml.Linq;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The boss reward preview (CRewardPreviewTable::LoadBoss, UIBossRewardPreviewDialog 0x4efb, WorldMapManager::BuildNpcRewardPreview),
/// needs MS2_DATA: every boss row of table/rewardpreview_boss.xml, the row id parse, SetNpcId's refusals, the dialog over the real
/// movie (title, portrait, the hidden exp and meso, the bag and the preview's bindings), the tooltip members and the openers.
/// No language's strings are compared beyond the data's own.
/// </summary>
[DataFixture]
public class BossRewardPreviewTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static NpcTable npcs { get => npcsBySet.Value; set => npcsBySet.Value = value; }
    static readonly PerDataSet<NpcTable> npcsBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static void Packs()
    {
        if (packs != null) return;
        var d = DataSets.Dir();
        packs = TestData.Packs(d);
        src = TestData.Movies(packs);
        npcs = NpcTable.For(packs, "en");
        tables = new GameTables(packs, "en");
    }

    static List<int> BossIds()
    {
        Packs();
        return tables.RewardPreviews.BossIds.ToList();
    }

    static int FirstBoss()
    {
        var ids = BossIds();
        if (ids.Count == 0) Assert.Ignore("no boss reward preview in this data");
        return ids[0];
    }

    /// <summary>A job group and level that make the row's first item valid (its first required job, its lowest level).</summary>
    static (int Job, int Level) ValidFor(IReadOnlyList<RewardPreviewItem> row)
    {
        var e = row.FirstOrDefault();
        if (e == null) return (1, 1);
        return (e.ReqJobs.Count > 0 ? e.ReqJobs[0] : 1, Math.Max(1, e.ReqLevelLow));
    }

    static UiModel Model(int job = 1, int level = 1, bool feature = true, bool player = true)
    {
        Packs();
        var m = new UiModel(tables) { HasLocalPlayer = player };
        m.Player.JobGroup = job;
        m.Player.Level = level;
        if (feature) m.Features.Add(NpcRewardPreview.Feature);
        return m;
    }

    [Test]
    [GameData]
    public void EveryBossRowIsABossTheDialogTakes()
    {
        // LoadBoss keys the rows by npc id; SetNpcId (@0x140f25ad0) takes an npc of class 4 or 6 with a row. Every row of the data:
        // the npc exists, is a boss and the dialog takes it; its valid items for a player its first item fits are made
        var ids = BossIds();
        TestContext.Out.WriteLine($"boss rows: {ids.Count}");
        if (ids.Count == 0) Assert.Ignore("no boss reward preview in this data");
        var notTaken = new List<string>();
        int made = 0, items = 0;
        foreach (int id in ids)
        {
            var row = tables.RewardPreviews.GetBoss(id);
            Assert.That(row, Is.Not.Null, $"npc {id}");
            var c = new BossRewardPreviewDialogController { Npcs = npcs, Previews = tables.RewardPreviews };
            if (!c.SetNpcId(id)) { notTaken.Add($"{id} class {npcs.Find(id)?.Class.ToString() ?? "no npc"}"); continue; }
            Assert.That(c.NpcId, Is.EqualTo(id));
            var (job, level) = ValidFor(row);
            foreach (var e in RewardPreviewTable.GetValid(row, job, level))
            {
                items++;
                if (Item.Create(tables.Items, e.ItemId, e.Rank) != null) made++;
            }
        }
        TestContext.Out.WriteLine($"not taken: {notTaken.Count} [{string.Join(", ", notTaken)}]; valid items {items}, made {made}");
        Assert.That(notTaken, Is.Empty, "every boss row's npc is a class 4 or 6 npc");
        Assert.That(items, Is.GreaterThan(0));
        Assert.That(made, Is.EqualTo(items), "every valid preview item has item data");
    }

    [Test]
    public void TheRowIdIsReadAsUnsigned()
    {
        // XmlGetAttr(row, "id", unsigned&) is sscanf "%u": leading space and a sign are taken, digits stop at the first other
        // character, no digit at all (or no id) skips the row
        static int? Id(string s) => RewardPreviewTable.BossId(s == null ? new XElement("preview") : new XElement("preview", new XAttribute("id", s)));
        Assert.That(Id("23000094"), Is.EqualTo(23000094));
        Assert.That(Id(" 23000013"), Is.EqualTo(23000013));
        Assert.That(Id("+7"), Is.EqualTo(7));
        Assert.That(Id("12abc"), Is.EqualTo(12));
        Assert.That(Id("-1"), Is.EqualTo(-1));
        Assert.That(Id("4294967295"), Is.EqualTo(-1));
        Assert.That(Id(""), Is.Null);
        Assert.That(Id("abc"), Is.Null);
        Assert.That(Id("-"), Is.Null);
        Assert.That(Id(null), Is.Null);
    }

    [Test]
    [GameData]
    public void SetNpcIdRefusesANpcThatIsNotABossWithARow()
    {
        Packs();
        var c = new BossRewardPreviewDialogController { Npcs = npcs, Previews = tables.RewardPreviews };
        var bosses = BossIds().ToHashSet();
        var plain = npcs.Rows.First(r => r.Class is not (4 or 6));
        Assert.That(c.SetNpcId(plain.Id), Is.False, "not a boss");
        if (npcs.Rows.FirstOrDefault(r => r.Class is 4 or 6 && !bosses.Contains(r.Id)) is { } noRow)
            Assert.That(c.SetNpcId(noRow.Id), Is.False, $"boss {noRow.Id} without a row");
        Assert.That(c.SetNpcId(0), Is.False, "no npc");
        Assert.That(c.NpcId, Is.Zero);
        Assert.That(new BossRewardPreviewDialogController { Previews = tables.RewardPreviews }.SetNpcId(bosses.FirstOrDefault()), Is.False, "no npc table");
    }

    sealed class Rig
    {
        public readonly BossRewardPreviewDialogController C;
        public readonly UiModel Model;
        public readonly UiHost Host;
        public readonly Runtime RT;

        public Rig(int npc, UiModel model)
        {
            Model = model;
            C = new BossRewardPreviewDialogController { Npcs = npcs, Previews = tables.RewardPreviews };
            Assert.That(C.SetNpcId(npc), Is.True, $"npc {npc}");
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            RT = rt;
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) p.Tick();
        }

        public object Preview => Host.Child("m_rewardPreview");
        public bool Visible(string name) => Rt.ToBoolean(Host.Get(Host.Child(name, Preview), "visible"));

        /// <summary>m_rewardPreview's children by index: name and binding (RewardPreview.set_rewardId).</summary>
        public List<(string Name, string Binding)> Children()
        {
            var l = new List<(string, string)>();
            var preview = Preview;
            int n = (int)Rt.ToNumber(Host.Get(preview, "numChildren"));
            for (int i = 0; i < n; i++)
            {
                var ch = Host.Invoke(preview, "getChildAt", i);
                l.Add((Rt.ToString(Host.Get(ch, "name")), Rt.IsNullish(Host.Get(ch, "binding")) ? null : Rt.ToString(Host.Get(ch, "binding"))));
            }
            return l;
        }
    }

    [Test]
    [GameData]
    public void TheDialogShowsTheBossItemsOverTheMovie()
    {
        int npc = FirstBoss();
        var row = tables.RewardPreviews.GetBoss(npc);
        var (job, level) = ValidFor(row);
        var r = new Rig(npc, Model(job, level));
        var n = npcs.Find(npc);
        // OnLoadComplete: the root's iconPath (the portrait), the title (s_worldmap_search_map_title, name with title, level or "??")
        string key = r.Model.Tables.Common("s_worldmap_search_map_title") ?? "";
        string name = r.Model.Tables.NpcNameWithTitle(npc) ?? "";
        object lvl = n.HideHpBarLevel ? "??" : (object)(ushort)n.Level;
        Assert.That(r.Host.Get(r.Host.Child("m_title"), "text"), Is.EqualTo(ClientFormat.Format(key, name, lvl)));
        // the refresh: exp, meso and the meso icon hidden
        Assert.That(r.Visible("m_exp"), Is.False);
        Assert.That(r.Visible("m_meso"), Is.False);
        Assert.That(r.Visible("m_mesoIcon"), Is.False);
        // the bag: 18 slots "BossRewardPreviewDialog.<i>", the valid items in the data's order, empty past them
        var expect = RewardPreviewTable.GetValid(row, job, level).Select(e => Item.Create(r.Model.Tables.Items, e.ItemId, e.Rank))
            .Where(i => i != null).Select(i => (i.ItemId, i.Rarity)).Take(BossRewardPreviewDialogController.SlotCount).ToList();
        Assert.That(expect, Is.Not.Empty);
        Assert.That(r.C.Items.Select(i => (i.ItemId, i.Rarity)), Is.EqualTo(expect));
        Assert.That(r.C.Slots, Is.EqualTo(Enumerable.Range(0, BossRewardPreviewDialogController.SlotCount).Select(i => $"BossRewardPreviewDialog.{i}")));
        for (int i = 0; i < r.C.Slots.Count; i++)
        {
            var s = r.Model.ItemSlots[r.C.Slots[i]];
            Assert.That(s.Item, i < r.C.Items.Count ? Is.SameAs(r.C.Items[i]) : Is.Null, r.C.Slots[i]);
        }
        // the root's rewardId: the movie's RewardPreview binds its 18 item icons to "<rewardId>.<n>" from 0, in child order, so
        // the bag's first item is in the first icon; its other children (two clips and m_rewardInfo) get none
        Assert.That(r.RT.Errors, Is.Empty);
        var children = r.Children();
        TestContext.Out.WriteLine("children: " + string.Join(", ", children.Select(c => $"{c.Name}={c.Binding}")));
        var bound = children.Where(c => !string.IsNullOrEmpty(c.Binding)).Select(c => c.Binding).ToList();
        Assert.That(bound, Is.EqualTo(r.C.Slots));
        Assert.That(children.Single(c => c.Name == "m_rewardInfo").Binding, Is.Null.Or.Empty);
        r.Host.Set(r.Host.Entity, "rewardId", "Other");
        Assert.That(r.Children()[0].Binding, Is.EqualTo("Other.0"), "the bindings come from rewardId");
        r.Host.Set(r.Host.Entity, "rewardId", BossRewardPreviewDialogController.Name);
        Assert.That(r.RT.Errors.Where(e => !e.StartsWith("get binding:")), Is.Empty, "only the probe's reads of the text fields' binding");
        // close (vfunc_67): the npc and the bag dropped
        r.C.Close();
        Assert.That(r.C.NpcId, Is.Zero);
        Assert.That(r.C.Slots, Is.Empty);
        Assert.That(r.Model.ItemSlots.ContainsKey("BossRewardPreviewDialog.0"), Is.False);
    }

    /// <summary>Making an item reads its row: a boss with four times as many rewards as slots makes one item per slot, the first ones.</summary>
    [Test]
    [GameData]
    public void NoItemIsMadeWithoutASlot()
    {
        const int slots = BossRewardPreviewDialogController.SlotCount;
        var (npc, job, level) = tables.RewardPreviews.BossIds.Select(id => (id, ValidFor(tables.RewardPreviews.GetBoss(id))))
            .Select(b => (b.id, b.Item2.Item1, b.Item2.Item2))
            .MaxBy(b => RewardPreviewTable.GetValid(tables.RewardPreviews.GetBoss(b.id), b.Item2, b.Item3).Count);
        var valid = RewardPreviewTable.GetValid(tables.RewardPreviews.GetBoss(npc), job, level);
        if (valid.Count <= slots) Assert.Ignore($"no boss of this data has more than {slots} rewards for one character (most: {valid.Count})");
        var r = new Rig(npc, Model(job, level));
        Assert.That(r.C.Items, Has.Count.EqualTo(slots), $"boss {npc} has {valid.Count}");
        Assert.That(r.C.Items.Select(i => i.ItemId), Is.EqualTo(valid.Take(slots).Select(i => i.ItemId)));
        Assert.That(r.C.ItemIds(r.Model), Is.EqualTo(r.C.Items.Select(i => i.ItemId)), "what the opener has read first");
    }

    [Test]
    [GameData]
    public void TheBagIsEmptyWithoutALocalPlayer()
    {
        // SlotBag FUN_140f25400 returns before GetBoss without a local player: 18 empty slots
        var r = new Rig(FirstBoss(), Model(player: false));
        Assert.That(r.C.Items, Is.Empty);
        Assert.That(r.C.ItemIds(r.Model), Is.Empty);
        Assert.That(r.C.Slots, Has.Count.EqualTo(BossRewardPreviewDialogController.SlotCount));
        Assert.That(r.C.Slots.Select(s => r.Model.ItemSlots[s].Item), Is.All.Null);
    }

    [Test]
    [GameData]
    public void TheTooltipRewardCarriesTheValidItems()
    {
        // BuildNpcRewardPreview (@0x141b99dc0): "reward".previewItems one {itemGrade, itemSkin, iconPath} per valid item with data,
        // in the data's order, and enableLClick common 0x764
        int npc = FirstBoss();
        var row = tables.RewardPreviews.GetBoss(npc);
        var (job, level) = ValidFor(row);
        var m = Model(job, level);
        var b = NpcRewardPreview.Build(m, npc);
        Assert.That(b, Is.Not.Null);
        Assert.That(b["enableLClick"], Is.EqualTo(m.Tables.Common(NpcRewardPreview.EnableLClickCommon) ?? ""));
        var reward = (Dictionary<string, object>)b["reward"];
        var list = (List<object>)reward["previewItems"];
        var valid = RewardPreviewTable.GetValid(row, job, level).Where(e => m.Tables.Items.Get(e.ItemId) != null).ToList();
        Assert.That(list, Has.Count.EqualTo(valid.Count));
        for (int i = 0; i < valid.Count; i++)
        {
            var d = (Dictionary<string, object>)list[i];
            var data = m.Tables.Items.Get(valid[i].ItemId);
            Assert.That(d["itemGrade"], Is.EqualTo(valid[i].Rank));
            Assert.That(d["itemSkin"], Is.EqualTo(data.HasSkinType));
            Assert.That(d["iconPath"], Is.EqualTo(data.IconPath));
        }
        // Apply copies the members in over what the tooltip had
        var tip = new Dictionary<string, object> { ["enableLClick"] = "x", ["text"] = "t" };
        NpcRewardPreview.Apply(m, npc, tip);
        Assert.That(tip["enableLClick"], Is.EqualTo(b["enableLClick"]));
        Assert.That(tip.ContainsKey("reward") && tip["text"] is "t", Is.True);
    }

    [Test]
    [GameData]
    public void TheTooltipRewardReturnsEarly()
    {
        int npc = FirstBoss();
        Assert.That(NpcRewardPreview.Build(Model(feature: false), npc), Is.Null, "feature 0x1a off");
        Assert.That(NpcRewardPreview.Build(Model(player: false), npc), Is.Null, "no local player");
        var plain = npcs.Rows.First(r => r.Class is not (4 or 6));
        Assert.That(NpcRewardPreview.Build(Model(), plain.Id), Is.Null, "no boss row");
        Assert.That(NpcRewardPreview.Build(null, npc), Is.Null);
        var tip = new Dictionary<string, object> { ["enableLClick"] = "x" };
        NpcRewardPreview.Apply(Model(feature: false), npc, tip);
        Assert.That(tip, Is.EqualTo(new Dictionary<string, object> { ["enableLClick"] = "x" }), "nothing set when it returns early");
    }

    [Test]
    [GameData]
    public void NoValidItemStillSetsAnEmptyReward()
    {
        // a player no item of the row fits: the reward object is set without previewItems. No boss row of the data limits its
        // items by job or level, so the row here is made: one item for job group 999 only
        int npc = FirstBoss();
        var item = new RewardPreviewItem { ItemId = tables.RewardPreviews.GetBoss(npc)[0].ItemId, Rank = 1 };
        item.ReqJobs.Add(999);
        var m = Model(job: 1);
        var b = NpcRewardPreview.Build(m, new[] { item });
        Assert.That((Dictionary<string, object>)b["reward"], Is.Empty);
        Assert.That(b["enableLClick"], Is.EqualTo(m.Tables.Common(NpcRewardPreview.EnableLClickCommon) ?? ""));
        m.Player.JobGroup = 999;
        Assert.That((List<object>)((Dictionary<string, object>)NpcRewardPreview.Build(m, new[] { item })["reward"])["previewItems"], Has.Count.EqualTo(1));
    }
}
