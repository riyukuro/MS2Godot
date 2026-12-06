using System.Collections.Generic;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;

namespace Ms2Godot.Net;

/// <summary>The own name tag symbol: the picker's Insignia send and MyPC::SendNametag's once a second check.</summary>
public partial class LiveSession
{
    /// <summary>The Insignia packets sent (the picker's onOk and the check below), for the live run.</summary>
    public int InsigniaSent;

    ulong nametagCheckMsec;

    /// <summary>The local player the symbol conditions read (<see cref="NametagSymbols.Player"/>); null before the own record.
    /// The shown game-layer items are the worn ones without a skin type (CollectShownItemsInLayer(list, 0), pc.cpp:3285; the
    /// per-slot shown flag is not kept, every worn item counts as shown, as in WornEquipment.InLayer).</summary>
    public NametagSymbols.Player SymbolPlayer()
    {
        if (Me.User is not { } u) return null;
        var gear = new List<(int Rarity, int Enchant)>();
        if (Me.Equips != null)
            foreach (var e in Me.Equips)
                if ((int)e.Slot != 0 && ItemDataOf(e.Id) is { HasSkinType: false }) gear.Add((e.Rarity, e.Enchant?.Level ?? 0));
        return new NametagSymbols.Player(u.Level, u.PrestigeLevel, u.GmGrade, Me.Titles, AchieveSum, ServerTime, Me.PremiumTime,
            u.Birthday, u.MentorRole, u.SurvivalLevel, gear);
    }

    public void SendInsignia(IOutPacket packet)
    {
        InsigniaSent++;
        if (LiveCheck) GD.Print($"live: insignia sent {packet}");
        Send(packet);
    }

    /// <summary>
    /// MyPC::SendNametag (@0x14152fc20, from MyPC::vfunc_53's end): once a second, when the symbol's condition (CheckCondition) differs
    /// from the shown flag the server last gave, the own symbol is sent again so the server shows or hides it. Only the conditions
    /// <see cref="NametagSymbols"/> evaluates take part: a burning symbol (its widget is not fed) would read as "not met" here and
    /// be sent every second.
    /// </summary>
    void TickNametag()
    {
        if (Me.User == null) return;
        ulong now = Time.GetTicksMsec();
        if (now - nametagCheckMsec < 1000) return;
        nametagCheckMsec = now;
        var table = GameTables.Shared(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir), GameOptions.StringLanguage).NametagSymbols;
        if (table?.Get(Me.Insignia) is not { } symbol || !NametagSymbols.IsEvaluated(symbol.Condition)) return;
        bool met = table.CheckCondition(Me.Insignia, SymbolPlayer()) != 0;
        if (met != Me.InsigniaShown) SendInsignia(new InsigniaRequest(Me.Insignia));
    }
}
