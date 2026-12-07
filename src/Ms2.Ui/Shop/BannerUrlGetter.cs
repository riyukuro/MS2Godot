using System;

namespace Ms2.Ui.Shop;

/// <summary>
/// CBannerUrlGetter (guess/bannerurlgetter.cpp:51-125, avatarpc.cpp:1540): fetches one active ad banner of
/// <see cref="Kind"/> from <see cref="AdBannerStore"/>, resolves or downloads its image through <see cref="BannerImages"/>
/// (UGC kind 0xcd), exposes <see cref="TakeReady"/> / <see cref="Path"/>, and opens its link when
/// <see cref="LinkType"/> is "link".
/// </summary>
public sealed class BannerUrlGetter : IDisposable
{
    /// <summary>UGC download kind passed by CBannerUrlGetter::RequestFile (bannerurlgetter.cpp:113, :123).</summary>
    public const int UgcKind = 0xcd;

    readonly BannerImages images;
    bool subscribed;

    public BannerUrlGetter(int kind, BannerImages images)
    {
        Kind = kind;
        this.images = images ?? throw new ArgumentNullException(nameof(images));
    }

    /// <summary>EAdBannerType queried from CAdBannerManagerCli (m_nKind, avatarpc.cpp:1540).</summary>
    public int Kind { get; }
    /// <summary>m_strUrl (+0x10): banner image URL.</summary>
    public string Url { get; private set; } = "";
    /// <summary>m_strLinkType (+0x18): compared against "link".</summary>
    public string LinkType { get; private set; } = "";
    /// <summary>m_strLink (+0x20): URL opened on click.</summary>
    public string Link { get; private set; } = "";
    /// <summary>m_strPath (+0x30): downloaded/cached movie path.</summary>
    public string Path { get; private set; } = "";
    /// <summary>m_bReady (+0x28): true once a banner image is available and not yet consumed by <see cref="TakeReady"/>.</summary>
    public bool Ready { get; private set; }

    /// <summary>CBannerUrlGetter::LoadBanner (@0x1409fb100, bannerurlgetter.cpp:57-67).</summary>
    public void LoadBanner(AdBannerStore store, int language, long now)
    {
        var banner = store?.FirstActive(Kind, language, now);
        if (banner == null) return;
        Url = banner.Str40 ?? "";
        LinkType = banner.Str30 ?? "";
        Link = banner.Str38 ?? "";
        RequestFile();
    }

    /// <summary>CBannerUrlGetter::TakeReady (@0x1409fb210, bannerurlgetter.cpp:70-76): returns and clears Ready.</summary>
    public bool TakeReady()
    {
        if (!Ready) return false;
        Ready = false;
        return true;
    }

    /// <summary>CBannerUrlGetter::OpenLink (@0x1409fb290, bannerurlgetter.cpp:85-93).</summary>
    public bool OpenLink(Action<string> openUrl)
    {
        if (!string.Equals(LinkType, "link", StringComparison.Ordinal) || !BannerImages.IsAllowedUrl(Link))
            return false;
        openUrl?.Invoke(Link);
        return true;
    }

    /// <summary>CBannerUrlGetter::RequestFile (@0x1409fb430, bannerurlgetter.cpp:111-125).</summary>
    public void RequestFile()
    {
        string cached = images.CachedPath(Url);
        if (cached.Length > 0)
        {
            Path = cached;
            Ready = true;
            return;
        }
        if (!BannerImages.IsAllowedUrl(Url)) return;
        Subscribe();
        images.Request(UgcKind, Url);
    }

    /// <summary>CBannerUrlGetter::OnNotify (@0x1409fb300, bannerurlgetter.cpp:96-108).</summary>
    void OnDownloadComplete(int type, string url, string path)
    {
        if (type != UgcKind || !string.Equals(url, Url, StringComparison.Ordinal)) return;
        Path = path;
        Ready = true;
        Unsubscribe();
    }

    void Subscribe()
    {
        if (subscribed) return;
        images.Ready += OnDownloadComplete;
        subscribed = true;
    }

    void Unsubscribe()
    {
        if (!subscribed) return;
        images.Ready -= OnDownloadComplete;
        subscribed = false;
    }

    /// <summary>~CBannerUrlGetter (@0x1409faff0, bannerurlgetter.cpp:51-54).</summary>
    public void Dispose() => Unsubscribe();
}
