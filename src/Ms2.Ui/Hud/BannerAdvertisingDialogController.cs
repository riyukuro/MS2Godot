using System;
using Ms2.Avm2;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIBannerAdvertisingDialog (client/ms2/uiattendgiftdialog.cpp:632-689; UI id 0x4eca, movie uibanneradvertisingdialog):
/// ref-counted title advertising banner shown alongside server list / message boxes, loading EAdBannerType 5 ("title")
/// through bounded web image download (CUgcDownloadBannerAdvertise, ugcmanager_2.cpp:1049-1068) and opening its link on click.
/// </summary>
public sealed class BannerAdvertisingDialogController : UiController
{
    /// <summary>UIBannerAdvertisingDialog::vfunc_48 (uiattendgiftdialog.h:108).</summary>
    public const int UiId = 0x4eca;
    /// <summary>UGC download kind for banner advertising downloads.</summary>
    public const int UgcKind = 0xce;

    public override string Movie => "uibanneradvertisingdialog";
    protected override string EntityMethod => "setImage";
    public override string TypeName => "BannerAdvertisingDialog";       // GetTypeName @0x141030f60 (:636)
    /// <summary>The ctor's SetFlag(1, 1) (uiattendgiftdialog.cpp:632): the Esc key and CloseAllDialogs pass it by (UIDialog::vfunc_13,
    /// uidialog.cpp:848; CUIService::IsDialogClosable, uiservice.cpp:1009).</summary>
    public override bool NotClosable => true;
    public override int LoadLayer => CommonDepth.PopupModal;            // m_2c = 0x22 (:632)

    /// <summary>Reference count for FUN_141031260 / FUN_1410312d0 (m_refs, :673-680).</summary>
    public int RefCount { get; private set; }
    /// <summary>Resolved local/virtual banner image path passed to setImage (m_image, :661).</summary>
    public string ImagePath { get; private set; } = "";
    /// <summary>Click-through URL (m_link, :668, :685).</summary>
    public string Link { get; private set; } = "";
    /// <summary>Active banner URL currently downloading.</summary>
    public string PendingUrl { get; private set; } = "";

    /// <summary>Banner store queried in <see cref="LoadTitleBanner"/> (CAdBannerManagerCli, :653).</summary>
    public AdBannerStore Store;
    /// <summary>Bounded banner image coordinator.</summary>
    public BannerImages Images;
    /// <summary>Current client language slot (GetLanguage).</summary>
    public Func<int> Language = () => 0;
    /// <summary>Current server time in unix seconds.</summary>
    public Func<long> ServerTime = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    /// <summary>Opens the clicked banner link (FUN_1418fe1c0, :668).</summary>
    public Action<string> OpenLink;
    /// <summary>Invoked when <see cref="AddRefShow"/> transitions <see cref="RefCount"/> from 0 to 1.</summary>
    public Action ShowRequested;
    /// <summary>Invoked when <see cref="ReleaseHide"/> drops <see cref="RefCount"/> to 0.</summary>
    public Action HideRequested;

    /// <summary>The banner drawn by the engine, null while the movie shows it.</summary>
    public BannerView Native;
    /// <summary>Puts the engine's banner where it belongs on a stage of that size.</summary>
    public Action<double, double> NativePlace = static (_, _) => { };

    bool loaded;
    bool shown;
    BannerImages subscribedImages;

    /// <summary>UIBannerAdvertisingDialog::vfunc_43 (@0x141030fe0, :642-647): anchors bottom-right with (-20, -20).</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Native != null) { NativePlace(stageW, stageH); return; }
        if (Host?.Entity is { } e) Host.Align(e, 8, -20, -20);
    }

    /// <summary>UIBannerAdvertisingDialog::OnLoadInit (@0x141031090, :650-655): loads active EAdBannerType 5 ("title") banner.</summary>
    public void LoadTitleBanner()
    {
        var data = Store?.FirstActive(AdBannerStore.Title, Language(), ServerTime());
        if (data != null) SetBanner(data.Str40 ?? "", data.Str38 ?? "");
    }

    /// <summary>UIBannerAdvertisingDialog::FUN_141031320 (@0x141031320, :683-688): records link and resolves/requests image.</summary>
    public void SetBanner(string imageUrl, string link)
    {
        Unsubscribe();
        Link = link ?? "";
        PendingUrl = imageUrl ?? "";
        if (Images == null || string.IsNullOrEmpty(PendingUrl)) return;
        string cached = Images.CachedPath(PendingUrl);
        if (cached.Length > 0) { SetImage(cached); return; }
        if (!BannerImages.IsAllowedUrl(PendingUrl)) return;
        Subscribe(Images);
        string path = Images.Request(UgcKind, PendingUrl);
        if (path.Length > 0) { Unsubscribe(); SetImage(path); }
    }

    void OnImageReady(int kind, string url, string path)
    {
        if (kind != UgcKind || !string.Equals(url, PendingUrl, StringComparison.Ordinal)) return;
        Unsubscribe();
        SetImage(path);
    }

    void Subscribe(BannerImages src)
    {
        if (subscribedImages == src) return;
        Unsubscribe();
        subscribedImages = src;
        subscribedImages.Ready += OnImageReady;
    }

    void Unsubscribe()
    {
        if (subscribedImages == null) return;
        subscribedImages.Ready -= OnImageReady;
        subscribedImages = null;
    }

    /// <summary>CUgcDownloadBannerAdvertise::ProcessResult (@0x141872f40, ugcmanager_2.cpp:1059-1067): applies downloaded image path.</summary>
    public void SetImage(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        ImagePath = path;
        if (loaded && Host != null) Apply();
    }

    void Apply()
    {
        if (Native != null) Native.Take(ImagePath);
        else Host.Invoke(Host.Entity, "setImage", ImagePath);
    }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();

    /// <summary>UIBannerAdvertisingDialog::OnLoadComplete (@0x141031120, :658-662): loads banner if needed and invokes setImage.</summary>
    public override void OnLoadComplete()
    {
        loaded = true;
        if (ImagePath.Length == 0 && PendingUrl.Length == 0 && Store != null) LoadTitleBanner();
        if (ImagePath.Length > 0 && Host != null) Apply();
    }

    /// <summary>UIBannerAdvertisingDialog::vfunc_28 (@0x1410311e0, :665-670): OnClickImage opens m_link.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (string.Equals(name, "OnClickImage", StringComparison.OrdinalIgnoreCase))
        {
            if (BannerImages.IsAllowedUrl(Link)) OpenLink?.Invoke(Link);
            return true;
        }
        return false;
    }

    /// <summary>UIBannerAdvertisingDialog::FUN_141031260 (@0x141031260, :673-677): ref-counted open.</summary>
    public void AddRefShow()
    {
        if (RefCount == 0)
        {
            shown = true;
            ShowRequested?.Invoke();
        }
        RefCount++;
    }

    /// <summary>UIBannerAdvertisingDialog::FUN_1410312d0 (@0x1410312d0, :680): ref-counted close.</summary>
    public void ReleaseHide()
    {
        if (RefCount <= 0) return;
        RefCount--;
        if (RefCount == 0) Close();
    }

    /// <summary>UIBannerAdvertisingDialog::vfunc_67 (@0x141030fb0, :639): clears RefCount, banner download/display
    /// state (so a later open re-queries OnLoadInit, uiattendgiftdialog.cpp:650-662), unsubscribes, and notifies HideRequested.</summary>
    public override void Close()
    {
        bool notifyHide = shown || RefCount > 0 || loaded;
        shown = false;
        Unsubscribe();
        loaded = false;
        RefCount = 0;
        PendingUrl = "";
        ImagePath = "";
        Link = "";
        if (Host != null) base.Close();
        if (notifyHide) HideRequested?.Invoke();
    }
}
