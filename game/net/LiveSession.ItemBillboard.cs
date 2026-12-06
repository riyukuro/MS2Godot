using System;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2Godot.Net;

/// <summary>
/// PlayerHost (in 0x105; GMS2 0x107). Modes 0 to 5 are the red envelope chat notices of CSceneStateGame::FUN_14173b5a0
/// (scenestategame.cpp:5086, LiveSession.HomeNotices.cs). Modes 6 and 7 go to UIItemBillBoardDialog's handler
/// (OnBillboardPacket @0x140c32020), which its ctor registers for the life of the object; the PlayerHost branch of Handle
/// sends those two modes here.
/// </summary>
public partial class LiveSession
{
    /// <summary>A billboard packet (mode 6 the card of an installed billboard, mode 7 the install result) for the item billboard dialog.</summary>
    public event Action<ItemBillboardMessage> ItemBillboardReceived;

    void OnPlayerHost(RawPacket p)
    {
        var m = ItemBillboardMessage.Read(p.Reader());
        if (m is ItemBillboardMessage.Other o) { ReadNotApplied("PlayerHost", o.Mode); return; }
        if (ItemBillboardReceived == null) { ReadNotApplied("ItemBillboard", 0); return; }
        ItemBillboardReceived.Invoke(m);
    }

    /// <summary>
    /// UgcItemTitle (CSceneStateGame::OnUgcItemTitle @0x14173b220, scenestategame.cpp:8524): the bag item of the uid (FindItemByUid) with a UGC
    /// look takes the packet's value (CUgcItemLook::m_n60, the look's state) and title (m_str28, the item name); an unknown uid or an item
    /// without a look is skipped.
    /// </summary>
    void OnUgcItemTitle(RawPacket p)
    {
        var m = UgcItemTitleMessage.Read(p.Reader());
        var look = Items.Get(m.ItemUid)?.Ugc;
        if (look == null) return;
        look.State = (byte)m.Value;
        look.ItemName = m.Title;
    }

    /// <summary>SendOp::ItemBillboard and RequestItemUse of the billboard dialog through FUN_140710590.</summary>
    public void SendItemBillboard(IOutPacket packet) { Godot.GD.Print($"live: sent {packet.GetType().Name}"); Send(packet); }
}
