using System;
using Godot;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Launch;
using Ms2.Ui.ServerWindows;
using Ms2Godot.Ui;

namespace Ms2Godot.Net;

/// <summary>The server's rates that change while it runs (docs/live-rates.md): what the server told of them, their window, and the amounts in the quests' texts.</summary>
public partial class LiveSession
{
    LiveRates rates;
    RatesPanel ratesPanel;

    /// <summary>The server's rates; 1x with a server that has none.</summary>
    public LiveRates Rates
    {
        get
        {
            if (rates != null) return rates;
            rates = new LiveRates { Send = r => Send(r) };
            rates.Told += _ => ApplyRates();
            ratesPanel = new RatesPanel(rates, ServerWindows, UiAssets.OwnText, TimeZoneInfo.Local);
            return rates;
        }
    }

    /// <summary>The window of the rates.</summary>
    public RatesPanel RatesPanel => Rates == null ? null : ratesPanel;

    /// <summary>A game connection opened: a server without the extension has no rates, and one with it tells them anew.</summary>
    void RatesConnected(TcpTransport g)
    {
        if (g.Session?.Extensions.Has(ServerExtension.ServerRates) != true) rates?.Clear();
    }

    void OnServerRates(ExtensionSet agreed, RawPacket p)
    {
        try
        {
            if (RatesMessage.Accept(agreed, p) is not { } said) return;
            Rates.Take(said);
            if (LogPackets) GD.Print($"live: extension rates: {said.Kind} {said.Now}");
        }
        catch (Exception ex) { Rates.Trouble.Add(ex.Message); }
        if (Rates.Trouble.Take() is { Length: > 0 } trouble) GD.PushWarning("live: extension rates does not read: " + trouble);
    }

    /// <summary>A chat command: what the server opens now, the player asked for.</summary>
    void NoteRatesCommand(IOutPacket packet)
    {
        if (packet is UserChatRequest { Message: ['/', ..] }) rates?.Asked();
    }

    /// <summary>The client counts the exp and mesos of the quests' texts itself (QuestDataTable::FUN_14074ee30): with the rates of now.</summary>
    void ApplyRates()
    {
        var live = rates.QuestFactors;
        if (Factors.Live == live) return;
        Factors.Live = live;
        DataCache.SetQuestRates(Factors.QuestRates);
    }
}
