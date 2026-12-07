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

    /// <summary>Session-lived PC bang play bonus &amp; gift state (UIPcBangDialog 0x4ecf, uipcbangdialog.cpp).</summary>
    public readonly Ms2.Ui.PcBangState PcBang = new();

    /// <summary>Session-lived cash shop state (CCashMarketMan, cashinventorybag.cpp).</summary>
    public readonly Ms2.Ui.CashMarketState CashMarket = new();

    /// <summary>Sends an outbound Cash request (SendOp 0x6A KMS / 0x6B GMS2).</summary>
    public void SendCash(IOutPacket packet) { if (packet != null) Send(packet); }

    /// <summary>CCashMarketMan::OnCash (@0x140b06020, cashinventorybag.cpp:304, networkservice.cpp:694).</summary>
    void OnCash(CashPacket m)
    {
        CashMarket.Apply(m);
        if (LogPackets) GD.Print($"live: Cash mode={m.Mode} kind={m.Kind} code={m.ResultCode} cash={CashMarket.Balance} enabled={CashMarket.Enabled}");
    }
    bool? pcBangFeature;
    bool PcBangFeature()
    {
        if (pcBangFeature is { } on) return on;
        try { on = Ms2.Ui.LobbyFeatures.IsEnabledByName(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir), Ms2.Ui.FeatureTable.Names[Ms2.Ui.PcBangState.FeatureId - 1]); }
        catch (Exception e) { GD.Print($"live: feature table unavailable ({e.Message})"); on = false; }
        pcBangFeature = on;
        return on;
    }

    /// <summary>Sends an outbound PcBangBonus request (SendOp 0x67 KMS / 0x68 GMS2).</summary>
    public void SendPcBangBonus(IOutPacket packet) { if (packet != null) Send(packet); }

    /// <summary>UIPcBangDialog::OnPacket (@0x141323f40, uipcbangdialog.cpp:269).</summary>
    void OnPcBangBonus(PcBangBonus m)
    {
        PcBang.Apply(m, PcBangFeature(), (uint)Math.Max(0, ServerTick));
        if (LogPackets) GD.Print($"live: PcBangBonus mode={m.Mode} kind={m.Kind} grade={PcBang.PcBangGrade} bonuses={PcBang.PlayBonuses.Count} gifts={PcBang.Gifts.Count}");
    }

    /// <summary>Raised when CGuideActionSmartRecommend requests opening UISmartRecommendNotifyDialog (0x4e9e).</summary>
    public event Action<int> SmartRecommendRequested;
    /// <summary>Raised when RecvOp::SmartRecommendBilling (0xA0 KMS / 0xA2 GMS2) arrives.</summary>
    public event Action<SmartRecommendBillingReply> SmartRecommendBillingReceived;

    internal void OnSmartRecommendRequested(int code) => SmartRecommendRequested?.Invoke(code);

    /// <summary>Sends outbound SmartRecommendBillingRequest (SendOp 0x64 KMS / 0x65 GMS2).</summary>
    public void SendSmartRecommendBilling(IOutPacket packet) { if (packet != null) Send(packet); }

    void OnSmartRecommendBilling(SmartRecommendBillingReply m)
    {
        SmartRecommendBillingReceived?.Invoke(m);
        if (LogPackets) GD.Print($"live: SmartRecommendBilling accepted={m.Accepted}");
    }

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
