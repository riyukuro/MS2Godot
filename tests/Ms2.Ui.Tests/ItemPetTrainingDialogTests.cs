using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The pet training window (uiitempettrainingdialog, UIItemPetTrainingDialog 0x4f12; needs MS2_DATA): the load's
/// offsetExp (OnLoadComplete @0x140e571a0), the pet check (FUN_140e57ed0) and the level preview (FUN_140e58300), the confirm and
/// its bind box (HandleTrainingBindPetButton), the done (ResponsePet 0xD, FUN_140e57cb0) and the inventory's PetTraining use
/// (@0x140d21f50).</summary>
[DataFixture]
public class ItemPetTrainingDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    const long BoxUid = 9, PetUid = 7, OtherUid = 11;

    static void Packs()
    {
        if (packs != null) return;
        packs = TestData.Packs(DataSets.Dir());
        src = TestData.Movies(packs);
    }

    static bool IsTraining(ItemData d) => d is { HasFunction: true, FunctionName: "PetTraining" };

    /// <summary>The battle pets (pet row type 1) whose pet item names them back.</summary>
    static List<PetData> BattlePets(GameTables t) =>
        t.Pets.Ids.Select(t.Pets.Find).Where(p => p.Type == 1 && t.Items.Get((int)p.GetItemId()) is { IsPetItem: true } d && d.PetId == p.Id).ToList();

    [Test, GameData]
    public void EveryTrainingItemHasAnOffsetAndEveryBattlePetPreviewsALevel()
    {
        Packs();
        var t = GameTables.Shared(packs, "en");
        int items = 0;
        var bad = new List<string>();
        var offsets = new List<long>();
        foreach (int id in ItemFunctionSweepTests.ItemIds(packs))
        {
            if (t.Items.Get(id) is not { } d || !IsTraining(d)) continue;
            items++;
            long off = (uint)d.FunctionXmlInt("offsetExp");
            TestContext.Out.WriteLine($"  {id}: offsetExp {off}");
            if (off == 0) bad.Add($"{id}: no offsetExp (the load stops)");
            else offsets.Add(off);
        }
        var pets = BattlePets(t);
        foreach (var p in pets)
        {
            var d = t.Items.Get((int)p.GetItemId());
            foreach (long off in offsets.Distinct())
                for (int rarity = 1; rarity <= 6; rarity++)
                {
                    var r = ItemPetTrainingDialogController.Train(t.PetExp, 1, rarity, (ushort)d.LevelLimit, 0, off, t.PetMaxLevel);
                    if (r.Level < 1 || r.Level > t.PetMaxLevel || r.Cur < 0 || r.Cur > r.Need)
                        bad.Add($"pet {p.Id} rarity {rarity} offset {off}: level {r.Level} {r.Cur}/{r.Need}");
                }
        }
        TestContext.Out.WriteLine($"PetTraining items: {items}, battle pets: {pets.Count}, pet max level {t.PetMaxLevel}");
        foreach (var b in bad.Take(40)) TestContext.Out.WriteLine("  " + b);
        if (items == 0) Assert.Ignore("no PetTraining item in this data");
        Assert.That(bad, Is.Empty);
    }

    sealed class Rig
    {
        public readonly ItemPetTrainingDialogController C = new();
        public readonly List<(long, string)> Used = new();
        public readonly List<string> Notices = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly Dictionary<long, Item> Inv = new();
        public readonly UiModel Model;
        public UiHost Host;
        public readonly ItemData Training;
        public readonly long Offset;
        public readonly List<PetData> Battle;
        public bool WasClosed;

        public Rig()
        {
            Packs();
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            Training = ItemFunctionSweepTests.ItemIds(packs).Select(Model.Tables.Items.Get)
                .FirstOrDefault(d => IsTraining(d) && (uint)d.FunctionXmlInt("offsetExp") != 0);
            if (Training == null) Assert.Ignore("no PetTraining item with an offsetExp in this data");
            Offset = (uint)Training.FunctionXmlInt("offsetExp");
            Battle = BattlePets(Model.Tables);
            if (Battle.Count == 0) Assert.Ignore("no battle pet item in this data");
            C.UseItem = (u, a) => Used.Add((u, a));
            C.Find = u => Inv.GetValueOrDefault(u);
            C.Notice = Notices.Add;
            C.ShowBox = Boxes.Add;
            C.Text = k => k;
            C.Closed += () => WasClosed = true;
            Make(BoxUid, Training.Id);
            C.SetOwner(BoxUid);
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) p.Tick();
        }

        public Item Make(long uid, int id, EquipItem record = null)
        {
            var it = Item.Create(Model.Tables.Items, id, 1);
            it.Uid = uid;
            it.Record = record ?? new EquipItem { Id = id, Uid = uid };
            Inv[uid] = it;
            return it;
        }

        public Item MakePet(long uid, PetData pet, int level = 1, long exp = 0, int rule = 0) =>
            Make(uid, (int)pet.GetItemId(), new EquipItem { Id = (int)pet.GetItemId(), Uid = uid, PetLevel = level, PetExp = exp, Transfer = new ItemTransfer { Rule = rule } });
    }

    [Test, GameData]
    public void LoadsWithTheItemsOffsetAndTheSlot()
    {
        var r = new Rig();
        Assert.That(r.C.Box, Is.SameAs(r.Inv[BoxUid]), "the box found by the owner uid");
        Assert.That(r.C.OffsetExp, Is.EqualTo(r.Offset), "GetInt(offsetExp)");
        Assert.That(r.C.IsDragSlot("ItemPetTrainingDialog.slot"), Is.True, "the slot registered at the load");
        Assert.That(r.C.Pet, Is.Null);
        Assert.That(r.Host.RT.Errors, Is.Empty);

        var none = new ItemPetTrainingDialogController { Find = _ => null };
        none.SetOwner(BoxUid);
        Assert.That(none.OffsetExp, Is.EqualTo(0));
    }

    [Test, GameData]
    public void APetThatIsNoBattlePetOrAtTheMaxLevelIsRefusedWithItsNotice()
    {
        var r = new Rig();
        r.Make(OtherUid, r.Training.Id);
        r.C.DropPet(OtherUid);
        Assert.That(r.Notices, Is.EqualTo(new[] { "s_pet_training_dialog_invalid_item" }), "no pet item");
        r.Notices.Clear();
        r.MakePet(PetUid, r.Battle[0], (int)r.Model.Tables.PetMaxLevel);
        r.C.DropPet(PetUid);
        Assert.That(r.Notices, Is.EqualTo(new[] { "s_pet_training_dialog_max_level" }), "at the pet max level");
        r.Notices.Clear();
        var t = r.Model.Tables;
        var other = t.Pets.Ids.Select(t.Pets.Find).FirstOrDefault(p => p.Type != 1 && t.Items.Get((int)p.GetItemId()) is { IsPetItem: true } d && d.PetId == p.Id);
        if (other != null)
        {
            r.MakePet(PetUid, other);
            r.C.DropPet(PetUid);
            Assert.That(r.Notices, Is.EqualTo(new[] { "s_pet_training_dialog_invalid_item" }), $"pet {other.Id} of type {other.Type}");
        }
        Assert.That(r.C.Pet, Is.Null);
        Assert.That(r.C.Preview, Is.Null);
        Assert.That(r.Host.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void ADroppedPetShowsTheLevelTheOffsetGives()
    {
        var r = new Rig();
        var pet = r.MakePet(PetUid, r.Battle[0], 1, 3);
        r.C.DropPet(PetUid);
        Assert.That(r.Notices, Is.Empty);
        Assert.That(r.C.Pet, Is.SameAs(pet));
        var t = r.Model.Tables;
        var want = ItemPetTrainingDialogController.Train(t.PetExp, 1, pet.Rarity, (ushort)pet.Data.LevelLimit, 3, r.Offset, t.PetMaxLevel);
        Assert.That(r.C.Preview, Is.EqualTo(want));
        Assert.That(r.C.GetBinding("ItemPetTrainingDialog.slot"), Is.Not.Null, "the pet on the slot");
        Assert.That(r.Host.RT.Errors, Is.Empty);

        r.C.OnCallback("notifySlotUse", new object[] { "ItemPetTrainingDialog.slot", 1 });
        Assert.That(r.C.Pet, Is.Null, "the right click takes it off");
        Assert.That(r.C.GetBinding("ItemPetTrainingDialog.slot"), Is.Null);
        Assert.That(r.Host.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void TheTrainingSpendsTheExpLevelByLevelAndStopsAtTheMaxLevel()
    {
        Packs();
        var t = GameTables.Shared(packs, "en");
        var table = t.PetExp;
        long n1 = table.Need(1, 1, 0), n2 = table.Need(2, 1, 0), n3 = table.Need(3, 1, 0);
        if (n1 == 0 || n2 == 0 || n3 == 0) Assert.Ignore("no pet exp rows");
        Assert.That(ItemPetTrainingDialogController.Train(table, 1, 1, 0, 0, n1 - 1, t.PetMaxLevel), Is.EqualTo((1, n1 - 1, n1)), "short of the need");
        Assert.That(ItemPetTrainingDialogController.Train(table, 1, 1, 0, 5, n1 + n2, t.PetMaxLevel), Is.EqualTo((3, 5L, n3)), "two levels, the rest kept");
        long cap = table.Need((ushort)(t.PetMaxLevel - 1), 1, 0);
        Assert.That(ItemPetTrainingDialogController.Train(table, 1, 1, 0, 0, long.MaxValue / 4, t.PetMaxLevel), Is.EqualTo(((int)t.PetMaxLevel, cap, cap)),
            "at the max level: the max level, current and need both its previous level's need");
        Assert.That(ItemPetTrainingDialogController.Train(table, 1, 1, 60, 0, 0, t.PetMaxLevel), Is.EqualTo((1, 0L, (long)(n1 * 1.5))),
            "a level limit of 60: the need times 1.5 (calc_petExp)");
    }

    [Test, GameData]
    public void TheConfirmUsesTheItemWithThePetUidAndABindPetAsksFirst()
    {
        var r = new Rig();
        r.MakePet(PetUid, r.Battle[0]);
        r.C.DropPet(PetUid);
        Assert.That(r.C.OnCallback("onClickConfirm", Array.Empty<object>()), Is.True);
        Assert.That(r.Used, Is.EqualTo(new[] { (BoxUid, "7") }), "the box used with the pet's uid");
        Assert.That(r.Boxes, Is.Empty);
        r.C.OnClickConfirm();
        r.C.SendTrainingRequest();
        Assert.That(r.Used, Has.Count.EqualTo(1), "one card, one request");

        r = new Rig();
        r.MakePet(OtherUid, r.Battle[0], rule: 8);
        r.C.DropPet(OtherUid);
        r.C.OnClickConfirm();
        Assert.That(r.Used, Is.Empty, "a pet that binds asks first");
        var box = r.Boxes.Single();
        Assert.That((box.Type, box.Extra, box.ItemUid), Is.EqualTo((0x11, ItemPetTrainingDialogController.BindPetTag, OtherUid)));

        var boxes = new MessageBoxController { TrainingBindPet = (b, u) => ItemPetTrainingDialogController.AnswerBindPet(r.C, r.C.Find, b, u), data = box };
        Assert.That(boxes.HandlePlainTag(1, ItemPetTrainingDialogController.BindPetTag), Is.True, "no: 1, nothing sent");
        Assert.That(r.Used, Is.Empty);
        Assert.That(boxes.HandlePlainTag(0, ItemPetTrainingDialogController.BindPetTag), Is.True);
        Assert.That(r.Used, Is.EqualTo(new[] { (BoxUid, "11") }), "yes: the request");
        Assert.That(ItemPetTrainingDialogController.AnswerBindPet(r.C, _ => null, 0, OtherUid), Is.False, "the pet gone: 0, the box kept");
        boxes.data = null;
        Assert.That(boxes.HandlePlainTag(0, ItemPetTrainingDialogController.BindPetTag), Is.True, "no record: 1");
        Assert.That(r.Used, Has.Count.EqualTo(1));

        r.Model.HasLocalPlayer = false;
        Assert.That(r.C.OnClickConfirm(), Is.False, "no local player: 0");
    }

    [Test, GameData]
    public void TheDoneStopsFurtherDropsAndTheCloseResetsTheWindow()
    {
        var r = new Rig();
        r.MakePet(PetUid, r.Battle[0]);
        r.C.DropPet(PetUid);
        r.C.OnTrainingComplete();
        Assert.That(r.C.Done, Is.False, "nothing was asked for");
        r.C.OnClickConfirm();
        r.C.OnTrainingComplete();
        Assert.That(r.C.Done, Is.True);
        Assert.That(r.Host.RT.Errors, Is.Empty, "complete");
        r.MakePet(OtherUid, r.Battle[0]);
        r.C.DropPet(OtherUid);
        Assert.That(r.C.Pet, Is.SameAs(r.Inv[PetUid]), "no drop once done");
        r.C.RemovePet();
        Assert.That(r.Host.RT.Errors, Is.Empty);
        r.C.Close();
        Assert.That(r.WasClosed, Is.True);
        Assert.That((r.C.Owner, r.C.OffsetExp, r.C.Done, r.C.Box), Is.EqualTo((0L, 0L, false, (Item)null)));
        Assert.That(r.C.IsDragSlot("ItemPetTrainingDialog.slot"), Is.False, "the slot released");
    }
}
