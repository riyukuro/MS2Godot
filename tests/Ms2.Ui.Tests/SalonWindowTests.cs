using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The salon as the engine draws it for a mouse and as the page of a phone, over the real controller with a player's own
/// equipment (needs MS2_DATA). What is tried on must never stay without being paid for.</summary>
[DataFixture]
public partial class SalonWindowTests
{
    static readonly PhoneScreen[] Screens = [PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320)];
    static readonly BeautyPayment Price = new(3, 0, 1200, ""), Colour = new(3, 0, 170, "");

    sealed class Rig
    {
        /// <summary>What the server is asked for: the changes and the random hair.</summary>
        public readonly List<string> Asked = [];
        public readonly List<BillData> Bills = [];
        public readonly List<MessageBoxData> Boxes = [];
        public int Left;
        public bool BillOpen;
        public readonly BeautyShopDialogController C;
        public readonly ProgressHand Hand;
        public readonly UiModel Model = ProgressData.Of.Model(50);
        public readonly MyCharacter Me;
        public readonly BeautyCustomize Custom;
        public readonly int[] Offered;
        public readonly EquipSlot Slot;
        readonly bool phone;
        public int Worn => Me.Equips.Single(e => e.Slot == Slot).Id;
        public BeautyView View => C.Native;

        static List<int> Of(GameTables t, EquipSlot slot, int many) => t.ItemNameIds().Order().Where(i => t.Items.Get(i) is { } d && t.ItemModels.ForItem(d)?.FirstSlotType == (int)slot && d.IconPath?.Length > 0).Take(many).ToList();

        public Rig(bool phone, int page = BeautyShopDialogController.PageItems, int kind = BeautyShopDialogController.KindHair, PhoneScreen? screen = null, double text = 1)
        {
            this.phone = phone;
            var t = Model.Tables;
            Slot = (EquipSlot)BeautyStyleDialogController.SlotOfKind(kind);
            Offered = Of(t, Slot, 24).ToArray();
            Me = new MyCharacter
            {
                User = new UserBlock { Level = 50, Skin = new SkinColor(new Rgba(1, 2, 3, 255), new Rgba(4, 5, 6, 255)) },
                Equips = [new() { Uid = 10, Id = Offered[0], Slot = Slot, Appearance = CreateItem.DefaultAppearance(Slot) }],
                Outfit2 = [],
            };
            long next = -1;
            Custom = new BeautyCustomize(new BeautyOwnAvatar(Me, _ => 0))
            {
                SlotOfId = _ => Slot, HasItemData = id => t.Items.Get(id) != null, NextUid = () => next--,
                NewItem = id => new EquipItem { Id = id, Slot = Slot, Appearance = CreateItem.DefaultAppearance(Slot) },
            };
            Assert.That(Custom.Init(), Is.True);
            (Custom.SendAdded, Custom.SendModified, Custom.SendRemoved, Custom.SendColors) = (e => Asked.Add("add " + e.Id), e => Asked.Add("change " + e.Id), e => Asked.Add("remove " + e.Id), (_, _) => Asked.Add("colours"));
            C = new BeautyShopDialogController
            {
                Customize = Custom, Send = p => Asked.Add(p.GetType().Name), ShowData = Boxes.Add, OpenBill = b => { Bills.Add(b); BillOpen = true; }, BillIsOpen = () => BillOpen, CloseBill = () => BillOpen = false,
                CanPay = static (_, amount) => amount <= 100000, CommitSendsPorted = true, StyleSelectPorted = true, FeePriceText = static (_, a) => a.ToString(), PlayerLevel = () => Me.User.Level,
                HasItemData = id => t.Items.Get(id) != null, IsItemShown = id => Me.Equips.Any(e => e.Id == id), SelectId = Custom.SelectId,
                EquipPreview = id => { if (Custom.CreateItem(id) is { } it) Custom.Equip(it, (int)Slot); },
                ApplyPalette = (palette, color) => Dyes.ApplyPalette(palette, color), SetColors = (value, slot) => Dyes.SetColors(value, slot),
                WornItem = s => Me.Equips.FirstOrDefault(e => (int)e.Slot == s),
                CurrentItemData = (id, mode, flags) => ItemColoringPayload.BuildBeautyItem(Custom, id, mode, flags, t),
                ItemInfo = id => [("itemname", t.ItemName(id)), ("itemid", id.ToString()), ("iconpath", t.Items.Get(id).IconPath ?? ""), ("editable", t.ItemModels.CustomizeFor(t.Items.Get(id)) is { EditFlags: not 0 }), ("isSkinBg", kind != 1), ("isHideSlot", false), ("itemmovie", "")],
            };
            C.Left += () => { Left++; C.CloseAtOnce(); };
            C.OnPacket(new BeautyShopPacket(0)
            {
                Kind = page, SlotCount = 30, SavedStyles = 2, Context = 42, Shop = new BeautyShopData(504, kind, 0, false, 0, 0, false, Price, Colour),
                Items = Offered.Skip(1).Select((id, i) => new BeautyShopItem(id, i == 1 ? 1 : 0, i == 3 ? 90 : 0, 0, 0, Price)).ToArray(),
            });
            Hand = new ProgressHand(C, Model, phone, () => { var h = new BeautyWindowHost(C); return (h, h.Window); }, kit => { var p = new PhoneBeautyWindow(kit); return (p, new PhoneBeautyHost(C, p)); }, screen, text);
            Assert.That(C.Native, Is.Not.Null);
            Hand.Run(0.2);
        }

        ItemColoringOwnCustomize Dyes => new(Custom, Model.Tables.ColorPalettes, static _ => false);

        public void Look(int i) { if (phone) Hand.Tap("look " + i); else Hand.Click(BeautySpot.Look, i); }
        public void Save() { if (phone) Hand.Tap("save"); else Hand.Click(BeautySpot.Save); }
        public void Reset() { if (phone) Hand.Tap("reset"); else Hand.Click(BeautySpot.Reset); }
        public void Close() { if (phone) Hand.Tap("close"); else Hand.Click(BeautySpot.Close); }
        public void Answer(bool yes)
        {
            BillOpen = false;
            Bills[^1].Answer(yes ? 0 : 1, false);
        }
    }

    [GameData]
    [Test]
    public void ALookIsTriedOnAndGoesWithoutBeingPaid([Values] bool phone, [Values("reset", "close", "escape", "gone")] string how)
    {
        var r = new Rig(phone);
        int worn = r.Worn;
        Assert.That(r.View.CanSave, Is.False, "nothing is changed yet");
        r.Look(1);
        Assert.That(r.Worn, Is.EqualTo(r.Offered[1]), "tried on");
        Assert.That((r.View.CanSave, r.View.CanReset), Is.EqualTo((true, true)));
        Assert.That(r.Asked, Is.Empty, "trying asks the server nothing");
        switch (how)
        {
            case "reset": r.Reset(); break;
            case "close":
            case "escape":
                if (how == "close") r.Close(); else Assert.That(r.C.EscapeKey(), Is.True);
                Assert.That(r.Boxes, Has.Count.EqualTo(1), "it asks whether to leave with the change");
                Assert.That(r.Left, Is.Zero);
                r.Boxes[0].Callback(0, null);
                Assert.That(r.Left, Is.EqualTo(1));
                break;
            case "gone": r.C.Leave(); break;
        }
        Assert.That(r.Worn, Is.EqualTo(worn), "the look the character came with");
        Assert.That(r.Asked, Is.Empty);
    }

    [GameData]
    [Test]
    public void AChangeIsPaidForOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Look(1);
        r.Save();
        r.Save();
        Assert.That(r.Bills, Has.Count.EqualTo(1), "one bill");
        r.Look(2);
        Assert.That(r.Worn, Is.EqualTo(r.Offered[1]), "nothing changes behind the bill");
        r.Answer(true);
        Assert.That(r.Asked, Has.Count.EqualTo(1));
        r.Save(); r.Look(2); r.Reset();
        Assert.That((r.Asked.Count, r.Bills.Count, r.Worn), Is.EqualTo((1, 1, r.Offered[1])), "it waits for the answer");
    }

    [GameData]
    [Test]
    public void ARefusedBillChangesNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Look(1);
        r.Save();
        r.Answer(false);
        Assert.That(r.Asked, Is.Empty);
        r.Hand.Run(0.7);
        r.Save();
        Assert.That(r.Bills, Has.Count.EqualTo(2), "it can be asked for again");
    }

    [GameData]
    [Test]
    public void AWaitingSalonCanBeLeft([Values] bool phone)
    {
        var r = new Rig(phone);
        int worn = r.Worn;
        r.Look(1);
        r.Save();
        r.Answer(true);
        r.Close();
        if (r.Boxes.Count > 0) r.Boxes[^1].Callback(0, null);
        Assert.That(r.Left, Is.EqualTo(1));
        Assert.That(r.Worn, Is.EqualTo(worn), "until the server says otherwise");
        Assert.DoesNotThrow(() => r.C.OnItemEvent(r.Offered[1]), "the answer comes after it");
    }

    [GameData]
    [Test]
    public void TheOtherFormBeginsWithTheWornLook([Values] bool phone)
    {
        var r = new Rig(phone);
        int worn = r.Worn;
        r.Look(1);
        Assert.That(r.C.CanShowAgain, Is.True);
        r.Hand.Switch(!phone, () => r.C.Native = null);
        r.Hand.Run(0.2);
        Assert.That((r.Worn, r.View.Chosen, r.View.CanSave), Is.EqualTo((worn, 0, false)));
        Assert.That(r.Asked, Is.Empty);
    }

    [GameData]
    [Test]
    public void AColourIsTriedOnAndTakenBack([Values] bool phone)
    {
        var r = new Rig(phone);
        if (r.View.Colors.Refusal != null) Assert.Ignore("the first hair takes no colour");
        var before = r.Me.Equips.Single(e => e.Slot == r.Slot).Color;
        if (phone) r.Hand.Tap("colors");
        if (r.View.Colors.Mixing) { if (phone) r.Hand.Tap("basic"); else r.Hand.Click(BeautySpot.Basic); }
        if (phone) r.Hand.Tap("color 3"); else r.Hand.Click(BeautySpot.Swatch, 3);
        Assert.That(r.View.Colors.Chosen, Is.EqualTo(3));
        Assert.That(r.View.CanReset, Is.True);
        Assert.That(r.Asked, Is.Empty);
        r.Reset();
        Assert.That(r.Me.Equips.Single(e => e.Slot == r.Slot).Color.Primary, Is.EqualTo(before.Primary));
    }

    /// <summary>The page of the colours alone, and of the skin's, tries no look on.</summary>
    [GameData]
    [Test]
    public void TheColoursAloneLeaveTheLook([Values] bool phone)
    {
        var r = new Rig(phone, 4);
        Assert.That((r.Worn, r.View.CanSave, r.View.CanReset, r.View.Looks.Count), Is.EqualTo((r.Offered[0], false, false, 0)));
        Assert.That(r.View.Custom, Is.Null);
        Assert.That(r.View.Colors.Refusal, Is.Null, "the worn hair's colours show");
    }

    /// <summary>The random hair: the old one or the new one is chosen, once, and nothing else is pressed until then.</summary>
    [GameData]
    [Test]
    public void TheRandomHairIsChosenOnce([Values] bool phone, [Values] bool now)
    {
        var r = new Rig(phone, BeautyShopDialogController.PageSpecial);
        r.Save();
        r.Answer(true);
        Assert.That(r.Asked, Has.Count.EqualTo(1));
        r.C.OpenStyleSelectDialog(r.Offered[0], r.Offered[2]);
        Assert.That(r.View.Choosing, Is.True);
        Assert.That(r.C.CanShowAgain, Is.False, "the choice stays in the form it is asked in");
        Assert.That(r.C.EscapeKey(), Is.True);
        Assert.That((r.Left, r.View.Choosing), Is.EqualTo((0, true)), "it cannot be passed by");
        r.C.InputOff = false;
        r.Asked.Clear();
        if (phone) { r.Hand.Tap("choice " + (now ? 1 : 0)); r.Hand.Tap("take"); }
        else { r.Hand.Click(BeautySpot.Choice, now ? 1 : 0); r.Hand.Click(BeautySpot.Take); }
        r.View?.TakeChoice();
        Assert.That(r.Asked, Has.Count.EqualTo(1));
        Assert.That(r.View.Choosing, Is.False);
    }

    [GameData]
    [Test]
    public void AGamepadReachesAll([Values(1, 2, 3)] int kind) => new Rig(false, BeautyShopDialogController.PageItems, kind).Hand.PadReachesAll();

    [GameData]
    [Test]
    public void AtRestItCostsNothing([Values] bool phone) => new Rig(phone).Hand.RestsForNothing();

    [GameData]
    [Test]
    public void ThePartsFit([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text)
    {
        foreach (int kind in new[] { 1, 2, 3 })
        {
            var r = new Rig(true, BeautyShopDialogController.PageItems, kind, screen, text);
            r.Hand.PartsFit("kind " + kind);
            r.Look(1);
            r.Hand.PartsFit("another look of kind " + kind);
            r.Hand.Tap("colors");
            r.Hand.PartsFit("the colours of kind " + kind);
            if (!r.Hand.Has("own")) continue;
            r.Hand.Tap("own");
            r.Hand.PartsFit("the own colours of kind " + kind);
        }
        var special = new Rig(true, BeautyShopDialogController.PageSpecial, 1, screen, text);
        special.Hand.PartsFit("the random hair");
        special.C.OpenStyleSelectDialog(special.Offered[0], special.Offered[2]);
        special.Hand.PartsFit("the choice");
    }

    // ---- the colours

    /// <summary>A tone read back from the table gives the marks it was taken from, so a mixed colour opens where it was left.</summary>
    [Test]
    public void AToneKeepsItsPlace()
    {
        var f = new ColorField();
        var said = new List<uint>();
        f.Mixed = (c, _, _) => { said.Add(c); return "a tone"; };
        f.Show(-1, 0xc8283c, 0x202020, true, true, true);
        f.Darken(0);
        for (double x = 4; x < ColorField.TableWidth; x += 31)
            for (double y = 3; y < ColorField.TableHeight - 6; y += 17)
            {
                f.Tone(x, y);
                uint mixed = said[^1] & 0xffffff;
                Assert.That(f.Own(0), Is.EqualTo(mixed));
                f.Show(-1, mixed, 0x202020, true, true, true);
                Assert.That(f.ToneX, Is.EqualTo(x).Within(ColorField.TableWidth / 60), $"across at {x},{y}");
                Assert.That(f.ToneY, Is.EqualTo(y).Within(3), $"down at {x},{y}");
                Assert.That(f.Dark, Is.Zero.Within(1.2), $"light at {x},{y}");
            }
        int before = said.Count;
        f.Tone(-1, 5); f.Tone(5, 1000); f.Darken(-3);
        Assert.That(said, Has.Count.EqualTo(before), "beside the table nothing is mixed");
    }

    [Test]
    public void ANumberMixesItsShareAlone()
    {
        var f = new ColorField();
        var said = new List<(uint, int)>();
        f.Mixed = (c, channel, _) => { said.Add((c, channel)); return ""; };
        f.Show(-1, 0x102030, 0x405060, true, true, true);
        f.Type(1, 999);
        Assert.That(said, Is.EqualTo(new[] { (0xff10ff30u, 0) }));
        f.OpenChannel(1);
        f.Type(2, 0);
        Assert.That(said[^1], Is.EqualTo((0xff405000u, 1)));
        f.Type(2, 0);
        Assert.That(said, Has.Count.EqualTo(2), "the same number changes nothing");
        f.Takes = () => false;
        f.Type(0, 1); f.Tone(10, 10); f.Darken(10);
        Assert.That(said, Has.Count.EqualTo(2), "behind a bill nothing is mixed");
    }
}
