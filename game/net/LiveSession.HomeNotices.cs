using System;
using Godot;
using Ms2.Net.Packets;

namespace Ms2Godot.Net;

/// <summary>
/// HomeInvite (CSceneStateGame::OnHomeInvite @0x14173a990), PlayerHost (FUN_14173b5a0) and HomeAction
/// (OnHomeAction @0x141738b40): read here, applied by the HUD's <see cref="Ms2.Ui.Hud.HomeNotices"/>.
/// </summary>
public partial class LiveSession
{
    public event Action<HomeInvitePacket> HomeInviteReceived;
    public event Action<PlayerHostPacket> PlayerHostReceived;
    public event Action<HomeActionPacket> HomeActionReceived;
    /// <summary>After <see cref="HomeBlocks"/> took a HomeBlock packet: the open dialogs' vfunc_79 (CNetworkService runs the
    /// scene's OnHomeBlock first).</summary>
    public event Action<HomeBlockPacket> HomeBlockPacketReceived;

    Ms2.Ui.HomeBlockBook homeBlocks;
    /// <summary>TSingleton&lt;HomeBlockManager&gt;: the home blocks from the HomeBlock packets; its sends (0xC1) go out while the
    /// game connection is up.</summary>
    public Ms2.Ui.HomeBlockBook HomeBlocks => homeBlocks ??= new Ms2.Ui.HomeBlockBook { Send = Send };

    /// <summary>CSceneStateGame::OnHomeBlock @0x14173fc00 (scenestategame.cpp:5437): HomeBlockManager::OnPacket.</summary>
    void OnHomeBlock(HomeBlockPacket packet)
    {
        GD.Print($"live: home block {packet} ({HomeBlocks.Count} entries before)");
        HomeBlocks.Apply(packet);
        HomeBlockPacketReceived?.Invoke(packet);
    }

    void OnHomeInvite(HomeInvitePacket packet)
    {
        GD.Print($"live: home invite {packet}");
        HomeInviteReceived?.Invoke(packet);
    }

    void OnPlayerHost(PlayerHostPacket packet)
    {
        GD.Print($"live: player host {packet}");
        PlayerHostReceived?.Invoke(packet);
    }

    void OnHomeAction(HomeActionPacket packet)
    {
        if (packet is HomeActionPacket.UgcOx ox) { OnHomeAction(ox.Event); return; }   // the OX quiz's own handler (LiveSession.Pvp.cs)
        if (packet is HomeActionPacket.UgcPvp pvp) { OnHomeAction(pvp.Control); return; }   // the UGC PvP control panel (LiveSession.Pvp.cs)
        if (packet is HomeActionPacket.Survey sv) { OnHomeAction(sv.Message); return; }   // the survey dialog (LiveSession.Pvp.cs)
        // The UGC map event kinds (UGC portal, ball, cube notice window, PvP control's other sub types) and the notice cube's
        // text (kind 12 sub 0: CubeMapInformationService's cube notice) have no port; they are logged only.
        if (packet is HomeActionPacket.Other or HomeActionPacket.CubeNotice) GD.Print($"live: home action not handled {packet}");
        HomeActionReceived?.Invoke(packet);
    }
}
