using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2Godot.Net;

/// <summary>
/// Receive and send handlers for PC bang, premium club, cash shop and smart recommend billing packets.
/// </summary>
public partial class LiveSession
{
    /// <summary>Session-lived VIP claimed benefits &amp; goods counts (UIVIPDialog / UIVIPGoodsShopDialog).</summary>
    public readonly Ms2.Ui.VipState Vip = new();

    /// <summary>Raised when NotifyPcBang fires (OnSetPcbang scenestategame.cpp:7969, UIPcBangDialog::OnPacketInfo/Played).</summary>
    public event Action PcBangChanged;

    /// <summary>Sends an outbound PremiumClub request (SendOp 0x8E KMS / 0x8F GMS2).</summary>
    public void SendPremiumClub(IOutPacket packet) { if (packet != null) Send(packet); }

    /// <summary>Routes PremiumClub non-zero modes (1-4) to <see cref="Vip"/>.</summary>
    bool HandlePremiumClubDialog(PremiumClub m)
    {
        switch (m.Kind)
        {
            case PremiumClubKind.ClaimedList:
                Vip.ApplyClaimedList(m.BenefitIds);
                return true;
            case PremiumClubKind.Claimed:
                if (m.BenefitIds.Count > 0) Vip.ApplyBenefitClaimed(m.BenefitIds[0]);
                return true;
            case PremiumClubKind.GoodsList:
                Vip.ApplyGoodsRemaining(m.Goods);
                return true;
            case PremiumClubKind.GoodsPurchased:
                Vip.ApplyGoodsPurchased(m.PurchasedGoodsId);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// CSceneStateGame::OnSetPcbang (@0x141733f50, scenestategame.cpp:7952): sets the field player's PC bang grade
    /// (<c>PC::FUN_141658ed0</c>); for the local player also refreshes the inventory buttons and posts NotifyPcBang.
    /// </summary>
    void OnSetPcBang(SetPcBang m)
    {
        if (m.ObjectId == selfObject)
        {
            if (Me.User != null) Me.User.PcBangGrade = m.Grade;
            InventoryButtonsDirty?.Invoke();
            PcBangChanged?.Invoke();
        }
        else
        {
            remote?.SetPcBangGrade(m.ObjectId, m.Grade);
        }
        if (LogPackets) GD.Print($"live: SetPcBang obj={m.ObjectId} grade={m.Grade}");
    }

    /// <summary>
    /// CNetworkService::OnPacket case RecvOp::SteamCashShop (networkservice.cpp:703) -> IClientPlatform::vfunc_42.
    /// On Nexon Korea / base platforms (CClientPlatformBase::vfunc_42, ms2clientplatformbase.cpp:338, @0x140c75cf0) this
    /// is a no-op; the packet is parsed cleanly so no unhandled-packet fault fires.
    /// </summary>
    void OnSteamCashShop(SteamCashShop m)
    {
        if (LogPackets) GD.Print($"live: SteamCashShop mode={m.Mode} kind={m.Kind} (base platform no-op)");
    }
}
