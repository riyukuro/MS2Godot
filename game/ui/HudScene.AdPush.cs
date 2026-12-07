using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// HUD wiring for <see cref="AdPushDialogController"/> (0x4f34, uiadpushdialog) and
/// <see cref="AdPushLimitedDialogController"/> (0x4f35, uiadpushlimiteddialog), plus
/// <see cref="BannerAdvertisingDialogController"/> (0x4eca, uibanneradvertisingdialog).
/// Web banner images go through <see cref="Net.BannerImageService"/> and are released on logout.
/// </summary>
public partial class HudScene
{
    AdPushDialogController adPush;
    MovieDialog adPushMovie;
    AdPushLimitedDialogController adPushLimited;
    MovieDialog adPushLimitedMovie;
    BannerAdvertisingDialogController bannerAdvertising;
    MovieDialog bannerAdvertisingMovie;

    /// <summary>Opens or refreshes the floating ad-push badge stack (UIAdPushDialog 0x4f34).</summary>
    internal AdPushDialogController EnsureAdPush()
    {
        if (adPush != null) return adPush;
        menuModel ??= NewModel();
        var live = Net.LiveSession.Instance;
        var c = new AdPushDialogController
        {
            ServerTime = () => live?.ServerTime ?? System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };
        c.BundleActivated += bundle => { if (!bundle.Minimized) OpenAdPushLimited(bundle); };
        c.BundleRemoved += bundle => { if (adPushLimited?.Owner == bundle) CloseAdPushLimited(); };
        adPush = c;
        if (uiRoot != null)
        {
            adPushMovie = new MovieDialog(assets, c, menuModel, ScreenMode.PixelSize(GetWindow()));
            uiRoot.AddChild(adPushMovie);
        }
        return c;
    }

    /// <summary>Opens the maximized limited bundle window (UIAdPushLimitedDialog 0x4f35) for <paramref name="bundle"/>.</summary>
    internal void OpenAdPushLimited(AdPushEntityLimitedBundle bundle)
    {
        if (bundle == null || uiRoot == null) return;
        CloseAdPushLimited();
        menuModel ??= NewModel();
        var live = Net.LiveSession.Instance;
        var c = new AdPushLimitedDialogController();
        c.SetOwner(bundle, live?.AdBanners, Net.BannerImageService.Images, 0,
            live?.ServerTime ?? System.DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        c.MinimizeToggled += (_, minimized) => { if (minimized) CloseAdPushLimited(); };
        var m = new MovieDialog(assets, c, menuModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (adPushLimitedMovie == m) { adPushLimitedMovie = null; adPushLimited = null; }
        };
        adPushLimited = c;
        adPushLimitedMovie = m;
        uiRoot.AddChild(m);
    }

    void CloseAdPushLimited()
    {
        if (adPushLimited != null && !adPushLimited.IsClosed) adPushLimited.Close();
        if (adPushLimitedMovie != null)
        {
            adPushLimitedMovie.Host.Unload();
            adPushLimitedMovie.QueueFree();
            adPushLimitedMovie = null;
        }
        adPushLimited = null;
    }

    /// <summary>Opens the ref-counted title banner advertising dialog (UIBannerAdvertisingDialog 0x4eca).</summary>
    internal BannerAdvertisingDialogController OpenBannerAdvertising()
    {
        if (bannerAdvertising == null)
        {
            var live = Net.LiveSession.Instance;
            bannerAdvertising = new BannerAdvertisingDialogController
            {
                Store = live?.AdBanners,
                Images = Net.BannerImageService.Images,
                ServerTime = () => live?.ServerTime ?? System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                OpenLink = WebBrowser.Navigate,
                ShowRequested = ShowBannerAdvertisingMovie,
                HideRequested = CloseBannerAdvertisingMovie,
            };
        }
        bannerAdvertising.AddRefShow();
        return bannerAdvertising;
    }

    void ShowBannerAdvertisingMovie()
    {
        if (bannerAdvertisingMovie != null || bannerAdvertising == null || uiRoot == null) return;
        menuModel ??= NewModel();
        bannerAdvertisingMovie = new MovieDialog(assets, bannerAdvertising, menuModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(bannerAdvertisingMovie);
    }

    void CloseBannerAdvertisingMovie()
    {
        if (bannerAdvertisingMovie == null) return;
        bannerAdvertisingMovie.Host.Unload();
        bannerAdvertisingMovie.QueueFree();
        bannerAdvertisingMovie = null;
    }

    void TickAdPush() => adPush?.Tick((long)Time.GetTicksMsec());

    void CleanupAdPush()
    {
        CloseAdPushLimited();
        CloseBannerAdvertisingMovie();
        adPush?.CloseAll();
        adPush = null;
        bannerAdvertising = null;
    }
}
