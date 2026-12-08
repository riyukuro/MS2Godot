using Maple2.PacketLib.Tools;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The Meret Market's star shop button (IsStarPointEventActive, meratmarketbasketinfo.cpp:2574, driven by GameEventStarShop,
/// gameevent.cpp:4997-5009) and the home banner images (ApplyBanners @0x1412ee610 -> FUN_14102a0b0, ugcimagepath.cpp:579;
/// OnBannerImageLoaded @0x14130bf20, uimeratmarketdialog.cpp:5919).</summary>
public partial class MeratMarketDialogTests
{
    const int StarNpc = 11000001;

    static GameEventMessage StarShopMessage(byte kind, int id, int npc)
    {
        var w = new ByteWriter();
        w.WriteByte(kind); w.WriteInt(2);
        w.WriteUnicodeString("StarShop"); w.WriteInt(id); w.WriteInt(npc);
        w.WriteUnicodeString("FinishPayback"); w.WriteInt(id + 1);
        return GameEventMessage.Read(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()));
    }

    /// <summary>GameEventStarShop::vfunc_4 (@0x1403cdb10, gameevent.cpp:4997) reads the npc id (m_d0) and the packet goes on to the
    /// next event; OnStart (:5005) sets CGameEventValueStarShop to the npc, the end (vfunc_6, :5009) sets 0. The manager starts a
    /// new id only (gameeventmanagercli.cpp Add), Remove ends it, Update ends and starts again, Clear ends every held event.</summary>
    [Test]
    public void TheStarShopEventIsReadAndSetsTheStarPointFlag()
    {
        var m = StarShopMessage(0, 5, StarNpc);
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Is.EqualTo(new object[] { new StarShopEvent(5, StarNpc), new FinishPaybackEvent(6) }));

        var v = new StarShopEventValue { NpcKnown = n => n == StarNpc };
        var seen = new List<int>();
        v.Changed += () => seen.Add(v.Value);
        Assert.That(v.Active, Is.False);
        v.Apply(m);
        Assert.That((v.Value, v.Active), Is.EqualTo((StarNpc, true)));
        v.Apply(StarShopMessage(1, 5, 42));
        Assert.That(v.Value, Is.EqualTo(StarNpc), "an id already held is not started again");
        v.Apply(StarShopMessage(3, 5, 42));
        Assert.That((v.Value, v.Active), Is.EqualTo((42, false)), "an npc the data does not have is no star point event");
        v.Apply(new GameEventMessage(2, Array.Empty<ShutdownInteractObjectEvent>(), new[] { 99 }, false));
        Assert.That(v.Value, Is.EqualTo(42), "another id's removal leaves the slot");
        v.Apply(new GameEventMessage(2, Array.Empty<ShutdownInteractObjectEvent>(), new[] { 5 }, false));
        Assert.That(v.Value, Is.Zero);
        v.Apply(m);
        v.Clear();
        Assert.That((v.Value, v.Active), Is.EqualTo((0, false)));
        v.Clear();
        Assert.That(seen, Is.EqualTo(new[] { StarNpc, 0, 42, 0, StarNpc, 0 }));
    }

    /// <summary>initData (uimeratmarketdialog.cpp:673) hands the movie useStarShop = IsStarPointEventActive; OnGameEventChanged (:5829)
    /// of a StarShop event added (0) or removed (1) marks m_dirty 0x10 and the next frame (vfunc_15, :959) invokes updateStarShop with
    /// the flag; an update (2) or another event's change does not.</summary>
    [Test, GameData]
    public void TheStarShopButtonFollowsTheStarPointEvent()
    {
        var (_, model) = Tables();
        model.Player.StarPointEvent = true;
        var c = new MeratMarketDialogController { Send = _ => { } };
        var calls = new List<(string, object[])>();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 60_000_000);
        p.StageW = 1600; p.StageH = 1200;
        p.Translate = k => k.TrimStart('$');
        var host = new UiHost(p, c, model) { Invoked = (_, n, a) => calls.Add((n, a)) };
        Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 20; i++) p.Tick();
        Assert.That(rt.Errors, Is.Empty);
        var init = calls.Single(x => x.Item1 == "initData").Item2.Single();
        Assert.That(host.Get(init, "useStarShop"), Is.EqualTo(true));

        calls.Clear();
        c.OnGameEventChanged("StarShop", 2);
        c.OnGameEventChanged("PremiumMarketSale", 0);
        c.Tick();
        Assert.That(calls.Select(x => x.Item1), Has.None.EqualTo("updateStarShop"));
        model.Player.StarPointEvent = false;
        c.OnGameEventChanged("StarShop", 1);
        c.Tick();
        c.Tick();
        Assert.That(calls.Where(x => x.Item1 == "updateStarShop").Select(x => x.Item2.Single()), Is.EqualTo(new object[] { false }),
            "one call at the next frame");
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>FUN_14102a0b0 (ugcimagepath.cpp:579): a banner whose url is cached gets its file as imgpath at once; an uncached url
    /// starts one bounded download and the slot stays blank; a refused url never downloads. The download's end
    /// (CUgcDownloadShopBanner::ProcessResult, ugcmanager_2.cpp:1106) reaches OnBannerImageLoaded (:5919), which hands a home banner
    /// (0xcc) to the home page's setBanner; a failed download leaves the slot blank.</summary>
    [Test, GameData]
    public void TheHomeBannerImagesAreCachedOrDownloadedOnce()
    {
        var (_, model) = Tables();
        const string cached = "https://cdn.example.com/banner/a.png", fresh = "https://cdn.example.com/banner/b.jpg",
            failed = "https://cdn.example.com/banner/c.png";
        var images = new BannerImages { Exists = n => n == BannerImages.FileName(cached) };
        var asked = new List<(int, string)>();
        images.DownloadRequested += (k, u, _) => asked.Add((k, u));
        AdBannerData B(string id, string url) => new(AdBannerStore.Merat, id, "merat", "text2", "text3", url, -1, Now - 10, Now + 10);
        var banners = new[] { B("a", cached), B("b", fresh), B("c", failed), B("d", "http://127.0.0.1/x.png"), B("e", "") };
        var c = new MeratMarketDialogController
        {
            Send = _ => { }, Images = images, MeratBanners = () => banners, Buyer = new MeratBuyer { ServerTime = () => Now },
        };
        var (host, errs, tick) = Load(c, model);
        Assert.That(errs, Is.Empty);
        Assert.That(new[] { "a", "b", "c", "d", "e" }.Select(k => c.FindBanner(k)?.ImgPath),
            Is.EqualTo(new[] { BannerImages.BannerPath(cached), "", "", "", "" }));
        Assert.That(asked, Is.EqualTo(new[] { (0xcc, fresh), (0xcc, failed) }), "one download per uncached allowed url");

        var calls = new List<(string, object[])>();
        host.Invoked = (_, n, a) => calls.Add((n, a));
        images.Completed(0xcc, failed, false);
        Assert.That(c.FindBanner("c").ImgPath, Is.Empty, "a failed download leaves the slot blank");
        images.Completed(0xcc, fresh, true);
        tick();
        Assert.That(errs, Is.Empty);
        Assert.That(c.FindBanner("b").ImgPath, Is.EqualTo(BannerImages.BannerPath(fresh)));
        Assert.That(calls.Where(x => x.Item1 == "setBanner").Select(x => (x.Item2[0], x.Item2[1])),
            Is.EqualTo(new[] { ((object)"b", (object)BannerImages.BannerPath(fresh)) }));
        Assert.That(images.InFlightCount, Is.Zero);
    }

    /// <summary>OnBannerImageLoaded (uimeratmarketdialog.cpp:5919) of a home product banner (0xd2, feature 0x108): the image's end
    /// finds the banner's product on the home tab (FindProductInTab), rebuilds its row with the image and hands it to the home
    /// page's updateBg with the row's index.</summary>
    [Test, GameData]
    public void TheHomeProductBannerImageUpdatesItsRow()
    {
        var (t, model) = Tables();
        const string url = "https://cdn.example.com/banner/home.png";
        var images = new BannerImages();
        var banners = new[] { new AdBannerData(AdBannerStore.Merat, "homeproduct_a", "merat", "text2", "text3", url, -1, Now - 10, Now + 10) };
        var c = new MeratMarketDialogController
        {
            Send = _ => { }, Feature = f => f == 0x108, Images = images, MeratBanners = () => banners,
            Buyer = new MeratBuyer { ServerTime = () => Now },
        };
        var (host, errs, tick) = Load(c, model);
        Assert.That(c.FindBanner("homeproduct_a")?.Type, Is.EqualTo(0xd2));
        int item = OtherItem(t);
        c.Held.Apply(new MeretMarketBrowse
        {
            Mode = 0x65, Page = 0,
            HomeGroups = new[] { new List<MeratProduct> { Ad(500, p => { p.Category = "homeproduct_a"; p.ItemId = item; }) }, new(), new() },
        });
        c.BuildItemList(0);
        tick();
        var calls = new List<(string, object[])>();
        host.Invoked = (_, n, a) => calls.Add((n, a));
        images.Completed(0xd2, url, true);
        tick();
        Assert.That(errs, Is.Empty);
        var bg = calls.Where(x => x.Item1 == "updateBg").Select(x => x.Item2).Single();
        Assert.That(Rt.ToNumber(bg[1]), Is.EqualTo(0), "the banner's row index");
        Assert.That(host.Get(bg[0], "sn"), Is.EqualTo(500));
        Assert.That(c.FindBanner("homeproduct_a").ImgPath, Is.EqualTo(BannerImages.BannerPath(url)));
    }
}
