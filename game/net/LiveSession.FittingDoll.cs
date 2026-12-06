using System;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2Godot.Net;

/// <summary>
/// The FittingDoll packets (in 0x7B / GMS2 0x7D, out 0x42 / GMS2 0x43). CSceneStateGame::OnFittingDoll (@0x14172b350,
/// scenestategame.cpp:12100-12250) reads each message; the HUD routes the ones the open fitting doll window cares for.
/// STILL-OPEN: the FittingDollPC entity of the spawn and remove modes, its equip and unequip of the worn items.
/// </summary>
public partial class LiveSession
{
    /// <summary>Each read FittingDoll message (null for a mode the client's switch skips). The pose messages (mode 8) are read
    /// as with the feature on; the HUD ignores them when feature 0xd4 is off.</summary>
    public event Action<FittingDollMessage> FittingDollReceived;

    /// <summary>A FittingDoll send (FUN_140710590). False offline.</summary>
    public bool SendFittingDoll(IOutPacket packet)
    {
        if (game == null) return false;
        Send(packet);
        if (LogPackets) GD.Print($"live: FittingDoll sent, {packet}");
        return true;
    }

    void OnFittingDoll(FittingDollMessage m)
    {
        if (LogPackets || LiveCheck) GD.Print($"live: FittingDoll received, {m}");
        if (m != null) FittingDollReceived?.Invoke(m);
    }
}
