using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// The part of WeddingManager the item requirements read: m_proxy.m_nState, the wedding progress state (WeddingProxy +0x20,
/// weddingproxy.cpp:230) the Wedding packet's proxy modes set. IsInProgress (@0x141b89990, weddingmanager.cpp:1174) is true for the
/// states 2, 3 and 4; MyPC::vfunc_146 (@0x141523b70, mypc.cpp:1409) and the item checks (inventory.cpp:1599, astooltip.cpp:4391) ask it.
/// The state is the manager's, not the field user's wedding state (FieldAddUser): the latter only tells the other players' clients.
/// The whole proxy is kept for the wedding dialog (<see cref="WeddingDialogController"/>): the partners, the marriage time, the affinity.
/// The wedding hall tickets (m_ticket, the invitation tickets map, the already invited pairs) and the packet modes that fill them are here too;
/// the dialogs that show them are the Wedding*DialogController classes. STILL-OPEN: the propose / divorce / step modes (3, 8, 0x1E, 0x1F, 0x27).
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

    /// <summary>The wedding hall ticket of the own wedding (m_ticket): set by modes 1 (OnTicketList), 0xF and 0x16, reset by 0x13.</summary>
    public WeddingHallTicket OwnTicket { get; private set; } = Empty;

    /// <summary>The ticket the client holds before any packet (WeddingHallTicket's constructor: zeroes and empty names).</summary>
    public static readonly WeddingHallTicket Empty = new(0, 0, 0, 0, false, 0, 0, "", "", default, 0);

    /// <summary>GetTicket (weddingmanager.cpp:408 area): the ticket, or the empty one once its time has passed.</summary>
    public WeddingHallTicket GetTicket(long now) => OwnTicket.Time != 0 && OwnTicket.Time < now ? Empty : OwnTicket;

    /// <summary>The invited pairs (m_invited, account id and character id) of the own wedding's list (mode 1).</summary>
    readonly HashSet<(long, long)> invited = new();
    public int GetInvitedCount() => invited.Count;

    /// <summary>The invitation tickets by wedding sn (m_tickets): mode 0x18 adds, 0x19 removes, 0x17 clears.</summary>
    public SortedDictionary<ulong, WeddingHallTicket> Tickets { get; } = new();
    /// <summary>m_bTicketsDirty: set by mode 0x18, taken by <see cref="TakeTicketsDirty"/> (RefreshTicketsIfDirty).</summary>
    public bool TicketsDirty { get; private set; }
    public bool TakeTicketsDirty() { bool d = TicketsDirty; TicketsDirty = false; return d; }

    /// <summary>The field id (WorldService::GetFieldId) and FUN_14092f660 (the server announced no channel, DAT_1439f4a7c == 0) that mode 0x18 reads.</summary>
    public Func<int> FieldId = () => 0;
    /// <summary>IsWeddingEnabled (weddingproxy.cpp:474): feature 0x104.</summary>
    public Func<bool> IsEnabled = () => true;
    /// <summary>The local player's GM grade (CollectTickets lets 50 and above see every ticket).</summary>
    public Func<int> GmGrade = () => 0;

    /// <summary>WeddingManager::CollectTickets (@0x141b896f0): the tickets an ordinary player sees are those within half an hour of now, a GM sees all.</summary>
    public SortedDictionary<ulong, WeddingHallTicket> CollectTickets(long now)
    {
        var o = new SortedDictionary<ulong, WeddingHallTicket>();
        bool gm = GmGrade() >= 50;
        foreach (var (id, t) in Tickets)
        {
            if (!gm && Math.Abs((int)(now - t.Time)) > 1800) continue;
            o[id] = t;
        }
        return o;
    }

    public Func<bool> NoServerChannel = () => false;
    public const int WeddingTownField = 62000000;

    /// <summary>GetWeddingInvitationMaxCount (weddingproxy.cpp:724): WeddingInvitationMaxCount, 70 by default.</summary>
    public Func<int> InvitationMaxCount = () => 70;

    /// <summary>
    /// CanInvite (weddingmanager.cpp:430 area): <paramref name="count"/> more guests on top of the invited ones above the maximum is 0x33,
    /// the pair already invited 0x28, else 0.
    /// </summary>
    public int CanInvite(long first, long second, int count)
    {
        if (count + invited.Count > InvitationMaxCount()) return 0x33;
        return invited.Contains((first, second)) ? 0x28 : 0;
    }

    /// <summary>m_strTarget: the name the last propose or a notice names.</summary>
    public string Target { get; set; } = "";

    /// <summary>
    /// The packet modes this class applied, raised after the state is set: 1 ticket list, 2 result (&gt;= 0x12 and 0xF-0x11 only), 0x17 clear,
    /// 0x18 invitation ticket, 0x19 invitation removed, 0x1B guest found, 0x1D invitation ok, 0x13 reserve cancel ok, 0xF / 0x16 reserve ok,
    /// 0xD / 0x14 the partner's reservation requests, 0x10 / 0x11 the cancel requests. The scene shows the boxes and notices from it.
    /// </summary>
    public event Action<WeddingPacket> Applied;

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
        if (packet == null) return false;
        switch (packet.Mode)
        {
            case 0x23:
                OwnProfileChanged?.Invoke();
                return true;
            case 0 or 6:
                if (packet.Proxy == null) return false;
                ProxyState = packet.Proxy.State;
                Proxy = packet.Proxy;
                return true;
            case 1:         // OnTicketList (weddingmanager.cpp:236)
                OwnTicket = packet.Ticket;
                invited.Clear();
                foreach (var pair in packet.Invited) invited.Add((pair.Key, pair.Value));
                break;
            case 0x17:      // OnInvitationClear
                Tickets.Clear();
                break;
            case 0x18:      // OnInvitationTicket: skipped outside the wedding town when the server announced no channel
                if (FieldId() != WeddingTownField && NoServerChannel()) return true;
                Tickets[(ulong)packet.Id] = packet.Ticket;
                TicketsDirty = true;
                break;
            case 0x19:      // OnInvitationRemove
                Tickets.Remove((ulong)packet.Id);
                break;
            case 0xF or 0x16:   // OnReserveOk, OnMode16: m_ticket = the ticket
                OwnTicket = packet.Ticket;
                break;
            case 0x13:      // OnReserveCancelOk: m_ticket.Reset()
                OwnTicket = Empty;
                break;
            case 0x2:
                if (packet.Result < 0x12 && packet.Result is not (0xF or 0x10 or 0x11)) return false;
                break;
            case 0x1B or 0x1D or 0xD or 0x14 or 0x10 or 0x11:
                break;
            default:
                return false;
        }
        Applied?.Invoke(packet);
        return true;
    }

    /// <summary>
    /// WeddingManager::ShowError's string key (weddingmanager.cpp:513): the notice for a result code, and whether it names the target
    /// (m_strTarget) or the propose item. Null for an unlisted code (the caller shows s_wedding_result_err_system with the code).
    /// </summary>
    public static string ErrorKey(int code) => code switch
    {
        0x13 => "s_wedding_result_err_wedding_block_age_to",
        0x14 => "s_wedding_result_err_wedding_block_age_from",
        0x15 => "s_wedding_result_err_wedding_block_gender",
        0x16 => "s_wedding_result_err_not_buddy",
        0x17 => "s_wedding_result_err_propose_state_to",
        0x18 => "s_wedding_result_err_marriage_state_to",
        0x19 => "s_wedding_result_err_coolingoff_state_to",
        0x1a => "s_wedding_result_err_prpose_cooltime_state_to",
        0x1b => "s_wedding_result_err_propose_state_from",
        0x1c => "s_wedding_result_err_mareriage_state_from",
        0x1d => "s_wedding_result_err_coolingoff_state_from",
        0x1e => "s_wedding_result_err_propose_cooltime_state_from",
        0x1f => "s_wedding_result_err_not_find_propose_item",
        0x20 => "s_wedding_result_err_propose_distance",
        0x22 => "s_wedding_result_err_same_field",
        0x21 => "s_wedding_result_err_already_propose_request",
        0x23 => "s_wedding_result_err_only_promise_user",
        0x24 => "s_wedding_result_err_invalid_wedding_hall",
        0x25 => "s_wedding_result_err_lack_merat",
        0x26 => "s_wedding_result_err_maintenance_time",
        0x38 => "s_wedding_visit_failed_common",
        0x39 => "s_wedding_visit_failed_disablemap",
        0x3a => "s_wedding_visit_failed_dead",
        0x3b => "s_wedding_visit_failed_same_place",
        0x3c => "s_wedding_visit_failed_solo_instance",
        0x3d => "s_wedding_visit_failed_invalid_time",
        0x27 => "s_wedding_result_not_find_weddinghall",
        0x28 => "s_wedding_result_already_send_invitation",
        0x29 => "s_wedding_result_late_promise_time",
        0x2a => "s_wedding_result_late_wedding_reserve_modify",
        0x2b => "s_wedding_result_already_reservation",
        0x2c => "s_wedding_result_already_same_reservation",
        0x2d => "s_wedding_result_invaild_state_divorce",
        0x2e => "s_wedding_result_lack_marriage_date",
        0x2f => "s_wedding_result_lack_meso_divorce",
        0x30 => "s_wedding_result_late_divorce_agree",
        0x31 => "s_wedding_result_invalid_divorce_agree_user",
        0x32 => "s_wedding_result_only_marriage_user",
        0x33 => "s_wedding_result_wedding_invitation_count",
        0x34 => "s_wedding_result_lack_meso_invitation",
        0x35 => "s_wedding_result_early_remind_wedding",
        0x36 => "s_wedding_result_early_wedding_reserve",
        0x37 => "s_wedding_result_divorcecancel",
        0x3e => "s_wedding_result_only_booking_character",
        0x3f => "s_wedding_result_already_weddinghall_reserve",
        0x40 => "s_wedding_result_lack_coupon",
        _ => null,
    };
}
