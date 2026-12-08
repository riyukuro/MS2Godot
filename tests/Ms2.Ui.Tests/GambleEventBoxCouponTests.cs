using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UIGambleDialog (uigambledialog.cpp), UIItemEventOpenBoxDialog (uiitemeventopenboxdialog.cpp) and UIRandomCoupon
/// (uirandomcoupon.cpp) over their movies (needs MS2_DATA): the answers each one gives its movie's callbacks.</summary>
[NonParallelizable]   // sets MsTime's process-wide zone
[DataFixture]
public class GambleEventBoxCouponTests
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

    static (UiHost host, UiModel model) Load(UiController c)
    {
        Packs();
        if (packs.FindByFileName("Resource/Gfx", c.Movie + ".gfx") == null) Assert.Ignore("no " + c.Movie + " in this data");
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        p.Translate = k => k.TrimStart('$');
        var model = new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true };
        var host = new UiHost(p, c, model);
        Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 10; i++) p.Tick();
        return (host, model);
    }

    static List<Item> SomeItems(int n)
    {
        Packs();
        var tables = new UiModel(new GameTables(packs, "en")).Tables;
        var list = new List<Item>();
        foreach (int id in ItemFunctionSweepTests.ItemIds(packs))
        {
            var item = Item.Create(tables.Items, id, 1);
            if (item == null) continue;
            item.Count = (uint)(list.Count + 2);
            list.Add(item);
            if (list.Count == n) break;
        }
        if (list.Count < n) Assert.Ignore("not enough items in this data");
        return list;
    }

    [Test]
    [GameData]
    public void TheGambleBindsTheTalksRewardsOpensTheBoxAndAnswersTheTalk()
    {
        var items = SomeItems(2);
        int cleared = 0, next = 0;
        var c = new GambleDialogController { RewardItems = () => items, ClearReward = () => cleared++, SendTalkNext = () => next++ };
        var (host, model) = Load(c);
        c.OnGamble(0);
        Assert.That(c.Opened, Is.EqualTo(0), "only result 1 opens");
        c.OnGamble(GambleMessage.Open);
        Assert.That(c.Opened, Is.EqualTo(1));
        Assert.That(c.Binds, Is.EqualTo(new[] { "GambleDialog_1", "GambleDialog_2" }));
        Assert.That(model.ItemSlots.ContainsKey("GambleDialog_2"), Is.True);
        Assert.That(cleared, Is.EqualTo(1), "the reward list is emptied once the items are bound");
        Assert.That(Rt.ToInt32(host.Get(host.Entity, "m_resultItemCount")), Is.EqualTo(2));
        c.OnGamble(GambleMessage.Open);
        Assert.That(c.Binds.Count, Is.EqualTo(2), "the old binds are destroyed before the new ones");

        Assert.That(c.OnCallback("OnResult", Array.Empty<object>()), Is.True);
        Assert.That(next, Is.EqualTo(1), "OnResult answers the talk's next page (SendNpcTalkMode2(0))");
        Assert.That(c.EscapeKey(), Is.False);
        Assert.That(c.OnCallback("OnHideComplete", Array.Empty<object>()), Is.True);
        Assert.That(c.IsClosed, Is.True);
        Assert.That(model.ItemSlots.ContainsKey("GambleDialog_1"), Is.False, "closing destroys the binds");
    }

    [Test]
    [GameData]
    public void ACurrencyRewardIsNamedByItsAmountAndPayTypeIcon()
    {
        var c = new GambleDialogController();
        var (_, model) = Load(c);
        var tables = model.Tables;
        Item Make(int id, uint count)
        {
            var it = Item.Create(tables.Items, id, 1);
            if (it == null) Assert.Ignore("no item " + id + " in this data");
            it.Count = count;
            return it;
        }
        string payment = tables.Common("s_common_payment");
        if (string.IsNullOrEmpty(payment)) Assert.Ignore("no s_common_payment in this data");

        // meso (kind 6, currency 0, pay type 1): the grouped amount with the meso icon, the slot flag 0
        var (name, flag) = c.ResultName(Make(90000001, 12345));
        Assert.That(name, Is.EqualTo(Ms2.Quest.ClientFormat.Format(payment, NumberText.Group("12345"), "export_common_icon_meso_h21", -6)));
        Assert.That(flag, Is.EqualTo(0));

        // 90000018 (currency 7, pay type 8): no icon, so the name is "" and the flag stays 1
        if (Item.Create(tables.Items, 90000018, 1) != null)
            Assert.That(c.ResultName(Make(90000018, 3)), Is.EqualTo(("", 1)));

        // an item that is no currency keeps "{0} X {1}" and flag 1
        var plain = SomeItems(1)[0];
        Assume.That(TokenCurrency.PayTypeOfItem(plain.ItemId), Is.EqualTo(17));
        var (plainName, plainFlag) = c.ResultName(plain);
        Assert.That(plainName, Does.EndWith(" X " + plain.Count));
        Assert.That(plainFlag, Is.EqualTo(1));
    }

    [Test]
    public void PayTypeOfItemFollowsTheClientTables()
    {
        Assert.That(TokenCurrency.PayTypeOfItem(90000001), Is.EqualTo(1));
        Assert.That(TokenCurrency.PayTypeOfItem(90000004), Is.EqualTo(3));
        Assert.That(TokenCurrency.PayTypeOfItem(90000006), Is.EqualTo(4));
        Assert.That(TokenCurrency.PayTypeOfItem(90000020), Is.EqualTo(9));
        Assert.That(TokenCurrency.PayTypeOfItem(90000022), Is.EqualTo(12));
        Assert.That(TokenCurrency.PayTypeOfItem(90000027), Is.EqualTo(16));
        Assert.That(TokenCurrency.PayTypeOfItem(90000005), Is.EqualTo(17));
        Assert.That(TokenCurrency.PayTypeOfItem(11400001), Is.EqualTo(17));
    }

    [Test]
    [GameData]
    public void TheGambleWithoutRewardsOpensNothing()
    {
        var c = new GambleDialogController();
        Load(c);
        c.OnGamble(GambleMessage.Open);
        Assert.That(c.Opened, Is.EqualTo(0));
    }

    static ItemBoxEvent Event(int box) => new(5, 2000062, box, "title", "desc", "img/b.png", 3);

    [Test]
    [GameData]
    public void TheEventBoxShowsItsEventAndSendsOncePerSecond()
    {
        var box = SomeItems(1)[0].Data.Id;
        var sent = new List<EventRewardBoxRequest>();
        long now = 10_000;
        var notices = new List<string>();
        var e = Event(box);
        ItemBoxEvent current = e;
        var c = new ItemEventOpenBoxController { CurrentEvent = () => current, Send = sent.Add, NowMsec = () => now, Notice = notices.Add };
        c.SetEvent(e, "Title", "Desc");
        var (host, model) = Load(c);
        Assert.That(c.BoundSlot, Is.EqualTo($"ItemEventOpenBoxDialog_{box}"));
        Assert.That(model.ItemSlots.ContainsKey(c.BoundSlot), Is.True);
        Assert.That(host.Get(host.Child("m_title"), "text")?.ToString(), Is.EqualTo("Title"));

        c.SendEventReward();
        c.SendEventReward();
        Assert.That(sent.Count, Is.EqualTo(1), "SendPacketThrottled key 100: once a second");
        now += 1000;
        c.SendEventReward();
        Assert.That(sent.Count, Is.EqualTo(2));

        c.OnEventReward(new EventRewardMessage(1, false));
        Assert.That(c.IsClosed, Is.False, "only result 2 answers");
        c.OnEventReward(new EventRewardMessage(2, false));
        Assert.That(notices.Count, Is.EqualTo(1), "a failed answer shows the notice");
        Assert.That(c.IsClosed, Is.True);
        Assert.That(model.ItemSlots.ContainsKey($"ItemEventOpenBoxDialog_{box}"), Is.False);
    }

    [Test]
    [GameData]
    public void TheEventBoxKeepsItsEventAndTheSendWaitAcrossCloseAndReopen()
    {
        // vfunc_67 @0x140e47aa0 keeps m_178-m_190; SendPacketThrottled's table is the client's one g_packetThrottle (packet.cpp:223)
        var box = SomeItems(1)[0].Data.Id;
        var events = new ItemBoxEvents();
        var w = new Maple2.PacketLib.Tools.ByteWriter();
        w.WriteByte(0); w.WriteInt(1); w.WriteUnicodeString("ItemBox");
        w.WriteInt(5); w.WriteInt(2000062); w.WriteInt(box);
        w.WriteUnicodeString("title"); w.WriteUnicodeString("desc"); w.WriteUnicodeString("img/b.png"); w.WriteInt(3);
        events.Apply(GameEventMessage.Read(new Maple2.PacketLib.Tools.ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray())));
        var sent = new List<EventRewardBoxRequest>();
        long now = 10_000;
        var shared = new PacketThrottle();
        ItemEventOpenBoxController Open()
        {
            var e = events.Get(2000062)!;
            var c = new ItemEventOpenBoxController
            {
                CurrentEvent = () => events.Get(2000062), Send = sent.Add, NowMsec = () => now, Throttle = shared,
            };
            c.SetEvent(e, "Title", "Desc");
            Load(c);
            return c;
        }
        var first = Open();
        first.SendEventReward();
        Assert.That(sent.Count, Is.EqualTo(1));
        first.Close();
        Assert.That((first.EventName, first.EventDescription, first.BoxItemId), Is.EqualTo(("Title", "Desc", box)), "the close keeps the event");
        Assert.That(first.Banner, Is.EqualTo("img/b.png"));
        Assert.That(first.BoundSlot, Is.Empty, "the slot is dropped");
        Assert.That(events.Get(2000062), Is.Not.Null, "the field's event outlives the dialog");

        now += 500;
        var second = Open();
        second.SendEventReward();
        Assert.That(sent.Count, Is.EqualTo(1), "the reopened box still waits out the second");
        now += 500;
        second.SendEventReward();
        Assert.That(sent.Count, Is.EqualTo(2));
    }

    [Test]
    [GameData]
    public void TheEventBoxWithoutAnEventShowsTheNoticeAndCloses()
    {
        var notices = new List<string>();
        var sent = new List<EventRewardBoxRequest>();
        var c = new ItemEventOpenBoxController { CurrentEvent = () => null, Send = sent.Add, Notice = notices.Add };
        c.SetEvent(Event(0), "t", "d");
        Load(c);
        c.SendEventReward();
        Assert.That(sent, Is.Empty);
        Assert.That(notices.Count, Is.EqualTo(1));
        Assert.That(c.IsClosed, Is.True);
    }

    [Test]
    public void TheEventBoxDayIsTheServerTimeZonesDay()
    {
        var saved = Ms2.Net.MsTime.Save();
        try
        {
            long t = new DateTimeOffset(2024, 6, 15, 16, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
            Ms2.Net.MsTime.SetTimeZone(-32400, 0);   // UTC+9: 01:00 of the 16th
            Assert.That(ItemEventOpenBoxController.DayNumber(t), Is.EqualTo(20240616));
            Ms2.Net.MsTime.SetTimeZone(25200, 0);    // UTC-7: 09:00 of the 15th
            Assert.That(ItemEventOpenBoxController.DayNumber(t), Is.EqualTo(20240615));
            Assert.That(ItemEventOpenBoxController.ShouldOpen(20240615, 20240616), Is.True);
            Assert.That(ItemEventOpenBoxController.ShouldOpen(20240616, 20240616), Is.False);
        }
        finally { Ms2.Net.MsTime.Restore(saved); }
    }

    [Test]
    [GameData]
    public void TheEventBoxTextsReplaceTheValueWords()
    {
        Packs();
        var model = new UiModel(new GameTables(packs, "en")) { HasLocalPlayer = true };
        model.Player.Name = "Tester";
        Assert.That(ItemEventOpenBoxController.EventText(model, "Hi $MyPCName$!"), Is.EqualTo("Hi Tester!"));
        Assert.That(ItemEventOpenBoxController.EventText(model, null), Is.EqualTo(""));
    }

    [Test]
    [GameData]
    public void TheCouponPlaysItsPickAndSoundAndHides()
    {
        var sounds = new List<string>();
        object picked = null;
        var c = new RandomCouponController { PlaySound = sounds.Add, ProductSelected = p => picked = p };
        var (host, _) = Load(c);
        c.SetPick(0, 1, 2, "x");
        Assert.That(c.Showing, Is.False, "mode 0 is ignored");
        c.SetProduct("product");
        c.SetPick(1, 7, 3, "name");
        Assert.That(sounds, Is.EqualTo(new[] { "System_Random_Coupon_03" }));
        Assert.That(c.EscapeKey(), Is.True);
        Assert.That(c.OnCallback("onVibrate", Array.Empty<object>()), Is.True);
        Assert.That(c.OnCallback("onButtonShow", Array.Empty<object>()), Is.True);
        Assert.That(picked, Is.EqualTo("product"), "the picked product goes to the market");
        int hidden = 0;
        c.Hidden += () => hidden++;
        Assert.That(c.OnCallback("onHide", Array.Empty<object>()), Is.True);
        Assert.That((hidden, c.Showing, c.ButtonShown, c.Mode), Is.EqualTo((1, false, false, 0)));
    }

    [Test]
    [GameData]
    public void GambleBindResolvesPetSkinBadgeIcon()
    {
        // UIGambleDialog::SetResultItems (uigambledialog.cpp:180) passes spItem->GetIconPath() to bind;
        // for a pet skin badge (GemType 11), CGemPetSkin::vfunc_10 resolves the pet's item icon path.
        var c = new GambleDialogController();
        var (host, model) = Load(c);
        var tables = model.Tables;
        int badgeId = (int)tables.GemPetSkinBaseItemID;
        var pet = tables.Pets.Find(61000002) is { EnablePetExtraction: true } slime
            && tables.Items.Get((int)slime.GetItemId()) != null
            ? slime
            : tables.Pets.Ids.Select(tables.Pets.Find).FirstOrDefault(p => p.EnablePetExtraction && tables.Items.Get((int)p.GetItemId()) != null);
        Assert.That(pet, Is.Not.Null);
        string expectedIcon = tables.Items.Get((int)pet.GetItemId()).IconPath;
        Assert.That(expectedIcon, Is.Not.Empty);
        var badge = Item.Create(tables.Items, badgeId, 1);
        Assert.That(badge, Is.Not.Null);
        badge.Record = new Ms2.Net.Packets.EquipItem { Id = badgeId, GemType = 11, GemPetId = (int)pet.Id };
        c.RewardItems = () => new[] { badge };

        c.OnGamble(GambleMessage.Open);

        string boundIcon = Rt.ToString(host.Get(host.Get(host.Entity, "m_iconPaths"), "1"));
        Assert.That(boundIcon, Is.EqualTo(expectedIcon), "bind should pass the pet's item icon path");
        Assert.That(boundIcon, Is.Not.EqualTo(badge.Data.IconPath), "bind must not pass badge 70100000's missing Data.IconPath");
    }
}
