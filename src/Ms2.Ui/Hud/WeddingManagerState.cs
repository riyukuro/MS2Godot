using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// The part of WeddingManager the item requirements read: m_proxy.m_nState, the wedding progress state (WeddingProxy +0x20,
/// weddingproxy.cpp:230) the Wedding packet's proxy modes set. IsInProgress (@0x141b89990, weddingmanager.cpp:1174) is true for the
/// states 2, 3 and 4; MyPC::vfunc_146 (@0x141523b70, mypc.cpp:1409) and the item checks (inventory.cpp:1599, astooltip.cpp:4391) ask it.
/// The state is the manager's, not the field user's wedding state (FieldAddUser): the latter only tells the other players' clients.
/// The whole proxy is kept for the wedding dialog (<see cref="WeddingDialogController"/>): the partners, the marriage time, the affinity.
/// STILL-OPEN: the rest of the manager (tickets, invitations, hall list, the other dialogs) is not ported.
/// </summary>
public sealed class WeddingManagerState
{
    /// <summary>The Wedding packet is read only with this feature enabled (WeddingManager::OnPacket, weddingmanager.cpp:198).</summary>
    public const int Feature = 0x104;

    /// <summary>m_proxy.m_nState; 0 from WeddingProxy's constructor (weddingproxy.cpp:186).</summary>
    public int ProxyState { get; private set; }

    /// <summary>m_proxy as the last proxy mode read it; null before one.</summary>
    public WeddingProxyState Proxy { get; private set; }

    /// <summary>WeddingProxy::GetSelf (@0x1408ff3b0): despite the name the other partner of the character (the bride for the groom).</summary>
    public static WeddingPartner Self(WeddingProxyState p, long characterId) =>
        p == null ? default : p.Groom.CharacterId == characterId ? p.Bride : p.Groom;

    /// <summary>WeddingProxy::IsGroom (@0x1408ff4c0) / IsBride (@0x1408ff470, everyone not the groom).</summary>
    public static bool IsGroom(WeddingProxyState p, long characterId) => p != null && p.Groom.CharacterId == characterId;

    /// <summary>WeddingProxy::IsPartner (@0x140900bd0): the side that asked for the divorce (state 3 the groom, 4 the bride).</summary>
    public static bool IsPartner(WeddingProxyState p, long characterId) => p?.State switch
    {
        3 => IsGroom(p, characterId),
        4 => !IsGroom(p, characterId),
        _ => false,
    };

    /// <summary>WeddingProxy::GetDivorceTime (weddingproxy.cpp:658): in the states 3 and 4 the request time N28 plus the cooling off
    /// days (CMsTime AddDays); else 0.</summary>
    public static long DivorceTime(WeddingProxyState p, int coolingOffDays) =>
        p?.State is 3 or 4 ? p.N28 + coolingOffDays * 86400L : 0;

    /// <summary>WeddingProxy::GetExp (weddingproxy.cpp:705): in the states 2-4 the married life exp a day (GetRewardExp(1, 0)) times the
    /// local days since the marriage time N30, plus the stored exp (the proxy's meso slot), never below 0; else 0.</summary>
    public static long Exp(WeddingProxyState p, WeddingTable table, long now)
    {
        if (p?.State is not (2 or 3 or 4)) return 0;
        long exp = (table?.RewardExp(WeddingTable.MarriedLife, 0, now) ?? 0) * WeddingTable.DayNumberDifference(p.N30, now);
        long total = exp + p.Meso;
        return total < 0 ? 0 : total;
    }

    /// <summary>WeddingManager::IsInProgress (@0x141b89990).</summary>
    public bool IsInProgress => InProgress(ProxyState);

    public static bool InProgress(int proxyState) => proxyState is 2 or 3 or 4;

    /// <summary>Mode 0x23 (OnMode23 @0x141b85850, no body): the married couple's window shows the own profile picture again
    /// (UIWeddingDialog::SetOwnProfile).</summary>
    public event Action OwnProfileChanged;

    /// <summary>
    /// WeddingManager::OnPacket's proxy modes: 0 OnProxy (@0x141b83a20) and 6 OnProposeAccepted (:249) both run m_proxy.Read; 0x23 is
    /// above. The other modes do not touch the state here. Returns true when the state was set.
    /// </summary>
    public bool OnPacket(WeddingPacket packet)
    {
        if (packet?.Mode == 0x23)
        {
            OwnProfileChanged?.Invoke();
            return true;
        }
        if (packet?.Proxy == null || packet.Mode is not (0 or 6)) return false;
        ProxyState = packet.Proxy.State;
        Proxy = packet.Proxy;
        return true;
    }
}
