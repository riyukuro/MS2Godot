using Ms2.Net.Packets;

namespace Ms2.Ui.Shop;

/// <summary>The local player and the clock the market's product checks read.</summary>
public sealed class MeratBuyer
{
    /// <summary>WorldService::GetLocalPlayer() is set.</summary>
    public Func<bool> HasPlayer = () => true;
    /// <summary>The local player's level (PCBase vfunc_78).</summary>
    public Func<int> Level = () => 0;
    /// <summary>CFeatureManager::GetLevelCap.</summary>
    public Func<int> LevelCap = () => 99;
    /// <summary>PC::GetJobGroupId (1 the beginner, 10 the knight ... 110).</summary>
    public Func<int> JobGroup = () => 1;
    /// <summary>GetServerTime, unix seconds.</summary>
    public Func<long> ServerTime = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    /// <summary>CAchieveManager::IsBeforeStartGrade (achievemanager.cpp:447): the achievement's start grade is past the grade.</summary>
    public Func<int, int, bool> BeforeStartGrade = (_, _) => false;
}

/// <summary>The premium product checks of the meret market (meratmarketman.cpp, uimeratmarketcommon.cpp, meratmarketbasketinfo.cpp).</summary>
public static class MeratProductRules
{
    /// <summary>FUN_1402227e0: the job bit of a job group (200 every job).</summary>
    public static int JobBit(int job) => job switch
    {
        200 => 0xfff, 1 => 1, 10 => 2, 20 => 4, 30 => 8, 40 => 0x10, 50 => 0x20, 60 => 0x40, 70 => 0x80, 80 => 0x100, 90 => 0x200, 100 => 0x400, 110 => 0x800, _ => 0,
    };

    /// <summary>CMeratMarketMan::IsProductAvailable (@0x140d5b4c0, meratmarketman.cpp:2909): a premium product that is not hidden
    /// (m_b108); the buyer checks (level, job, achievement) when <paramref name="strict"/> or the product does not skip them (m_bf0);
    /// sold out or off sale only passes a loose check with a buy limit reset (FUN_14069ff50); in sale, its event period without the
    /// sale fails.</summary>
    public static bool IsAvailable(MeratProduct product, bool strict, MeratBuyer buyer)
    {
        if (product is not { Kind: 0, Premium: { } p }) return false;
        if (p.Flag108) return false;
        if ((strict || !p.FlagF0) && !BuyerAllowed(p, buyer)) return false;
        long now = buyer.ServerTime();
        if (IsSoldOut(p) || !IsSelling(p, now))
        {
            if (strict) return false;
            return p.BuyLimitReset != 0 && p.BuyLimitReset != 99;                                         // FUN_14069ff50
        }
        return !IsEventPeriod(p, now);
    }

    /// <summary>The buyer checks of a premium product: FUN_140ebfdd0 (the level), IsJobAllowed (CheckJobLimit 0xb5) and
    /// FUN_140ebfb90 (the achievement grade), as IsProductAvailable and UIMeratMarketDialog::FillBannerProducts (@0x1412fa370)
    /// run them.</summary>
    public static bool BuyerAllowed(MeratPremiumProduct p, MeratBuyer buyer)
    {
        if (buyer.HasPlayer() && !IsLevelAllowed(buyer.Level(), p, buyer.LevelCap())) return false;   // FUN_140ebfdd0
        if (!buyer.HasPlayer() || (p.JobFlags & JobBit(buyer.JobGroup())) == 0) return false;          // IsJobAllowed
        return p.AchievementId == 0 || buyer.BeforeStartGrade(p.AchievementId, p.AchievementRank);    // FUN_140ebfb90
    }

    /// <summary>IsBuyLimitReached (CMeratMarketPremiumProduct): a buy limit that the own buy count reached.</summary>
    public static bool IsBuyLimitReached(MeratPremiumProduct p) => HasLimit(p) && p.BuyLimit != 0 && p.BuyCount >= p.BuyLimitMax;

    /// <summary>IsLevelAllowed (@0x140ebfc70, uimeratmarketcommon.cpp:832): the limits read unsigned, 0 meaning 1 and the level cap.</summary>
    public static bool IsLevelAllowed(int level, MeratPremiumProduct p, int levelCap)
    {
        ushort lv = (ushort)level, min = (ushort)p.MinLevel, max = (ushort)p.MaxLevel;
        if (lv == 0 || (min == 0 && max == 0)) return true;
        if (min == 0) min = 1;
        if (max == 0) max = (ushort)levelCap;
        return lv >= min && lv <= max;
    }

    /// <summary>HasLimit (@0x1406a09c0, meratmarketbasketinfo.cpp:966).</summary>
    public static bool HasLimit(MeratPremiumProduct p) => p.Type switch
    {
        1 or 7 or 8 => p.BuyLimit != 0,
        3 or 6 => p.LimitCount != 0 || p.BuyLimit != 0,
        _ => false,
    };

    /// <summary>IsSoldOut (@0x1406a0cc0): IsBuyLimitReached, IsLimitSoldOut (type 3) or IsHomeSoldOut (type 6).</summary>
    public static bool IsSoldOut(MeratPremiumProduct p) => HasLimit(p) && (
        IsBuyLimitReached(p) ||
        (p.Type == 3 && p.LimitCount != 0 && p.SoldCount >= p.LimitCount) ||
        (p.Type == 6 && p.LimitCount != 0 && p.HomeSoldCount >= p.LimitCount));

    /// <summary>IsSelling (@0x1406a0da0): no dates, or the server time inside them.</summary>
    public static bool IsSelling(MeratPremiumProduct p, long now) =>
        (p.StartDate == 0 && p.EndDate == 0) || (now >= p.StartDate && now <= p.EndDate);

    /// <summary>IsEventPeriod (@0x1406a0ea0): inside the event dates while the product is not on sale.</summary>
    public static bool IsEventPeriod(MeratPremiumProduct p, long now) =>
        !(p.EventStart == 0 && p.EventEnd == 0) && now >= p.EventStart && now <= p.EventEnd && !IsSelling(p, now);
}
