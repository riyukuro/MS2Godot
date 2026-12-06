using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UIItemAutoUseOptionDialog (uiitemautouseoptiondialog.cpp) over its movie (needs MS2_DATA): the dropdowns' rows and
/// selection from the pet's options, the row swap and clear, the OK's checks and RequestPet 5, the pet manager's option store.</summary>
[DataFixture]
public class ItemAutoUseOptionTests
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

    static int ConsumableId()
    {
        Packs();
        var model = new UiModel(new GameTables(packs, "en"));
        foreach (int id in ItemFunctionSweepTests.ItemIds(packs))
            if (model.Tables.Items.Get(id) is { IsConsumable: true }) return id;
        Assert.Ignore("no consumable in this data");
        return 0;
    }

    static (ItemAutoUseOptionController c, UiHost host, List<IOutPacket> sent, List<MessageBoxData> boxes) Open(params PetOption[] saved)
    {
        Packs();
        var sent = new List<IOutPacket>();
        var boxes = new List<MessageBoxData>();
        var c = new ItemAutoUseOptionController { Saved = () => saved, Send = sent.Add, ShowData = boxes.Add };
        if (packs.FindByFileName("Resource/Gfx", c.Movie + ".gfx") == null) Assert.Ignore("no " + c.Movie + " in this data");
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        p.Translate = k => k.TrimStart('$');
        var host = new UiHost(p, c, new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true });
        Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 10; i++) p.Tick();
        return (c, host, sent, boxes);
    }

    static int Selected(UiHost h, int row) => Rt.ToInt32(h.Get(h.Child("m_dropdownItem" + row), "selectedIndex"));

    [Test]
    [GameData]
    public void TheDropdownsHoldTenThresholdRowsAndSelectTheSavedType()
    {
        var (c, h, _, _) = Open(new PetOption(3, 60f, 1));
        foreach (int row in new[] { 1, 2 })
        {
            var dp = h.Get(h.Child("m_dropdownItem" + row), "dataProvider");
            Assert.That(Rt.ToInt32(h.Get(dp, "length")), Is.EqualTo(ItemAutoUseOptionController.Thresholds));
        }
        Assert.That((Selected(h, 1), Selected(h, 2)), Is.EqualTo((3, 9)), "the saved row's type, else the last row (off)");
        Assert.That((ItemAutoUseOptionController.Threshold(0), ItemAutoUseOptionController.Threshold(9)), Is.EqualTo((90, 0)));
        Assert.That(c.ItemIdOf(0), Is.EqualTo(1));
    }

    [Test]
    [GameData]
    public void OkSendsTheRowsAsRequestPetFiveAndCloses()
    {
        int id = ConsumableId();
        var (c, h, sent, boxes) = Open(new PetOption(2, 70f, id));
        Assert.That(c.OnCallback("OnClickOk", Array.Empty<object>()), Is.True);
        var req = (PetOptionsRequest) sent.Single();
        Assert.That(req.Options, Is.EqualTo(new[] { new PetOption(2, 70f, id), new PetOption(9, 0f, 0) }));
        Assert.That(boxes, Is.Empty);
        for (int i = 0; i < 300 && !c.IsClosed; i++) h.Player.Tick();   // SetTweenEnabled(1): the close tween ends the dialog
        Assert.That(c.IsClosed, Is.True);
    }

    [Test]
    [GameData]
    public void TwoRowsOnTheSameThresholdAreRefusedButTwoOffRowsAreNot()
    {
        var (c, h, sent, boxes) = Open(new PetOption(2, 70f, 11), new PetOption(2, 70f, 12));
        c.OnCallback("OnClickOk", Array.Empty<object>());
        Assert.That((sent.Count, boxes.Count, c.IsClosed), Is.EqualTo((0, 1, false)), "0xc1e, nothing sent");
        Assert.That(OptionsValid((9, 5), (9, 6)), Is.True);
        Assert.That(OptionsValid((4, 5), (4, 6)), Is.False);
        Assert.That(OptionsValid((4, 0), (4, 6)), Is.True, "a row with no item does not count");
    }

    static bool OptionsValid(params (int type, int item)[] rows)
        => ItemAutoUseOptionController.OptionsValid(rows.Select(r => new PetOption(r.type, r.type * 10f, r.item)));

    [Test]
    [GameData]
    public void RemovingARowClearsItAndResetsItsDropdown()
    {
        var (c, h, sent, _) = Open(new PetOption(3, 60f, 11), new PetOption(4, 50f, 12));
        c.RemoveFromSlot(0);
        Assert.That((c.ItemIdOf(0), Selected(h, 1), Rt.ToBoolean(h.Get(h.Child("m_dropdownItem1"), "enabled"))), Is.EqualTo((0, 9, false)));
        Assert.That((c.ItemIdOf(1), Selected(h, 2)), Is.EqualTo((12, 4)));
    }

    [Test]
    [GameData]
    public void ARowDroppedOnAnotherRowSwapsTheItems()
    {
        var (c, _, _, _) = Open(new PetOption(3, 60f, 11), new PetOption(4, 50f, 12));
        c.SlotDroppedOn(ItemAutoUseOptionController.SlotName(1), ItemAutoUseOptionController.SlotName(0), c);
        Assert.That((c.ItemIdOf(0), c.ItemIdOf(1)), Is.EqualTo((12, 11)));
    }

    [Test]
    [GameData]
    public void AnItemTheRowsAlreadyHoldIsRefusedWithoutChangingThem()
    {
        int id = ConsumableId();
        var (c, h, _, boxes) = Open(new PetOption(3, 60f, id));
        var item = Ms2.Ui.Items.Item.Create(new UiModel(new GameTables(packs, "en")).Tables.Items, id, 1);
        c.FindPetItem = i => i == id ? item : null;
        c.AddFromPetInventory(item);
        Assert.That((boxes.Count, c.ItemIdOf(0), c.ItemIdOf(1)), Is.EqualTo((1, id, 0)), "0xc1d");
    }

    [Test]
    [GameData]
    public void ARowWhoseItemThePetLacksDoesNotBlockTheSameItem()
    {
        int id = ConsumableId();
        var (c, _, _, boxes) = Open(new PetOption(3, 60f, id));
        c.Model.Player.Level = 99;
        var item = Ms2.Ui.Items.Item.Create(c.Model.Tables.Items, id, 1);
        c.AddFromPetInventory(item);
        Assert.That((boxes.Count, c.ItemIdOf(0), c.ItemIdOf(1)), Is.EqualTo((0, id, id)),
            "FUN_140f4faf0 counts only rows whose item FindItemById finds in the pet's inventory");
    }

    [Test]
    [GameData]
    public void ARowSwapAlsoSwapsTheSavedOptionRows()
    {
        int id = ConsumableId();
        var saved = new[] { new PetOption(3, 60f, id), new PetOption(4, 50f, 0) };
        var (c, _, _, _) = Open(saved);
        c.SwapSaved = (a, b) => (saved[a], saved[b]) = (saved[b], saved[a]);
        c.SlotDroppedOn(ItemAutoUseOptionController.SlotName(1), ItemAutoUseOptionController.SlotName(0), c);
        Assert.That(saved, Is.EqualTo(new[] { new PetOption(4, 50f, 0), new PetOption(3, 60f, id) }), "FUN_140f4f030");
        Assert.That(c.GetBinding(ItemAutoUseOptionController.SlotName(0)), Is.Null, "row 0 now holds the empty option");
        Assert.That(c.GetBinding(ItemAutoUseOptionController.SlotName(1)), Is.Not.Null, "row 1 is the moved option's locked slot");
    }

    [Test]
    [GameData]
    public void TheFillLeavesTheMovieRowCountAndValidatesTheMenu()
    {
        var (_, h, _, _) = Open();
        var combo = h.Child("m_dropdownItem1");
        Assert.That(Rt.ToInt32(h.Get(combo, "menuRowCount")), Is.Not.EqualTo(ItemAutoUseOptionController.Thresholds),
            "FUN_140f50230 calls no SetMenuRowCount");
    }

    [Test]
    [GameData]
    public void ASavedRowWithoutAPetItemIsALockedSlot()
    {
        int id = ConsumableId();
        var (c, h, _, _) = Open(new PetOption(3, 60f, id));
        Assert.That(c.GetBinding(ItemAutoUseOptionController.SlotName(0)), Is.Not.Null);
        Assert.That(c.GetBinding(ItemAutoUseOptionController.SlotName(1)), Is.Null, "no option, no item: no slot value");
        Assert.That(Rt.ToBoolean(h.Get(h.Child("m_dropdownItem1"), "enabled")), Is.False, "Slot::vfunc_8's second branch disables the row");
    }
}
