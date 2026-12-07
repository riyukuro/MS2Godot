using System;
using System.Collections.Generic;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[DataFixture]
public sealed class BannerAdvertisingTests
{
    [Test]
    public void AdBannerStore_FirstActiveAndFindByName_PreferLanguageSlotThenWildcard()
    {
        var store = new AdBannerStore();
        store.Apply(new BannerList(new[]
        {
            new AdBannerData(5, "title_any", "title", "link", "https://example.com/any", "https://example.com/any.png", -1, 100, 200),
            new AdBannerData(5, "title_kr", "title", "link", "https://example.com/kr", "https://example.com/kr.png", 0, 100, 200),
            new AdBannerData(2, "promo_a", "merat", "link", "https://example.com/p", "https://example.com/p.png", -1, 100, 200),
            new AdBannerData(5, "expired", "title", "link", "https://example.com/old", "https://example.com/old.png", 0, 10, 50),
        }));

        Assert.That(store.FirstActive(AdBannerStore.Title, 0, 150)?.TypeName, Is.EqualTo("title_kr"));
        Assert.That(store.FirstActive(AdBannerStore.Title, 1, 150)?.TypeName, Is.EqualTo("title_any"));
        Assert.That(store.FirstActive(AdBannerStore.Title, 0, 250), Is.Null);
        Assert.That(store.FindByName(AdBannerStore.Merat, "promo_a", 0, 150)?.Str40, Is.EqualTo("https://example.com/p.png"));

        store.Clear();
        Assert.That(store.All, Is.Empty);
    }

    [Test]
    public void BannerImages_EnforcesUrlValidationInFlightBoundAndClear()
    {
        var requested = new List<(int Kind, string Url, string File)>();
        var ready = new List<(int Kind, string Url, string Path)>();
        var images = new BannerImages();
        images.DownloadRequested += (k, u, f) => requested.Add((k, u, f));
        images.Ready += (k, u, p) => ready.Add((k, u, p));

        Assert.That(BannerImages.IsAllowedUrl("file:///etc/passwd"), Is.False);
        Assert.That(BannerImages.IsAllowedUrl("../evil.png"), Is.False);
        Assert.That(BannerImages.FileName("https://cdn.example.com/banner.jpg"), Does.EndWith(".jpg"));
        Assert.That(BannerImages.FileOfPath("./Custom/Download/Banner/abc123.png"), Is.EqualTo("abc123.png"));
        Assert.That(BannerImages.FileOfPath("./Custom/Download/Banner/../evil.png"), Is.Null);

        for (int i = 0; i < BannerImages.MaxInFlight + 2; i++)
            images.Request(0xcd, $"https://cdn.example.com/b{i}.png");

        Assert.That(requested.Count, Is.EqualTo(BannerImages.MaxInFlight));
        Assert.That(images.InFlightCount, Is.EqualTo(BannerImages.MaxInFlight));

        images.Completed(0xcd, "https://cdn.example.com/b0.png", true);
        Assert.That(images.InFlightCount, Is.EqualTo(BannerImages.MaxInFlight - 1));
        Assert.That(ready, Has.Count.EqualTo(1));

        images.Clear();
        Assert.That(images.InFlightCount, Is.EqualTo(0));
    }

    [Test]
    public void BannerUrlGetter_LoadsActiveBannerDownloadsAndOpensLinkOnlyWhenLinkType()
    {
        var store = new AdBannerStore();
        store.Apply(new BannerList(new[]
        {
            new AdBannerData(3, "pc", "pcbang", "link", "https://example.com/go", "https://cdn.example.com/pc.png", -1, 100, 300),
        }));
        var images = new BannerImages();
        using var getter = new BannerUrlGetter(AdBannerStore.PcBang, images);

        getter.LoadBanner(store, 0, 200);
        Assert.That(getter.Ready, Is.False);
        Assert.That(getter.TakeReady(), Is.False);

        images.Completed(BannerUrlGetter.UgcKind, "https://cdn.example.com/pc.png", true);
        Assert.That(getter.Ready, Is.True);
        Assert.That(getter.TakeReady(), Is.True);
        Assert.That(getter.TakeReady(), Is.False);
        Assert.That(getter.Path, Does.StartWith(BannerImages.Folder + "/"));

        string opened = null;
        Assert.That(getter.OpenLink(u => opened = u), Is.True);
        Assert.That(opened, Is.EqualTo("https://example.com/go"));
    }

    [Test]
    public void BannerAdvertisingDialog_RefCountedShowHideAndClickLink()
    {
        int shows = 0, hides = 0;
        string clicked = null;
        var ctrl = new BannerAdvertisingDialogController
        {
            ShowRequested = () => shows++,
            HideRequested = () => hides++,
            OpenLink = u => clicked = u,
        };

        ctrl.AddRefShow();
        ctrl.AddRefShow();
        Assert.That(ctrl.RefCount, Is.EqualTo(2));
        Assert.That(shows, Is.EqualTo(1));

        ctrl.ReleaseHide();
        Assert.That(ctrl.RefCount, Is.EqualTo(1));
        Assert.That(hides, Is.EqualTo(0));

        ctrl.SetBanner("https://cdn.example.com/t.png", "https://example.com/title");
        Assert.That(ctrl.OnCallback("OnClickImage", Array.Empty<object>()), Is.True);
        Assert.That(clicked, Is.EqualTo("https://example.com/title"));

        ctrl.ReleaseHide();
        Assert.That(ctrl.RefCount, Is.EqualTo(0));
        Assert.That(hides, Is.EqualTo(1));
    }

    [Test, GameData]
    public void BannerAdvertisingDialog_LoadsMovieAndAppliesImage()
    {
        var m = HudTests.Model();
        var store = new AdBannerStore();
        store.Apply(new BannerList(new[]
        {
            new AdBannerData(AdBannerStore.Title, "t1", "title", "link", "https://example.com/t", "https://cdn.example.com/t.png", -1, 100, 300),
        }));
        var images = new BannerImages { Exists = _ => true };
        string clicked = null;
        var ctrl = new BannerAdvertisingDialogController
        {
            Store = store,
            Images = images,
            ServerTime = () => 200,
            OpenLink = u => clicked = u,
        };

        var host = HudTests.Load(ctrl, m);
        Assert.That(host.RT.Errors, Is.Empty);
        Assert.That(ctrl.ImagePath, Does.StartWith(BannerImages.Folder + "/"));
        Assert.That(ctrl.Link, Is.EqualTo("https://example.com/t"));
        Assert.That(ctrl.OnCallback("OnClickImage", Array.Empty<object>()), Is.True);
        Assert.That(clicked, Is.EqualTo("https://example.com/t"));
    }

    [Test]
    public void LruCache_ClearEvictsAllEntries()
    {
        var evicted = new List<string>();
        var cache = new LruCache<int, string>(4, onEvict: evicted.Add);
        cache.Set(1, "a");
        cache.Set(2, "b");
        cache.Clear();
        Assert.That(cache.Count, Is.EqualTo(0));
        Assert.That(evicted, Is.EquivalentTo(new[] { "a", "b" }));
    }
}
