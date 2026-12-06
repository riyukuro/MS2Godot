using Ms2.Net.Packets;

namespace Ms2.Ui.Shop;

/// <summary>
/// CAdBannerManagerCli (client/ms2/adbannermanagercli.cpp): the ad banners of the last BannerList (OnBannerList @0x14096b3a0 ->
/// ReadBanners @0x14016e060: the list replaced). The merat market reads the running ones of its type at its load
/// (<see cref="Running"/>). STILL-OPEN: the other consumers (the cash shop's type 1, the title banners) are not ported.
/// </summary>
public sealed class AdBannerStore
{
    /// <summary>EAdBannerType 2 (CAdBannerManager ctor @0x14016dd50, adbannerdata.cpp:127: "merat").</summary>
    public const int Merat = 2;

    IReadOnlyList<AdBannerData> banners = Array.Empty<AdBannerData>();

    public IReadOnlyList<AdBannerData> All => banners;

    /// <summary>ReadBanners: the list cleared (FUN_14016df70), then every read banner.</summary>
    public void Apply(BannerList list) => banners = list?.Banners ?? Array.Empty<AdBannerData>();

    /// <summary>The type names of the CAdBannerManager ctor (adbannerdata.cpp:119-145).</summary>
    public static string TypeName(int type) => type switch
    {
        1 => "cash", 2 => "merat", 3 => "pcbang", 4 => "playgift", 5 => "title", _ => "",
    };

    /// <summary>FUN_14096b540 (@0x14096b540, adbannermanagercli.cpp:49): CollectActiveBanners of the language's slot, then of
    /// slot -1.</summary>
    public List<AdBannerData> Running(int type, int language, long now)
    {
        var list = new List<AdBannerData>();
        Collect(type, language, now, list);
        Collect(type, -1, now, list);
        return list;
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
