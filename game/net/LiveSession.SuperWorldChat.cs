using System;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2Godot.Net;

/// <summary>
/// SuperWorldChat (in 0x112, out 0xA7): the player's selected super chat item. CNetworkService::FUN_14153f8c0 (@0x14153f8c0,
/// networkservice.cpp:1204) finds the player (FindPCById; none returns), sets PC::FUN_141663a00 (m_n11f0), then runs
/// UIMessengerBrowser::FUN_141a23a70 (every chat window's SelectDefaultSubject). Only the own player's value is ever read by the client
/// (MyPC FUN_1416639e0 in the chat window and the pick dialog), so another player's value is read, not kept.
/// </summary>
public partial class LiveSession
{
    /// <summary>A known player's super chat item changed: the chat windows select their default target again (FUN_141a23a70).</summary>
    public event Action SuperChatChanged;

    /// <summary>MyPC FUN_1416639e0: the own player's selected super chat item id (0 for none).</summary>
    public int OwnSuperChatId => Me.User?.SuperChatId ?? 0;

    void OnSuperWorldChat(RawPacket p)
    {
        var m = SuperWorldChatMessage.Read(p.Reader());
        bool own = m.ObjectId == selfObject && Me.User != null;
        if (!own && !PcInField(m.ObjectId)) return;      // FindPCById: none, nothing
        if (m.ItemAfter is int item)
        {
            if (own) Me.User.SuperChatId = item;
            else ReadNotApplied("SuperWorldChatOther", m is SuperWorldChatMessage.Select ? 0 : 1);
        }
        if (LiveCheck) Godot.GD.Print($"live: SuperWorldChat object {m.ObjectId} item {m.ItemAfter?.ToString() ?? "-"} (own {own})");
        SuperChatChanged?.Invoke();
    }

    /// <summary>SendOp::SuperWorldChat from the pick dialog's OK and close.</summary>
    public void SendSuperWorldChat(SuperWorldChatRequest request)
    {
        Godot.GD.Print($"live: sent SuperWorldChat {(request.Deselect ? "deselect" : "select " + request.ItemId)}");
        SuperChatRequestsSent++;
        Send(request);
    }

    /// <summary>The super chat requests sent this session, for the live check (the item use goes out on this packet, not the item use).</summary>
    public int SuperChatRequestsSent { get; private set; }
}
