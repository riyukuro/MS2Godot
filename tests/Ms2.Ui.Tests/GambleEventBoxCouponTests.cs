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
}
