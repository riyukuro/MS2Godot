using System;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2Godot.Net;

/// <summary>
/// PlayInstrument (in 0xC7; GMS2 0xC9; out 0x74 / 0x75): CInstrumentManager::OnPacket (@0x140d061b0, instrumentmanager.cpp) takes every mode.
/// </summary>
public partial class LiveSession
{
    /// <summary>A PlayInstrument packet of any mode, for the instrument manager (<see cref="Ms2.Ui.Hud.InstrumentManager.OnPacket"/>).</summary>
    public event Action<InstrumentMessage> InstrumentReceived;

    void OnPlayInstrument(RawPacket p)
    {
        var m = InstrumentMessage.Read(p.Reader());
        if (m is InstrumentMessage.Other o) { ReadNotApplied("PlayInstrument", o.Type); return; }
        if (InstrumentReceived == null) { ReadNotApplied("PlayInstrument", 0); return; }
        InstrumentReceived.Invoke(m);
    }

    /// <summary>GetTickCountMs2 of the client session: the clock the instrument manager's start ticks count against.</summary>
    public int ClientTick => game?.Session.ElapsedMs ?? 0;

    /// <summary>SendOp::PlayInstrument (FUN_140710590).</summary>
    public void SendInstrument(IOutPacket packet) => Send(packet);
}
