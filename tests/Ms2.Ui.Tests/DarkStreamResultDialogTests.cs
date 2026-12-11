using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UIDarkStreamResultDialog (0x4ee5, uidarkstreamresultdialog.cpp) over the real movie on both data sets: the result sent as setResult over
/// a bag of the items the table makes (kept until the movie has loaded), SetMode, OnOut's close with its RequestMoveField mode 1 and the bag
/// dropped, and OnViewRanking's two routes by feature.
/// </summary>
[DataFixture]
public class DarkStreamResultDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables()
    {
        if (packs == null)
        {
            var d = DataSets.Dir();
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        return tables;
    }

    /// <summary>Item ids the data has: the first items of its boss reward previews.</summary>
    static List<int> KnownItems()
    {
        var t = Tables();
        var ids = new List<int>();
        foreach (int boss in t.RewardPreviews.BossIds)
            foreach (var e in t.RewardPreviews.GetBoss(boss))
                if (Item.Create(t.Items, e.ItemId, e.Rank) != null && !ids.Contains(e.ItemId)) ids.Add(e.ItemId);
        if (ids.Count < 2) Assert.Ignore("no item data");
        return ids;
    }

    /// <summary>An id no item table has.</summary>
    const int UnknownItem = 2_000_000_000;

    static DarkStreamResult Result(params int[] itemIds) =>
        new(11, 22, 33, 44, 55, itemIds.Select((id, i) => new GuildStorageItem(id, 1, 3 + i, false, false, false, false)).Append(new GuildStorageItem(UnknownItem, 0, 1, false, false, false, false)).ToList());

    sealed class Rig
    {
        public readonly DarkStreamResultDialogController C = new();
        public readonly UiModel Model = new(Tables()) { HasLocalPlayer = true };
        public readonly List<IOutPacket> Sent = new();
        public UiHost Host;
        public Runtime RT;

        public Rig() { C.Send = Sent.Add; }

        public void Load()
        {
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
            RT = rt;
            p.StageW = 1920; p.StageH = 1080;
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, C.Movie + " load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) p.Tick();
        }
    }

    [Test]
    [GameData]
    public void TheResultReadBeforeTheLoadWaitsAndIsSentWhenItLoads()
    {
        var ids = KnownItems();
        var r = new Rig();
        r.C.ReadResult(Result(ids[0], ids[1]));
        Assert.That(r.C.Pending, Is.True, "no movie yet");
        Assert.That(r.C.Slots, Is.Empty);
        r.Load();
        Assert.That(r.C.Pending, Is.False);
        // the entity the item table makes: the ones it does not know are left out
        Assert.That(r.C.Items.Select(i => (i.ItemId, i.Count)), Is.EqualTo(new[] { (ids[0], 3u), (ids[1], 4u) }));
        Assert.That(r.C.Slots, Is.EqualTo(new[] { "DarkStreamResult_Items.0", "DarkStreamResult_Items.1" }));
        Assert.That(r.C.GetBagSlotBindings(DarkStreamResultDialogController.Bag), Is.EqualTo(r.C.Slots));
        Assert.That(r.C.GetBagSlotBindings("other"), Is.Empty);
        foreach (var s in r.C.Slots)
        {
            var slot = r.Model.ItemSlots[s];
            Assert.That((slot.IconType, slot.Flags), Is.EqualTo((0xc15, 0x800)));
        }
        Assert.That(r.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void AResultOnALoadedMovieIsSentAtOnceAndTheOldBagIsDropped()
    {
        var ids = KnownItems();
        var r = new Rig();
        r.Load();
        r.C.SetMode(false);
        r.C.ReadResult(Result(ids[0], ids[1]));
        Assert.That(r.C.Pending, Is.False);
        Assert.That(r.C.Slots.Count, Is.EqualTo(2));
        r.C.ReadResult(Result(ids[1]));
        Assert.That(r.C.Slots, Is.EqualTo(new[] { "DarkStreamResult_Items.0" }));
        Assert.That(r.Model.ItemSlots.Keys.Count(k => k.StartsWith("DarkStreamResult_Items")), Is.EqualTo(1), "the old bag's second slot is gone");
        Assert.That(r.C.Result.Value4, Is.EqualTo(55));
        Assert.That(r.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void SetModeKeepsTheFlagAndCallsTheMovie()
    {
        var r = new Rig();
        r.C.SetMode(true);
        Assert.That(r.C.Mode, Is.True, "kept before the load");
        r.Load();
        Assert.That(r.C.Mode, Is.True, "OnLoadComplete: SetMode(m_bMode)");
        r.C.SetMode(false);
        Assert.That(r.C.Mode, Is.False);
        Assert.That(r.RT.Errors, Is.Empty);
    }

    static byte[] Bytes(IOutPacket p) { var w = new Maple2.PacketLib.Tools.ByteWriter(); p.Write(w); return w.ToArray(); }

    [Test]
    [GameData]
    public void OnOutClosesTellsTheServerAndDropsTheBag()
    {
        var ids = KnownItems();
        var r = new Rig();
        r.Load();
        r.C.ReadResult(Result(ids[0]));
        Assert.That(r.Model.ItemSlots.Keys.Any(k => k.StartsWith("DarkStreamResult_Items")), Is.True);
        Assert.That(r.C.OnCallback("OnOut", Array.Empty<object>()), Is.True);
        Assert.That(r.Sent.Count, Is.EqualTo(1));
        Assert.That(r.Sent[0].Op, Is.EqualTo(Outbound.RequestMoveField));
        Assert.That(Bytes(r.Sent[0]), Is.EqualTo(new byte[] { 1 }), "RequestMoveField mode 1");
        Assert.That(r.Model.ItemSlots.Keys.Any(k => k.StartsWith("DarkStreamResult_Items")), Is.False, "DestroyItemSlotBag");
        Assert.That(r.C.Slots, Is.Empty);
        for (int i = 0; i < 120; i++) r.Host.Player.Tick();
        Assert.That(r.C.IsClosed, Is.True);
    }

    [Test]
    [GameData]
    public void OnViewRankingOpensTheRankingDialogWithFeature3fElseThePageWithFeature3b()
    {
        var r = new Rig();
        var dialogs = new List<int>();
        var pages = new List<string>();
        r.C.RankingRequested += dialogs.Add;
        r.C.RankPageRequested += pages.Add;
        var features = new HashSet<int>();
        r.C.FeatureEnabled = features.Contains;

        Assert.That(r.C.OnCallback("OnViewRanking", Array.Empty<object>()), Is.True, "answered with no feature");
        Assert.That((dialogs.Count, pages.Count), Is.EqualTo((0, 0)));

        features.Add(DarkStreamResultDialogController.RankPageFeature);
        r.C.OnCallback("onviewranking", Array.Empty<object>());
        Assert.That(pages, Is.EqualTo(new[] { "maview:/rank/darkstream" }));
        Assert.That(dialogs, Is.Empty);

        features.Add(DarkStreamResultDialogController.RankingDialogFeature);
        r.C.OnCallback("OnViewRanking", Array.Empty<object>());
        Assert.That(dialogs, Is.EqualTo(new[] { 3 }), "SelectCategory(3, 0)");
        Assert.That(pages.Count, Is.EqualTo(1), "the dialog wins");
        Assert.That(r.Sent, Is.Empty, "a ranking view does not close the result");
    }

    [Test]
    public void AnotherCallIsNotTheDialogs()
    {
        Assert.That(new DarkStreamResultDialogController().OnCallback("OnNothing", Array.Empty<object>()), Is.False);
    }
}
