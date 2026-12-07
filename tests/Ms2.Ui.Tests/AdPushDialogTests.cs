using System;
using System.Collections.Generic;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[DataFixture]
public sealed class AdPushDialogTests
{
    static MeratProduct MakeProduct(int id, string name = "Starter Pack", long price = 1000, long salePrice = 500,
        int remainSec = 3665, int limit = 10, int sold = 0, string icon = "") =>
        new()
        {
            Premium = new MeratPremiumProduct
            {
                Id = id,
                Type = 3,
                Name = name,
                Price = price,
                SalePrice = salePrice,
                Currency = 1,
                Value104 = remainSec,
                LimitCount = limit,
                SoldCount = sold,
                Icon = icon,
            },
        };

    [Test]
    public void AdPushDialog_GatesActivationOnAll3FlagsDeduplicatesAndExpiresOnTick()
    {
        long now = 1000;
        var ctrl = new AdPushDialogController { ServerTime = () => now };
        var activated = new List<int>();
        var removed = new List<int>();
        ctrl.BundleActivated += b => activated.Add(b.Product.Premium.Id);
        ctrl.BundleRemoved += b => removed.Add(b.Product.Premium.Id);

        var first = ctrl.AddBundle(MakeProduct(42, remainSec: 5));
        Assert.That(first, Is.Not.Null);
        Assert.That(ctrl.AddBundle(MakeProduct(42, remainSec: 5)), Is.Null, "duplicate product SN suppressed");
        Assert.That(ctrl.Pending, Has.Count.EqualTo(1));
        Assert.That(ctrl.Entities, Is.Empty);

        Assert.That(ctrl.Refresh(AdPushDialogController.FlagLoaded | AdPushDialogController.FlagLocalPc), Is.False);
        Assert.That(activated, Is.Empty);

        Assert.That(ctrl.Refresh(AdPushDialogController.FlagBundlesReady), Is.True);
        Assert.That(activated, Is.EqualTo(new[] { 42 }));
        Assert.That(first.RemainText, Is.EqualTo("00:00:05"));

        // Tick after 1000ms updates remain text; past expiry removes bundle
        now = 1006;
        ctrl.Tick(1000);
        Assert.That(removed, Is.EqualTo(new[] { 42 }));
        Assert.That(ctrl.Entities, Is.Empty);
    }

    [Test]
    public void AdPushDialog_UpdateBundlesDropsSoldOutAndFormatsLongHours()
    {
        Assert.That(AdPushEntityLimitedBundle.FormatRemainTime(3665), Is.EqualTo("01:01:05"));
        Assert.That(AdPushEntityLimitedBundle.FormatRemainTime(100 * 3600 + 61), Is.EqualTo("100:01:01"));

        var ctrl = new AdPushDialogController { ServerTime = () => 100 };
        ctrl.Refresh(AdPushDialogController.AllReadyFlags);
        var b = ctrl.AddBundle(MakeProduct(77, limit: 5, sold: 2));
        Assert.That(b, Is.Not.Null);
        Assert.That(ctrl.Entities, Has.Count.EqualTo(1));

        ctrl.UpdateBundles(MakeProduct(77, limit: 5, sold: 5));
        Assert.That(ctrl.Entities, Is.Empty);
    }

    [Test]
    public void AdPushDialog_CloseClearsActiveAndPendingBundlesAndRaisesRemoved()
    {
        var ctrl = new AdPushDialogController { ServerTime = () => 100 };
        var removed = new List<int>();
        ctrl.BundleRemoved += b => removed.Add(b.Product.Premium.Id);

        ctrl.Refresh(AdPushDialogController.AllReadyFlags);
        ctrl.AddBundle(MakeProduct(81));
        Assert.That(ctrl.Entities, Has.Count.EqualTo(1));

        ctrl.Close();
        Assert.That(ctrl.Entities, Is.Empty);
        Assert.That(ctrl.Pending, Is.Empty);
        Assert.That(removed, Is.EqualTo(new[] { 81 }));
        Assert.That(ctrl.AddBundle(MakeProduct(81)), Is.Not.Null, "product SN dedupe set cleared by Close");
    }

    [Test]
    public void AdPushLimitedDialog_ResolvesTitleFallbackBannerAndCallbacks()
    {
        Assert.That(AdPushLimitedDialogController.ResolveTitle("", 0), Is.EqualTo("$s_adpush_title_free"));
        Assert.That(AdPushLimitedDialogController.ResolveTitle("", 100), Is.EqualTo("$s_adpush_title_default"));
        Assert.That(AdPushLimitedDialogController.ResolveTitle("Bundle", 0), Is.EqualTo("Bundle"));

        var banners = new AdBannerStore();
        banners.Apply(new BannerList(new[]
        {
            new AdBannerData(AdBannerStore.Merat, "limited_bg", "merat", "", "", "https://cdn.example.com/lim.png", -1, 100, 500),
        }));
        var images = new BannerImages();
        var bundle = new AdPushEntityLimitedBundle(1, MakeProduct(99, name: "", salePrice: 0, icon: "limited_bg"));
        var dlg = new AdPushLimitedDialogController();
        dlg.SetOwner(bundle, banners, images, 0, 200);

        Assert.That(dlg.Title, Is.EqualTo("$s_adpush_title_free"));
        Assert.That(dlg.BannerEmpty, Is.True);

        images.Completed(AdPushLimitedDialogController.BannerUgcKind, "https://cdn.example.com/lim.png", true);
        Assert.That(dlg.BannerEmpty, Is.False);
        Assert.That(dlg.BannerImagePath, Does.StartWith(BannerImages.Folder + "/"));

        bool bought = false, minimized = false;
        dlg.BuyRequested += _ => bought = true;
        dlg.MinimizeToggled += (_, m) => minimized = m;
        Assert.That(dlg.OnCallback("onClickBuy", Array.Empty<object>()), Is.True);
        Assert.That(bought, Is.True);
        Assert.That(dlg.OnCallback("onClickMinMax", new object[] { true }), Is.True);
        Assert.That(minimized, Is.True);
        Assert.That(bundle.Minimized, Is.True);
    }

    [Test, GameData]
    public void AdPushAndLimitedMovies_LoadCleanlyOnGameData()
    {
        var m = HudTests.Model();

        bool adListRequested = false;
        var push = new AdPushDialogController { RequestAdList = () => adListRequested = true };
        var pushHost = HudTests.Load(push, m);
        Assert.That(pushHost.RT.Errors, Is.Empty);
        Assert.That(adListRequested, Is.True);
        Assert.That(push.RefreshFlags & AdPushDialogController.FlagLoaded, Is.EqualTo(AdPushDialogController.FlagLoaded));

        var bundle = new AdPushEntityLimitedBundle(1, MakeProduct(55, name: "Promo"));
        var limited = new AdPushLimitedDialogController();
        limited.SetOwner(bundle);
        var limitedHost = HudTests.Load(limited, m);
        Assert.That(limitedHost.RT.Errors, Is.Empty);
        Assert.That(limited.Title, Is.EqualTo("Promo"));
    }
}
