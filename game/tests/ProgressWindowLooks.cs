using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The premium club: without it, with it, and with some of the day's items taken. The server is the check itself.</summary>
sealed class VipCase : TableCase
{
    public override string MovieField => "vipMovie";
    public override string ControllerField => "vipDialog";
    VipDialogController C => (VipDialogController)D.Controller;
    VipState State => D.Field<VipState>("offlineVip");
    long end;
    const long Now = 1_700_000_000;

    public override bool AsksWhenMade(object sent) => sent is PremiumClubRequest { Mode: 1 };
    /// <summary>The movie cuts a name of three lines, the window makes it smaller.</summary>
    public override IEnumerable<Rect2> OwnParts => Enumerable.Range(0, VipWindow.InRow).Select(i => new Rect2((float)(VipWindow.CardsX + i * VipWindow.CardStep), (float)VipWindow.CardsY + 94, (float)VipWindow.CardWidth, 46));
    public override void Prepare() { }
    public override void Open()
    {
        State.ApplyClaimedList([]);
        D.Hud.OpenVip();
        (C.Send, C.VipEndTime, C.ServerTime) = (D.Sent.Add, () => end, () => Now);
    }

    public override async Task Pictures()
    {
        end = 0;
        await D.Seconds(0.5);
        await D.Look("none");
        end = Now + 12 * 86400 + 5 * 3600;
        await D.Seconds(0.5);
        await D.Look("member");
        State.ApplyClaimedList(Model.Tables.Vip.BenefitItems.Take(2).Select(b => b.Id).ToList());
        await D.Seconds(0.5);
        await D.Look("taken");
        if (D.Page == null)
        {
            await D.On(720, 86);
            await D.Seconds(0.5);
            await D.Look("over-buy", aside: false);
            await D.On(100, 440);
            await D.Seconds(0.5);
            await D.Look("over-item", aside: false);
        }
        end = Now + 600;
        await D.Seconds(0.5);
        await D.Look("minutes");
    }
}

/// <summary>The list of the three salons.</summary>
sealed class SalonsCase : TableCase
{
    public override string MovieField => "beautyListMovie";
    public override string ControllerField => "beautyList";
    public override void Prepare() { }
    public override void Open() => D.Call("ToggleBeautyList");
    public override Task Pictures()
    {
        return Walk(("hair", 140, 76, false), ("face", 140, 160, false));
    }
}

/// <summary>The offer that slides in from the left.</summary>
sealed class OfferCase : TableCase
{
    public override Vector2 Rest => new(0.5f, 0.4f);
    public override bool EscapeCloses => false;
    public override string MovieField => "smartRecommendNotifyMovie";
    public override string ControllerField => "smartRecommendNotify";
    public override bool OverEdge => true;     // the frame ends past the right edge, behind the figure
    public override void Prepare() { }
    public override void Open() => D.Hud.OpenSmartRecommendNotifyItem(Offer with { ItemId = Model.Tables.Vip.BenefitItems[0].ItemId });
    /// <summary>The game's own table is empty in both versions, so the row is the check's.</summary>
    static readonly SmartRecommendItem Offer = new(1, 0, 1, 5, "Potions for a long fight", "Five potions at once", "Look", 0, 100, 0, 1, 0);
    public override async Task Pictures()
    {
        for (int i = 0; i < 4; i++) await D.Look("t" + i);
        double down = D.Movie.View.Native != null ? OfferWindow.Over : 0;   // the original counts from the band's edge
        await D.On(130, 141 + down);
        await D.Seconds(0.3);
        await D.Look("over-buy", aside: false);
        await D.On(170, 45 + down);
        await D.Seconds(0.8);
        await D.Look("over-item", aside: false);
    }
}

/// <summary>The bill of the beauty shops, of the dye workshop and of the wedding hall.</summary>
sealed class ServiceBillCase : TableCase
{
    public override string MovieField => "billMovie";
    public override string ControllerField => "billDialog";
    readonly List<(int, bool)> answers = new();
    Func<BillData> next;
    (uint, int)? sale;

    /// <summary>The price of a row stands on the line of its name; the movie has it a few pixels higher.</summary>
    public override Rect2? Unlike => new(275, 72, 60, 26);
    BillData Bill(int kind, int rows = 1, int fee = 3, string coupon = "", bool has = true, uint price = 1200, string category = null) => new()
    {
        Answer = (r, c) => answers.Add((r, c)), Category = category ?? Model.Tables.Common("s_beauty_change_hair") ?? "Hair", ShopKind = kind,
        Rows = Enumerable.Range(0, rows).Select(i => ("- Bright red long hair with a ribbon" + (i == 0 ? "" : ", another " + i) + "\n", "1,200")).ToList(),
        FeeType = fee, Price = price, CheckText = coupon, Checked = has, Warning = coupon.Length > 0 ? "The coupon is taken from the bag." : "",
    };

    /// <summary>A wedding hall's, as its reservation makes it: its lines have no end of line.</summary>
    BillData Hall(string coupon = "") => new()
    {
        Answer = (r, c) => answers.Add((r, c)), Category = Model.Tables.Common("s_wedding_reservation_hall_bill_category_grade_1") ?? "Hall", ShopKind = 3,
        Rows = [("Tria Amore Wedding Hall", string.Format(Model.Tables.Common(0x987) ?? "{0}", "1,500"))], FeeType = 4, Price = 1500, CheckText = coupon, Checked = true,
        Warning = coupon.Length > 0 ? "The coupon is taken from the bag." : "",
    };

    public override void Prepare() => next ??= () => Bill(1);
    public override void Open() => D.Call("OpenServiceBill", new BillDialogController
    {
        Data = next(), HasPlayer = () => true, PlayerLevel = () => 50, ShopSale = (_, price, _) => sale ?? (price, BeautyShopSales.NoSale), Wallet = () => [100, 700, 5000, 0],
        PriceText = (type, _, amount, _) => ((Ms2.Ui.Shop.ShopController)D.Call("ColoringShop", new Ms2Godot.Net.LiveSession())).PriceText(type, 0, amount, ""),
    });

    async Task Now(string name, Func<BillData> bill, (uint, int)? price = null)
    {
        (next, sale) = (bill, price);
        D.Controller?.CloseAtOnce();
        await D.Frames(3);
        Open();
        await D.Seconds(1.2);
        await D.Look(name);
    }

    public override async Task Pictures()
    {
        await Now("one", () => Bill(1));
        await Now("meso", () => Bill(1, fee: 0, price: 123456789));
        await Now("sale", () => Bill(1), (900, 1));
        await Now("cafe", () => Bill(1), (900, 0));
        await Now("coupon", () => Bill(1, coupon: "Use a hair coupon"));
        await Now("no-coupon", () => Bill(1, coupon: "Use a hair coupon", has: false));
        await Now("two-moneys", () => Bill(2, fee: 4, price: 1200));
        await Now("dye", () => Bill(0, 1));
        await Now("dye-three", () => Bill(0, 3));
        await Now("wedding", () => Bill(3, 3));
        await Now("hall", () => Hall());
        await Now("hall-coupon", () => Hall("Use a hall coupon"));
        await Now("again", () => Bill(1));
    }
}

/// <summary>The button in the corner that leaves the salon.</summary>
sealed class SalonExitCase : TableCase
{
    public override string MovieField => "beautySceneMovie";
    public override string ControllerField => null;
    public override UiController Controller => D.Movie?.Host.Controller;
    public override void Prepare() { }
    public override void Open()
    {
        Ms2Godot.Ui.MovieLayerHost.Layers.EnterSubScene(SubSceneId.BeautyShop);     // the bars of the field go
        D.Call("ShowBeautySceneMovie");
    }
    /// <summary>The field's scene comes back, and with it the HUD.</summary>
    public override void PutBack() => Ms2Godot.Ui.MovieLayerHost.Layers.LeaveSubScene(SubSceneId.BeautyShop);
    public override bool EscapeCloses => false;
    public override bool Paged => false;
    public override Vector2 MovieCorner => D.Movie.Host.Child("m_exit") is Ms2.Avm2.Flash.AsDisplayObject b ? new((float)b.x, (float)b.y) : default;
    public override bool IsOpen => D.Movie != null;    // the button is no dialog: it goes with its scene
    public override async Task Pictures()
    {
        await D.Look("exit");
        await D.On(40, 40);
        await D.Seconds(0.6);
        await D.Look("over", aside: false);
    }
}

/// <summary>A salon with a player of the check's own in it, and what it sells.</summary>
sealed class SalonGuest(UiModel model, Func<string, object[], object> call, BeautyShopFlow flow, Action<Ms2.Net.Wire.IOutPacket> send)
{
    public readonly Ms2Godot.Net.LiveSession Live = new();
    /// <summary>The server of the salon is an extended one: it has the search and the tick.</summary>
    public bool Extras;
    static readonly EquipColor Red = new(new Rgba(60, 40, 200, 255), new Rgba(30, 30, 120, 255), new Rgba(20, 20, 90, 255), 0, 0);

    List<int> Of(EquipSlot slot, int many) => model.Tables.ItemNameIds().Order().Where(i => model.Tables.Items.Get(i) is { } d && d.IsGenderAllowed(0)
        && model.Tables.ItemModels.ForItem(d)?.FirstSlotType == (int)slot && d.IconPath?.Length > 0).Take(many).ToList();

    /// <summary>The player as they came in.</summary>
    public void Dress()
    {
        Live.Me.User = new UserBlock { Name = "Player", Level = 60, Gender = 0, JobCode = 10, Job = 10 };
        Live.Me.Equips = new[] { EquipSlot.HR, EquipSlot.FA, EquipSlot.FD }.Select((s, i) => new EquipItem { Id = Of(s, 1)[0], Uid = 100 + i, Slot = s, Rarity = 1, Color = Red, Appearance = new float[13] }).ToList();
        Live.Me.Outfit2 = [];
    }

    public void Enter(int page, int kind)
    {
        flow.CreateController = () => { var c = (BeautyShopDialogController)call("CreateBeauty", [Live]); c.Send = send; c.Extras = () => Extras; return c; };
        flow.CreateCustomize = () =>
        {
            var c = (BeautyCustomize)call("CreateBeautyCustomize", [Live]);
            ((BeautyItemSlots)c.NewItem.Target).Rng = new Random(7);    // both windows get the same colours and sizes
            return c;
        };
        flow.Show = c => call("ShowBeauty", [c]);
        Ms2Godot.Ui.MovieLayerHost.Layers.EnterSubScene(SubSceneId.BeautyShop);     // the bars of the field go
        flow.Open();
        var price = new BeautyPayment(3, 0, 1200, "");
        flow.OnPacket(new BeautyShopPacket(0)
        {
            Kind = page, SlotCount = 30, SavedStyles = 2,
            Shop = new BeautyShopData(504, kind, 0, false, 0, 0, false, price, new BeautyPayment(3, 0, 170, "")),
            Items = Of((EquipSlot)BeautyStyleDialogController.SlotOfKind(kind), 30).Skip(1).Select((id, i) => new BeautyShopItem(id, i == 1 ? 1 : i == 2 ? 2 : 0, i == 3 ? 90 : 0, 0, 0, i % 4 == 3 ? new BeautyPayment(0, 0, 500000, "") : price)).ToArray(),
        });
    }
}

/// <summary>The hair salon, the make-up and the surgery.</summary>
class SalonCase : TableCase
{
    public override string MovieField => "beautyMovie";
    public override string ControllerField => null;
    public override bool OverEdge => true;     // as large as the stage
    public override UiController Controller => Flow?.Current;
    protected BeautyShopFlow Flow => D.Field<BeautyShopFlow>("beautyFlow");
    public override bool Waits(bool on) { Flow.Current.InputOff = on; return true; }
    // the panels stand round the character; a list ends in the middle of a row where more follows; the signs lie on the tiles' pictures
    static readonly string beside = string.Join('|', "/ area: ", "content / (basic .*margins|list: something|.* from its area's edge|.*: cut by its list)",
        @"content / (look|choice) \d+: its (fill|picture gear|picture lock) is drawn at ", "options / .* from its area's edge", "change / film: its fill is drawn at ",
        @"content / (cap|fight) .*: margins of 0 left and \d+ right");     // a tick under a short list keeps the lane of the scroll bar free
    /// <summary>The panel goes on under the cut-out at the right edge, its parts end before it: that much is no uneven margin.</summary>
    public override System.Text.RegularExpressions.Regex Beside => D.Page is { } page ? new($@"{beside}|panel / .*: margins of \d+ left and {page.M.SafeLeft} right$") : new(beside);
    /// <summary>The window lies over the whole screen: the clock of the HUD's top line goes on between the two pictures. And the sentence over
    /// the random hair, whose last line the movie leaves out.</summary>
    public override IEnumerable<Rect2> OwnParts => now.Page == 2 && D.Window is BeautyWindow { PanelAt: var (x, y) } ? [clock, new Rect2((float)x + 95, (float)y + 95, 350, 50)] : [clock];
    static readonly Rect2 clock = new(0, 0, 640, 24);
    public override IEnumerable<Rect2> Behind => [clock];
    protected SalonGuest guest;
    protected (int Page, int Kind) now = (1, 1);

    public override void Prepare()
    {
        if (guest != null) return;
        guest = new SalonGuest(Model, (name, args) => D.Call(name, args), Flow, D.Sent.Add);
        guest.Dress();
    }

    public override void Open() => guest.Enter(now.Page, now.Kind);
    /// <summary>The field's scene comes back, and with it the HUD.</summary>
    public override void PutBack() => Ms2Godot.Ui.MovieLayerHost.Layers.LeaveSubScene(SubSceneId.BeautyShop);

    protected async Task Open(int page, int kind)
    {
        now = (page, kind);
        Flow.Current?.CloseAtOnce();
        await D.Frames(3);
        Open();
        await D.Seconds(2);
    }

    async Task Now(string name, int page, int kind)
    {
        await Open(page, kind);
        await D.Look(name);
    }

    public override async Task Pictures()
    {
        await Now("hair", 1, 1);
        await Now("special", 2, 1);
        await Now("makeup", 1, 2);
        await Now("face", 1, 3);
        await Now("skin", 3, 4);
        await Now("dye", 4, 1);
    }
}

/// <summary>The same salons on an extended server: the search is written, and the tick for the fighting face is set.</summary>
sealed class SalonExtrasCase : SalonCase
{
    public override async Task Pictures()
    {
        guest.Extras = true;
        await Open(1, 1);
        await D.Look("hair");
        var view = Flow.Current.Native;
        view.Pick(1);
        view.ToggleFight();
        // the name of a look that is not the first, in capitals: the search does not care for them
        view.SetFind(Ms2.Formats.World.ReservedWords.StripTags(view.Looks[4].Name).ToUpperInvariant());
        await D.Seconds(1);
        await D.Look("hair-found");
        view.SetFind("no look has this name");
        await D.Seconds(0.5);
        await D.Look("hair-none");
        view.SetFind("");
        await D.Seconds(0.5);
        await Open(1, 2);
        await D.Look("makeup");
        await Open(3, 4);
        await D.Look("skin");
        guest.Extras = false;
    }
}

/// <summary>Saved looks for the wardrobe's checks: one whose things are partly gone, an empty one, and one with a two-handed weapon, a suit, a hat
/// whose time is over and gloves of another job.</summary>
sealed class WardrobeLooks
{
    public readonly ClosetTabStore Store = new();
    public readonly Dictionary<long, Item> Held = new();
    readonly UiModel model;
    long uid = 1;

    public WardrobeLooks(UiModel model)
    {
        this.model = model;
        Store.Limit = model.Tables.MaxClosetMaxCount;
        var plain = new List<WardrobeSlot>();
        foreach (var s in new[] { EquipSlot.RH, EquipSlot.CP, EquipSlot.CL, EquipSlot.PA, EquipSlot.MT, EquipSlot.EY, EquipSlot.EA, EquipSlot.BE, EquipSlot.GL, EquipSlot.SH })
            if (First(s, d => !Pair(d) && d.EquipSubtype != 0x16) is { } d) Put(plain, s, d, uid % 3 != 0);
        Store.Receive(new WardrobeTab(0, 0, 0, "Hunting", plain));
        Store.Receive(new WardrobeTab(1, 1, 0, "Party", []));
        var odd = new List<WardrobeSlot>();
        if (First(EquipSlot.RH, Pair) is { } bow) Put(odd, EquipSlot.RH, bow, true);
        if (First(EquipSlot.CL, d => d.EquipSubtype == 0x16) is { } suit) Put(odd, EquipSlot.CL, suit, true);
        if (First(EquipSlot.CP, static _ => true) is { } hat && Put(odd, EquipSlot.CP, hat, true) is { } old) old.ExpiryTime = 1;
        if (First(EquipSlot.GL, d => d.JobLimit.Count > 0 && !d.IsJobAllowed(Ms2.Ui.PlayerState.JobGroupOfSubJob(model.Player.SubJob))) is { } gloves) Put(odd, EquipSlot.GL, gloves, true);
        Store.Receive(new WardrobeTab(2, 0, 0, "Boss", odd));
    }

    bool Pair(ItemData d) => WornEquipment.IsTwoHanded(d, model.Tables.ItemModels);
    ItemData First(EquipSlot slot, Func<ItemData, bool> where) => model.Tables.ItemNameIds().Order().Select(i => model.Tables.Items.Get(i))
        .FirstOrDefault(d => d?.IconPath?.Length > 0 && model.Tables.ItemModels.ForItem(d)?.FirstSlotType == (int)slot && where(d));
    Item Put(List<WardrobeSlot> into, EquipSlot slot, ItemData d, bool held)
    {
        int grade = 1 + (int)uid % 5;
        into.Add(new WardrobeSlot(uid, d.Id, (int)slot - 1, grade));
        var item = Item.Create(model.Tables.Items, d.Id, grade);
        if (held) Held[uid] = item;
        uid++;
        return item;
    }

    public void Give(ClosetDialogController c, Action<Ms2.Net.Wire.IOutPacket> send)
    {
        (c.Store, c.Send, c.FindOwnedItem) = (Store, send, u => Held.GetValueOrDefault(u));
        c.OnTabReceived(0);
    }
}

/// <summary>The wardrobe with the <see cref="WardrobeLooks"/>.</summary>
sealed class WardrobeCase : TableCase
{
    public override string MovieField => "closetMovie";
    public override string ControllerField => "closet";
    ClosetDialogController C => (ClosetDialogController)D.Controller;
    WardrobeLooks looks;

    public override void Prepare() => looks ??= new WardrobeLooks(Model);
    public override void Open()
    {
        D.Call("ToggleCloset");
        if (C != null) looks.Give(C, D.Sent.Add);
    }
    public override async Task Pictures()
    {
        await D.Look("first");
        await Turn(1);
        await D.Look("empty");
        await Turn(2);
        await D.Look("odd");
    }
    async Task Turn(int look)
    {
        if (D.Page is PhoneClosetWindow w) await D.Tap(w.Tabs, "look " + look);
        else await D.On(ClosetWindow.XOfTab(look) + 60, 65, true);
        await D.Seconds(0.8);
    }
}
