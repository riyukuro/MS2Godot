using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The pet box window (uiitempetboxdialog, UIItemPetBoxDialog 0x4f2c; needs MS2_DATA): the preview (InitItemData
/// @0x140e4fd60), the open check (FUN_140e51ca0) and its not-enough box, the send (SendOpenBox @0x140e52110) and the ItemScript
/// mode 1 result (vfunc_79 @0x140e4ecb0).</summary>
[DataFixture]
public class ItemPetBoxDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static readonly int[] JobGroups = { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110 };

    static void Packs()
    {
        if (packs != null) return;
        packs = TestData.Packs(DataSets.Dir());
        src = TestData.Movies(packs);
    }

    static bool IsPetBox(ItemData d) => d is { HasFunction: true, FunctionName: ItemPetBoxDialogController.Function };

    [Test, GameData]
    public void EveryPetBoxItemNamesItsBoxTagAndListsItsPreview()
    {
        Packs();
        var t = new GameTables(packs, "en");
        int items = 0, previewed = 0;
        var bad = new List<string>();
        foreach (int id in ItemFunctionSweepTests.ItemIds(packs))
        {
            if (t.Items.Get(id) is not { } d || !IsPetBox(d)) continue;
            items++;
            TestContext.Out.WriteLine($"  {id}: {d.FunctionParameter}");
            int tag = ItemTags.ByName(d.FunctionXmlString("itemTag"));
            if (tag == 0) { bad.Add($"{id}: item tag '{d.FunctionXmlString("itemTag")}' is no item tag"); continue; }
            if (t.Items.TagItemId(tag) == 0) bad.Add($"{id}: no item of tag {tag}");
            if (JobGroups.Any(j => ItemPetBoxDialogController.PreviewDrops(t, d, j, 0).Count > 0)) previewed++;
        }
        TestContext.Out.WriteLine($"pet box items: {items}, {previewed} with a preview");
        foreach (var b in bad) TestContext.Out.WriteLine("  " + b);
        if (items == 0) Assert.Ignore("no OpenPetBox item in this data (the dialog tests run on a Lullu box row in the pet box's shape)");
        Assert.That(bad, Is.Empty);
    }

    sealed class Rig
    {
        public readonly ItemPetBoxDialogController C = new();
        public readonly UiModel Model;
        public UiHost Host;
        public readonly ItemData Data;
        public readonly int Tag;
        public int Boxes;
        public bool UseOk = true;
        public readonly Item Box;
        public readonly List<string> Uses = new();
        public readonly List<MessageBoxData> Shown = new();
        public readonly List<string> Sounds = new();
        public readonly List<int> Dialogs = new();
        public readonly List<string> Urls = new();

        public Rig(int itemId)
        {
            Model = new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true };
            Data = Model.Tables.Items.Get(itemId);
            if (!IsPetBox(Data))
            {
                // Neither data set has an OpenPetBox item: a Lullu box row of this rig's own table takes the pet box's xml shape
                // (itemTag, unCommonBoxId) so the client paths still run.
                string uncommon = Data.FunctionXmlString("unCommonBoxId");
                Data.FunctionParameter = $"<v itemTag=\"{Data.FunctionXmlString("keyItemTag")}\" unCommonBoxId=\"{uncommon}\"/>";
                Data.FunctionName = ItemPetBoxDialogController.Function;
            }
            Tag = ItemTags.ByName(Data.FunctionXmlString("itemTag"));
            Box = Item.Create(Model.Tables.Items, Model.Tables.Items.TagItemId(Tag) is var k and not 0 ? k : itemId, 1);
            Box.Uid = 88;
            C.TagCount = tag => tag == Tag ? Boxes : 0;
            C.FindByTag = tag => tag == Tag && Boxes > 0 ? Box : null;
            C.RequestUse = (item, mode) => { Assert.That(item, Is.SameAs(Box), "the use is the box item's"); Uses.Add(mode); return UseOk; };
            C.Self = () => (10, 0);
            C.PlaySound = Sounds.Add;
            C.ShowBox = Shown.Add;
            C.OpenDialog = Dialogs.Add;
            C.SetBoxItemId(itemId);
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k2 => k2.TrimStart('$');
            p.ImageSize = url => { Urls.Add(url); return url.Contains(":avatar/") ? (10, 10) : null; };
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) p.Tick();
        }

        public void SetSkip(bool on) => Host.Set(Host.Child("m_isSkipEffect"), "selected", on);
    }

    static int FirstPetBox()
    {
        Packs();
        var t = new GameTables(packs, "en");
        foreach (int id in ItemFunctionSweepTests.ItemIds(packs))
            if (t.Items.Get(id) is { } d && IsPetBox(d) && ItemTags.ByName(d.FunctionXmlString("itemTag")) != 0)
                return id;
        foreach (int id in ItemFunctionSweepTests.ItemIds(packs))
            if (t.Items.Get(id) is { FunctionName: ItemLulluBoxDialogController.BoxFunction } d && ItemTags.ByName(d.FunctionXmlString("keyItemTag")) is var k and not 0
                && t.Items.TagItemId(k) != 0)
                return id;
        Assert.Ignore("no OpenPetBox or Lullu box item in this data");
        return 0;
    }

    [Test, GameData]
    public void WithoutBoxesTheOpenAsksAndItsYesOpensTheShopLink()
    {
        var r = new Rig(FirstPetBox());
        Assert.That(r.Host.Child("m_isSkipEffect"), Is.Not.Null, "the movie has the skip check box");
        r.SetSkip(true);
        r.C.OnSelectMode(0);
        Assert.That(r.C.CanOpen(), Is.EqualTo(1), "no box");
        Assert.That(r.Uses, Is.Empty, "nothing sent");
        var box = r.Shown.Single();
        Assert.That(box.Type, Is.EqualTo(1));
        box.Callback(1, box);
        Assert.That(r.Dialogs, Is.Empty, "no: nothing");
        box.Callback(0, box);
        Assert.That(r.Dialogs, Is.EqualTo(new[] { ItemPetBoxDialogController.ShopLinkDialogId }), "yes: 0x4ec1");
        r.Boxes = 9;
        r.C.OnSelectMode(1);
        Assert.That(r.Uses, Is.Empty, "ten need ten boxes");
        Assert.That(r.Shown, Has.Count.EqualTo(2));
        Assert.That(r.Host.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void AnOpenSendsTheBoxUseAndTheModeOneResultBindsItsSlotsAndCards()
    {
        var r = new Rig(FirstPetBox());
        r.Boxes = 10;
        r.SetSkip(true);
        r.C.OnSelectMode(0);
        Assert.That(r.Uses, Is.EqualTo(new[] { "single" }));
        Assert.That(r.C.Sent, Is.True);
        r.C.OnSelectMode(1);
        Assert.That(r.Uses, Has.Count.EqualTo(1), "nothing more until the result");

        var preview = ItemPetBoxDialogController.PreviewDrops(r.Model.Tables, r.Data, 10, 0);
        Assert.That(r.C.PreviewSlots, Has.Count.EqualTo(preview.Count), "the preview bag");
        int a = preview.Count > 0 ? preview[0].ItemId : r.Box.ItemId;
        r.C.OnResult(new ItemScriptBoxResult(ItemScriptBoxResult.LulluMode, new[] { new ItemScriptBoxItem(a, 1, 1, false) }));
        Assert.That(r.C.SlotBinds, Is.Empty, "mode 0 is the Lullu box's");
        Assert.That(r.C.Sent, Is.False, "m_sent cleared before the mode check");
        r.C.OnResult(new ItemScriptBoxResult(ItemScriptBoxResult.PetBoxMode, new[] { new ItemScriptBoxItem(a, 2, 1, true) }));
        Assert.That(r.C.SlotBinds, Is.EqualTo(new[] { "ItemLullu_ItemPetBoxDialog_1" }));
        Assert.That(r.Model.ItemSlots["ItemLullu_ItemPetBoxDialog_1"].Item.ItemId, Is.EqualTo(a));
        int pets = r.Model.Tables.Items.Get(a)?.IsPetItem == true ? 1 : 0;
        Assert.That(r.C.Cards, Has.Count.EqualTo(pets), "a card for a pet item only (ShowPetCards: IsPetItem)");
        Assert.That(r.Sounds, Is.EqualTo(new[] { ItemPetBoxDialogController.OpenSound, ItemPetBoxDialogController.SpecialSound }));

        r.Sounds.Clear();
        r.C.OnSelectMode(1);
        Assert.That(r.Uses, Is.EqualTo(new[] { "single", "multi" }));
        var ten = Enumerable.Range(0, 10).Select(_ => new ItemScriptBoxItem(a, 1, 1, false)).ToList();
        r.C.OnResult(new ItemScriptBoxResult(ItemScriptBoxResult.PetBoxMode, ten));
        Assert.That(r.C.SlotBinds, Has.Count.EqualTo(10));
        Assert.That(r.C.Cards, Has.Count.EqualTo(10 * pets));
        Assert.That(r.Sounds.Take(2), Is.EqualTo(new[] { ItemPetBoxDialogController.OpenSound, ItemPetBoxDialogController.TenSound }));
        Assert.That(r.Host.RT.Errors, Is.Empty);

        r.UseOk = false;
        r.C.OnSelectMode(0);
        Assert.That(r.Uses, Is.EqualTo(new[] { "single", "multi", "single" }));
        Assert.That(r.C.Sent, Is.False, "a use not sent is not waited for");
        Assert.That(r.C.SlotBinds, Is.Empty, "and the dialog closed (vfunc_67 releases the slots)");
        Assert.That(r.C.Cards, Is.Empty, "ClearCards");
    }

    [Test, GameData]
    public void TheCloseButtonClosesTheDialog()
    {
        var r = new Rig(FirstPetBox());
        var close = r.Host.Child("m_closeButton");
        Assert.That(close, Is.Not.Null, "the movie has the X");
        r.Host.Player.Call(close, "dispatchEvent", new object[] { r.Host.RT.GetClass("flash.events.Event").Construct("buttonClick", false, false) });
        for (int i = 0; i < 120 && !r.C.IsClosed; i++) r.Host.Player.Tick();
        Assert.That(r.C.IsClosed, Is.True, "BindCloseButton");
    }

    /// <summary>ShowPetCards @0x140e511f0: each pet item's card gets a UIAvatarPet of the item's pet row, its clip's render
    /// target "img://&lt;id&gt;:avatar/&lt;w&gt;/&lt;h&gt;/&lt;card&gt;" (LoadCardRenderTarget @0x140e4f6d0) answered by that card's avatar
    /// (vfunc_25 @0x140e4f2e0); an item that is no pet gets none; the close unloads them (ClearCards @0x140e4f9a0).</summary>
    [Test, GameData]
    public void PetItemCardsLoadTheirAvatarsRenderTargetsByCardIndex()
    {
        var r = new Rig(FirstPetBox());
        var t = r.Model.Tables;
        var pets = ItemFunctionSweepTests.ItemIds(packs)
            .Where(id => t.Items.Get(id) is { IsPetItem: true } d && t.Pets.Find((uint)d.PetId) != null).Take(3).ToList();
        if (pets.Count == 0) Assert.Ignore("no pet item with a pet row in this data");
        int notPet = ItemFunctionSweepTests.ItemIds(packs).First(id => t.Items.Get(id) is { IsPetItem: false });
        int cleared = 0;
        r.C.CardsCleared += () => cleared++;
        r.Boxes = 10;
        r.SetSkip(true);
        r.C.OnSelectMode(1);
        var items = pets.Select(id => new ItemScriptBoxItem(id, 1, 1, false)).Append(new ItemScriptBoxItem(notPet, 1, 1, false)).ToList();
        r.C.OnResult(new ItemScriptBoxResult(ItemScriptBoxResult.PetBoxMode, items));
        for (int i = 0; i < 5; i++) r.Host.Player.Tick();

        Assert.That(r.C.Cards, Has.Count.EqualTo(pets.Count), "the item that is no pet has no card");
        for (int i = 0; i < pets.Count; i++)
        {
            var row = r.C.CardAvatar(i)?.Row;
            Assert.That(row, Is.SameAs(t.Pets.Find((uint)t.Items.Get(pets[i]).PetId)), $"card {i}'s avatar is its item's pet row");
            Assert.That(r.Urls.Any(u => System.Text.RegularExpressions.Regex.IsMatch(u,
                $@"^img://{r.Host.Id}:avatar/[1-9]\d*/[1-9]\d*/{i}$")), Is.True, $"card {i} loads its render target: {string.Join(", ", r.Urls)}");
        }
        Assert.That(r.C.CardAvatar(-1), Is.Null);
        Assert.That(r.C.CardAvatar(pets.Count), Is.Null, "past the cards: no avatar");
        Assert.That(r.C.CardAvatar(0)!.Control.Angle.Z, Is.EqualTo(PetPreviewAvatar.StartAngle), "no vfunc_19: the avatar's own start angle");
        Assert.That(r.Host.RT.Errors, Is.Empty);

        r.C.Close();
        Assert.That(r.C.Cards, Is.Empty);
        Assert.That(cleared, Is.EqualTo(1), "the result's ClearCards had none to drop; the close drops the cards");
    }

    [Test]
    public void TheCardFrameIsTheRanksName() =>
        Assert.That(new[] { 1, 2, 3, 4, 5 }.Select(ItemPetBoxDialogController.CardFrame), Is.EqualTo(new[] { "normal", "rare", "elite", "excellent", "normal" }));
}
