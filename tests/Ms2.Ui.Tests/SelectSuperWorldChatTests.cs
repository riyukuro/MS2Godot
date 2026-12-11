using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UISelectSuperWorldChatDialog's list order (GetSuperWorldChatItems then GetWeddingChatItems, uisidepopuptalk_2.cpp).</summary>
public class SelectSuperWorldChatListTests
{
    static Item I(int id, string function) => Item.Create(new ItemData { Id = id, FunctionName = function }, 1);

    [Test]
    public void SuperChatItemsComeFirstThenWeddingChatItemsEachInSlotOrder()
    {
        var bag = new[] { I(1, "WeddingChat"), I(2, "ItemBox"), I(3, "SuperWorldChat"), null, I(4, "WeddingChat"), I(5, "SuperWorldChat") };
        Assert.That(SelectSuperWorldChatController.ChatItems(bag).Select(i => i.ItemId), Is.EqualTo(new[] { 3, 5, 1, 4 }));
    }
}

/// <summary>The super world chat pick dialog (uiselectsuperworldchatdialog, UI id 0x4f58) over the real movie (needs MS2_DATA): the list
/// it fills from the bag's chat items with the selected one marked, and what OK and the close button send. No language's strings are compared.</summary>
[DataFixture]
public class SelectSuperWorldChatTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    const int SuperItem = 20800001;     // a SuperWorldChat item in both data sets

    sealed class Rig
    {
        public SelectSuperWorldChatController C = new();
        public UiModel Model;
        public UiHost Host;
        public List<SuperWorldChatRequest> Sent = new();
        public List<uint> Picks = new();
        public int Closes;

        public Rig(int selected, bool player = true, bool movieSelection = false)
        {
            if (packs == null) { packs = TestData.Packs(DataSets.Dir()); src = TestData.Movies(packs); }
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = player };
            var data = Model.Tables.Items.Get(SuperItem);
            Assume.That(data?.FunctionName, Is.EqualTo("SuperWorldChat"));
            var other = new[] { 20000001, 20000002, 30000001 }.Select(Model.Tables.Items.Get).FirstOrDefault(d => d != null && d.FunctionName != "SuperWorldChat" && d.FunctionName != "WeddingChat");
            var bag = new List<Item> { Item.Create(data, 1) };
            if (other != null) bag.Insert(0, Item.Create(other, 1));
            C.CategoryItems = () => bag;
            C.HaveCount = (id, rarity) => id == SuperItem ? 3 : 0;
            C.SelectedItemId = () => selected;
            C.Send = Sent.Add;
            if (!movieSelection) C.SelectedOverride = () => Picks;
            C.Closing += () => Closes++;
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) p.Tick();
        }
    }

    [Test]
    [GameData]
    public void TheListHoldsTheChatItemsPaddedToEighteenRowsWithTheSelectedMarked()
    {
        var r = new Rig(SuperItem);
        Assert.That(r.C.Rows.Count, Is.EqualTo(SelectSuperWorldChatController.MinRows));
        Assert.That(r.C.Rows[0], Is.EqualTo((SuperItem, true)));
        Assert.That(r.C.Rows.Skip(1).All(x => x == (0, false)), "the rest are empty rows");
        Assert.That(r.C.SlotItems, Is.EqualTo(new Dictionary<uint, int> { [0] = SuperItem }));
        var list = r.Host.Child("m_selectItemList");
        Assert.That(list, Is.Not.Null);
        Assert.That((int)Rt.ToUint32(r.Host.Get(r.Host.Get(list, "dataProvider"), "length")), Is.EqualTo(SelectSuperWorldChatController.MinRows));
        Assert.That(r.Host.RT.Errors, Is.Empty);
        var unmarked = new Rig(0);
        Assert.That(unmarked.C.Rows[0], Is.EqualTo((SuperItem, false)));
    }

    [Test]
    [GameData]
    public void TheMarkedRowIsTheMovieListsSelectionAndOkSendsIt()
    {
        var r = new Rig(SuperItem, movieSelection: true);
        r.C.OnOk();
        Assert.That(r.Sent, Is.EqualTo(new[] { SuperWorldChatRequest.Select(SuperItem) }));
        Assert.That(r.Closes, Is.EqualTo(1));
        var none = new Rig(0, movieSelection: true);
        none.C.OnOk();
        Assert.That(none.Sent, Is.EqualTo(new[] { SuperWorldChatRequest.Clear() }), "nothing picked: the clear");
    }

    [Test]
    [GameData]
    public void OkAndTheCloseButtonSendThePickOrTheClearThenClose()
    {
        var r = new Rig(0);
        r.Picks.Add(0);
        r.C.OnOk();
        Assert.That(r.Sent, Is.EqualTo(new[] { SuperWorldChatRequest.Select(SuperItem) }));
        Assert.That(r.Closes, Is.EqualTo(1));
        var c = new Rig(SuperItem);
        c.C.OnCloseButton();
        Assert.That(c.Sent, Is.EqualTo(new[] { SuperWorldChatRequest.Clear() }), "the close button with nothing picked clears");
        Assert.That(c.Closes, Is.EqualTo(1));
        var e = new Rig(0);
        e.Picks.Add(5);
        e.C.OnOk();
        Assert.That(e.Sent, Is.Empty, "an empty row sends nothing");
        Assert.That(e.Closes, Is.EqualTo(1), "but the dialog still closes");
    }

    [Test]
    [GameData]
    public void WithoutTheLocalPlayerTheListStaysEmpty()
    {
        var r = new Rig(SuperItem, player: false);
        Assert.That(r.C.Rows, Is.Empty);
        Assert.That(r.C.SlotItems, Is.Empty);
    }
}
