using Ms2.Net.Packets;

namespace Ms2.Ui.Shop;

/// <summary>
/// CAdBannerManagerCli (client/ms2/adbannermanagercli.cpp): the ad banners of the last BannerList (OnBannerList @0x14096b3a0 ->
/// ReadBanners @0x14016e060: the list replaced). Consumers query <see cref="Running"/> (FUN_14096b540),
/// <see cref="FirstActive"/> (FUN_14096b3e0, used by CBannerUrlGetter and UIBannerAdvertisingDialog), or
/// <see cref="FindByName"/> (FindBannerByName, used by UIAdPushLimitedDialog).
/// </summary>
public sealed class AdBannerStore
{
    /// <summary>EAdBannerType values (CAdBannerManager ctor @0x14016dd50, adbannerdata.cpp:119-145).</summary>
    public const int Cash = 1, Merat = 2, PcBang = 3, PlayGift = 4, Title = 5;

    IReadOnlyList<AdBannerData> banners = Array.Empty<AdBannerData>();

    public IReadOnlyList<AdBannerData> All => banners;

    /// <summary>ReadBanners: the list cleared (FUN_14016df70), then every read banner.</summary>
    public void Apply(BannerList list) => banners = list?.Banners ?? Array.Empty<AdBannerData>();

    /// <summary>Clears all stored banners on logout (FUN_14016df70).</summary>
    public void Clear() => banners = Array.Empty<AdBannerData>();

    /// <summary>The type names of the CAdBannerManager ctor (adbannerdata.cpp:119-145).</summary>
    public static string TypeName(int type) => type switch
    {
        1 => "cash", 2 => "merat", 3 => "pcbang", 4 => "playgift", 5 => "title", _ => "",
    };

    /// <summary>FUN_14096b3e0 (@0x14096b3e0, adbannermanagercli.cpp:37-46): first active banner of the language's slot,
    /// else first active of slot -1, else null.</summary>
    public AdBannerData FirstActive(int type, int language, long now)
    {
        var own = new List<AdBannerData>();
        Collect(type, language, now, own);
        if (own.Count > 0) return own[0];
        var any = new List<AdBannerData>();
        Collect(type, -1, now, any);
        return any.Count > 0 ? any[0] : null;
    }

    /// <summary>FUN_14096b540 (@0x14096b540, adbannermanagercli.cpp:49): CollectActiveBanners of the language's slot, then of
    /// slot -1.</summary>
    public List<AdBannerData> Running(int type, int language, long now)
    {
        var list = new List<AdBannerData>();
        Collect(type, language, now, list);
        Collect(type, -1, now, list);
        return list;
    }

    /// <summary>FindBannerByName (@0x14096b5b0, adbannermanagercli.cpp:59-76): first active banner of <paramref name="type"/>
    /// whose TypeName matches <paramref name="bannerTypeName"/> in <paramref name="language"/> slot, else slot -1.</summary>
    public AdBannerData FindByName(int type, string bannerTypeName, int language, long now)
    {
        if (string.IsNullOrEmpty(bannerTypeName)) return null;
        var own = new List<AdBannerData>();
        Collect(type, language, now, own);
        foreach (var b in own)
            if (string.Equals(b.TypeName, bannerTypeName, StringComparison.Ordinal)) return b;
        var any = new List<AdBannerData>();
        Collect(type, -1, now, any);
        foreach (var b in any)
            if (string.Equals(b.TypeName, bannerTypeName, StringComparison.Ordinal)) return b;
        return null;
    }

    /// <summary>CollectActiveBanners (@0x14096b810, adbannermanagercli.cpp:79): the banners whose name is the type's name (no
    /// case), begun (begin &lt;= now) and not ended (end &gt; now), of the slot.</summary>
    void Collect(int type, int slot, long now, List<AdBannerData> list)
    {
        string name = TypeName(type);
        foreach (var b in banners)
            if (b != null && string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase) && b.Begin <= now && b.End > now && b.Slot == slot)
                list.Add(b);
    }
}
