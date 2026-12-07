using Godot;
using Ms2.Net.Packets;

namespace Ms2Godot.Net;

/// <summary>
/// Receive and send handlers for PC bang, premium club, cash shop and smart recommend billing packets.
/// </summary>
public partial class LiveSession
{
    /// <summary>Raised when NotifyPcBang fires (OnSetPcbang scenestategame.cpp:7969, UIPcBangDialog::OnPacketInfo/Played).</summary>
    public event Action PcBangChanged;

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
