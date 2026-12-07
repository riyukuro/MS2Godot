// Inbound 0xED SteamCashShop (GMS2 0xEF): CNetworkService::OnPacket (networkservice.cpp:703) -> IClientPlatform::vfunc_42.
// CClientPlatformBase::vfunc_42 (ms2clientplatformbase.cpp:338, @0x140c75cf0) is a no-op (KR/NA).
// CClientPlatformTencent::vfunc_42 (ms2clientplatformtencent.cpp:163, @0x140c7d0f0) parses modes 0, 1, 2, 4 and 5 (CN).
using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

public enum SteamCashShopKind
{
    Unknown,
    MeretUpdate,
    RedMeretUpdate,
    BothBalances,
    OpenCashShop,
    CloseDialog,
}

/// <summary>
/// Inbound 0xED / GMS2 0xEF (SteamCashShop, networkservice.cpp:703): dispatched to <c>IClientPlatform::vfunc_42</c>.
/// Wire layout from <c>CClientPlatformTencent::vfunc_42</c> (ms2clientplatformtencent.cpp:163): u8 mode, then
/// 0 = bool show, i64 meret, i64 delta; 1 = bool show, i64 redMeret, i64 delta;
/// 2 = bool showMeret, i64 meret, bool showRedMeret, i64 redMeret; 4 = empty (open cash shop); 5 = i32 dialog id.
/// </summary>
public sealed record SteamCashShop(
    SteamCashShopKind Kind,
    byte Mode,
    bool ShowMeret,
    long Meret,
    long MeretDelta,
    bool ShowRedMeret,
    long RedMeret,
    long RedMeretDelta,
    int CloseDialogId)
{
    public static SteamCashShop Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        switch (mode)
        {
            case 0:
            {
                bool show = r.ReadByte() == 1;
                long bal = r.ReadLong();
                long delta = r.ReadLong();
                r.ExpectEnd("SteamCashShop meret");
                return new SteamCashShop(SteamCashShopKind.MeretUpdate, mode, show, bal, delta, false, 0, 0, 0);
            }
            case 1:
            {
                bool show = r.ReadByte() == 1;
                long bal = r.ReadLong();
                long delta = r.ReadLong();
                r.ExpectEnd("SteamCashShop red meret");
                return new SteamCashShop(SteamCashShopKind.RedMeretUpdate, mode, false, 0, 0, show, bal, delta, 0);
            }
            case 2:
            {
                bool showM = r.ReadByte() == 1;
                long balM = r.ReadLong();
                bool showR = r.ReadByte() == 1;
                long balR = r.ReadLong();
                r.ExpectEnd("SteamCashShop both balances");
                return new SteamCashShop(SteamCashShopKind.BothBalances, mode, showM, balM, 0, showR, balR, 0, 0);
            }
            case 4:
            {
                r.ExpectEnd("SteamCashShop open");
                return new SteamCashShop(SteamCashShopKind.OpenCashShop, mode, false, 0, 0, false, 0, 0, 0);
            }
            case 5:
            {
                int dialogId = r.ReadInt();
                r.ExpectEnd("SteamCashShop close dialog");
                return new SteamCashShop(SteamCashShopKind.CloseDialog, mode, false, 0, 0, false, 0, 0, dialogId);
            }
            default:
                // CClientPlatformTencent::vfunc_42 default (ms2clientplatformtencent.cpp:230): asserts without reading further.
                return new SteamCashShop(SteamCashShopKind.Unknown, mode, false, 0, 0, false, 0, 0, 0);
        }
    }
}
