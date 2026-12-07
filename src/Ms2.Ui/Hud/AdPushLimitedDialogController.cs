using System;
using System.Collections.Generic;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIAdPushLimitedDialog (client/ms2/uiadpushlimiteddialog.cpp:96-465; UI id 0x4f35, movie uiadpushlimiteddialog):
/// maximized offer window for an <see cref="AdPushEntityLimitedBundle"/>, resolving optional Merat banners through
/// <see cref="AdBannerStore.FindByName"/> and <see cref="BannerImages"/> (UGC kind 0xcf), forwarding buy clicks, and
/// minimizing back to the badge stack.
/// </summary>
public sealed class AdPushLimitedDialogController : UiController
{
    /// <summary>UIAdPushLimitedDialog::vfunc_48 (uiadpushlimiteddialog.h).</summary>
    public const int UiId = 0x4f35;
    /// <summary>UGC download kind for limited-bundle shop banner images (uiadpushlimiteddialog.cpp:384).</summary>
    public const int BannerUgcKind = 0xcf;

    public override string Movie => "uiadpushlimiteddialog";
    protected override string EntityMethod => "initData";
    public override string TypeName => "AdPushLimitedDialog";     // GetTypeName @0x140e020f0 (:115)
    public override int LoadLayer => CommonDepth.Dialog;          // m_2c = 0x19 (:105)

    /// <summary>Owning limited bundle entity (m_spOwner).</summary>
    public AdPushEntityLimitedBundle Owner { get; private set; }
    /// <summary>Resolved banner image path (m_spBanner->m_strImgPath).</summary>
    public string BannerImagePath { get; private set; } = "";
    /// <summary>True when a matching banner was found but its image is still downloading (m_bBannerEmpty, :386).</summary>
    public bool BannerEmpty { get; private set; }
    /// <summary>Title shown in the offer header (premium name or $s_adpush_title_free / $s_adpush_title_default, :135-143).</summary>
    public string Title { get; private set; } = "";

    /// <summary>Raised on onClickBuy (UIAdPushLimitedDialog::OnClickBuy @0x140e039c0, :416-462).</summary>
    public event Action<AdPushEntityLimitedBundle> BuyRequested;
    /// <summary>Raised on onClickBuy with parsed ASClickOutData product key and optional priceType (:423-434).</summary>
    public event Action<AdPushEntityLimitedBundle, MeratKey, int?> BuyClick;
    /// <summary>Raised on onClickMinMax (AdPushLimitedDialog.setMinMax).</summary>
    public event Action<AdPushEntityLimitedBundle, bool> MinimizeToggled;

    bool loaded;
    BannerImages boundImages;
    string pendingBannerUrl = "";

    /// <summary>
    /// UIAdPushLimitedDialog::SetOwner (@0x140e03420, :365-390): binds the bundle and resolves any Merat ad banner
    /// matching the product's icon/banner name via <see cref="AdBannerStore.FindByName"/>.
    /// </summary>
    public void SetOwner(AdPushEntityLimitedBundle owner, AdBannerStore banners = null, BannerImages images = null,
        int language = 0, long nowSeconds = 0)
    {
        UnsubscribeBanner();
        Owner = owner;
        BannerEmpty = false;
        BannerImagePath = "";
        pendingBannerUrl = "";
        if (owner?.Product?.Premium is not { } p) return;

        Title = ResolveTitle(p.Name, p.SalePrice);
        if (banners != null && !string.IsNullOrEmpty(p.Icon))
        {
            var banner = banners.FindByName(AdBannerStore.Merat, p.Icon, language, nowSeconds);
            if (banner != null && !string.IsNullOrEmpty(banner.Str40) && images != null)
            {
                pendingBannerUrl = banner.Str40;
                string cached = images.Request(BannerUgcKind, pendingBannerUrl);
                if (cached.Length > 0)
                {
                    BannerImagePath = cached;
                }
                else
                {
                    BannerEmpty = true;
                    boundImages = images;
                    boundImages.Ready += OnBannerDownloadReady;
                }
            }
        }
    }

    /// <summary>UIAdPushLimitedDialog::OnLoadComplete (@0x140e02140, :135-143): default title fallback.</summary>
    public static string ResolveTitle(string name, long salePrice) =>
        !string.IsNullOrEmpty(name) ? name : salePrice == 0 ? "$s_adpush_title_free" : "$s_adpush_title_default";

    /// <summary>Builds the AS3 initData payload matching ASMeratMarketLimitedProduct (:128-148).</summary>
    public Dictionary<string, object> BuildInitData()
    {
        var p = Owner?.Product?.Premium;
        string title = p != null ? ResolveTitle(p.Name, p.SalePrice) : "$s_adpush_title_default";
        Title = title;
        bool hasBanner = BannerImagePath.Length > 0;
        return new Dictionary<string, object>
        {
            ["minimize"] = false,
            ["title"] = title,
            ["type"] = hasBanner ? "banner" : "normal",
            ["bgPath"] = hasBanner ? BannerImagePath : "bg1",
            ["itemName"] = p?.Name ?? "",
            ["price"] = (p?.Price ?? 0).ToString(),
            ["salePrice"] = (p?.SalePrice ?? 0).ToString(),
            ["priceType"] = (int)(p?.Currency ?? 1),
            ["remain"] = Owner?.RemainText ?? "",
        };
    }

    /// <summary>UIAdPushLimitedDialog::OnLoadComplete (@0x140e02140, :121-153): pushes initData to the loaded movie.</summary>
    public override void OnLoadComplete()
    {
        loaded = true;
        if (Owner?.Product == null || Host == null) return;
        Host.Invoke("initData", BuildInitData());
    }

    /// <summary>UIAdPushLimitedDialog::FUN_140e036e0 (@0x140e036e0, :394-413): applies newly downloaded banner image.</summary>
    public void OnBannerImageReady(string imgPath)
    {
        if (Owner == null || string.IsNullOrEmpty(imgPath)) return;
        BannerImagePath = imgPath;
        BannerEmpty = false;
        if (loaded && Host != null)
            Host.Invoke("initData", BuildInitData());
    }

    /// <summary>UIAdPushLimitedDialog::vfunc_28 (@0x140e02890, :211-233): handles onClickBuy and onClickMinMax.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (string.Equals(name, "onClickBuy", StringComparison.OrdinalIgnoreCase))
        {
            if (Owner != null)
            {
                var (oid, priceType) = ParseClickOutData(args);
                BuyRequested?.Invoke(Owner);
                BuyClick?.Invoke(Owner, oid, priceType);
            }
            return true;
        }
        if (string.Equals(name, "onClickMinMax", StringComparison.OrdinalIgnoreCase))
        {
            bool minimized = args != null && args.Length > 0 && args[0] is bool b ? b : true;
            Owner?.SetMinimized(minimized);
            if (Owner != null) MinimizeToggled?.Invoke(Owner, minimized);
            return true;
        }
        return false;
    }

    (MeratKey Oid, int? PriceType) ParseClickOutData(object[] args)
    {
        if (args == null || args.Length == 0 || Rt.IsNullish(args[0])) return (default, null);
        object arg = args[0];
        if (arg is string s) return (MeratMarketRows.ParseKey(s), null);
        if (Host == null) return (default, null);
        MeratKey oid = default;
        var rawOid = Host.Get(arg, "productOID");
        if (!Rt.IsNullish(rawOid)) oid = MeratMarketRows.ParseKey(Rt.ToString(rawOid) ?? "");
        else
        {
            var data = Host.Get(arg, "data");
            if (!Rt.IsNullish(data))
            {
                var inner = Host.Get(data, "productOID");
                if (!Rt.IsNullish(inner)) oid = MeratMarketRows.ParseKey(Rt.ToString(inner) ?? "");
            }
        }
        // ASClickOutData (uimeratmarketcommon.cpp:740-745, 1454-1469; uiadpushlimiteddialog.cpp:424, 433-434):
        // the buy button's priceType lives under arg.buyBtnData.priceType (fallback to flat arg.priceType).
        int? priceType = null;
        var buyBtn = Host.Get(arg, "buyBtnData");
        object pt = !Rt.IsNullish(buyBtn) ? Host.Get(buyBtn, "priceType") : null;
        if (Rt.IsNullish(pt)) pt = Host.Get(arg, "priceType");
        if (!Rt.IsNullish(pt))
        {
            int v = (int)Rt.ToNumber(pt);
            if (v is 1 or 2) priceType = v;
        }
        return (oid, priceType);
    }

    /// <summary>UIAdPushLimitedDialog::vfunc_26 / vfunc_67 (@0x140e02590, :156-165): drops banner hook and state.</summary>
    public override void Close()
    {
        loaded = false;
        UnsubscribeBanner();
        BannerEmpty = false;
        BannerImagePath = "";
        Owner = null;
        if (Host != null) base.Close();
    }

    void OnBannerDownloadReady(int kind, string url, string path)
    {
        if (kind != BannerUgcKind || !string.Equals(url, pendingBannerUrl, StringComparison.Ordinal)) return;
        UnsubscribeBanner();
        OnBannerImageReady(path);
    }

    void UnsubscribeBanner()
    {
        if (boundImages == null) return;
        boundImages.Ready -= OnBannerDownloadReady;
        boundImages = null;
    }
}
