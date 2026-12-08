using System.Globalization;

namespace Ms2.Ui.Hud;

/// <summary>
/// PC state 0x3b StateBanner and its payload StateBannerData (client/ms2/statebannerdata.cpp, 0x140b7edf0-0x140b7f690):
/// carries the banner id (1 = rock paper scissors, 2 = couple dance; uibanner.cpp:196, 200) and sub state
/// (0x97 = show banner, 0x98 = hide banner; StateBanner::vfunc_2 @0x140b7eff0), mirrors the banner id into the state-sync
/// animation string (StateBannerData::vfunc_1 @0x140b7ee80: m_str70 = FUN_1405a7e80(m_nBanner)), and exposes the
/// microgame eligibility check (FUN_140b73bc0 @0x140b73bc0, mentoringmanager.cpp:538-556).
/// </summary>
public sealed class BannerState
{
    /// <summary>StateBanner::vfunc_1 (@0x140b7f690): actor state id 0x3b.</summary>
    public const int StateId = 0x3b;
    /// <summary>StateBanner::vfunc_2 (@0x140b7eff0): 0x97 shows the banner id, 0x98 clears it to 0.</summary>
    public const int SubShow = 0x97, SubHide = 0x98;
    /// <summary>UIBanner::BannerType (uibanner.cpp:196, 200): 1 = RPS, 2 = Couple Dance.</summary>
    public const int BannerRps = 1, BannerCoupleDance = 2;

    public bool Active { get; private set; }
    /// <summary>StateBanner::GetBannerId (@0x140b7f3b0): m_spBannerData->m_nBanner, 0 when inactive.</summary>
    public int BannerId { get; private set; }
    /// <summary>State::m_n10 (0x97 show, 0x98 hide, 0 inactive).</summary>
    public int Sub { get; private set; }
    /// <summary>Cached FUN_1405a7e80(m_nBanner) written to StateSync m_str70 (StateBannerData::vfunc_1 @0x140b7ee80), zero allocation per frame.</summary>
    public string SyncAnimation { get; private set; } = "";
    /// <summary>Last banner id passed to PCBase::FUN_1416700b0 (@0x1416700b0): BannerId while shown, 0 when hidden or exited.</summary>
    public int ShownBanner { get; private set; }

    /// <summary>
    /// vfunc_59(0x3b, new StateBannerData(bannerId), sub, 0): ChangeState runs vfunc_2(sub) then vfunc_4(data)
    /// (statemanager.cpp:304-314, statebannerdata.cpp:91-120). A non-positive banner id stands in for a null payload
    /// (StateBanner::vfunc_4 @0x140b7f080 leaves immediately to StateIdle), returning false.
    /// </summary>
    public bool Enter(int bannerId, int sub = SubShow)
    {
        if (bannerId <= 0)
        {
            Exit();
            return false;
        }
        Active = true;
        BannerId = bannerId;
        Sub = sub;
        SyncAnimation = FormatBannerId(bannerId);
        // StateBanner::vfunc_4 (@0x140b7f080) pushes m_spBannerData->m_nBanner after vfunc_2 unless sub explicitly hid it.
        ShownBanner = sub == SubHide ? 0 : bannerId;
        return true;
    }

    /// <summary>StateBanner::vfunc_2 (@0x140b7eff0, statebannerdata.cpp:91-108): changes m_n10 and updates PCBase::FUN_1416700b0.</summary>
    public bool SetSub(int sub)
    {
        if (!Active || Sub == sub) return false;
        Sub = sub;
        if (sub == SubShow) ShownBanner = BannerId;
        else if (sub == SubHide) ShownBanner = 0;
        return true;
    }

    /// <summary>StateBanner::vfunc_5 (@0x140b7f150, statebannerdata.cpp:124-132): clears m_n10 and takes down the banner (0).</summary>
    public void Exit()
    {
        Active = false;
        BannerId = 0;
        Sub = 0;
        SyncAnimation = "";
        ShownBanner = 0;
    }

    /// <summary>Whether the queued sync record's sub or banner animation text differs from the current banner state.</summary>
    public bool RecordDiffers(int recordSub, string recordAnim) =>
        Active && (recordSub != Sub || !string.Equals(recordAnim ?? "", SyncAnimation, StringComparison.Ordinal));

    /// <summary>
    /// FUN_140b73bc0 (@0x140b73bc0, mentoringmanager.cpp:538-556, called via FUN_140b7f400 in statebannerdata.cpp:188
    /// and FUN_140b887b0 in statemicrogame.cpp:665): a player may open or challenge a banner only outside the beauty shop
    /// sub-scene (0x620001f), outside cube mode, unmounted, and in StateIdle (1), StateWalk (2), or StateLand (4).
    /// </summary>
    public static bool CanJoinMicroGame(int curStateId, bool inCubeMode, bool riding, bool inBeautyShop) =>
        !inBeautyShop && !inCubeMode && !riding && curStateId is 1 or 2 or 4;

    /// <summary>FUN_1405a7e80(nBanner): integer banner id formatted as decimal ASCII text for m_str70.</summary>
    public static string FormatBannerId(int bannerId) => bannerId switch
    {
        BannerRps => "1",
        BannerCoupleDance => "2",
        _ => bannerId.ToString(CultureInfo.InvariantCulture),
    };
}
