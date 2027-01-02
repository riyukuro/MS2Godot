using System;
using Ms2.Net.Packets;
using Ms2.Ui.Launch;
using Ms2.Ui.ServerWindows;

namespace Ms2Godot.Ui;

/// <summary>Ours: the server's rates in the field's display (docs/live-rates.md): their line while they are not 1x, their words in the chat, and their window.</summary>
public partial class HudScene
{
    static LiveRates offlineRates;
    static RatesPanel offlineRatesPanel;
    /// <summary>The server's rates; without a session those of the offline shots.</summary>
    static LiveRates RatesNow => Net.LiveSession.Instance?.Rates ?? offlineRates;

    void EnterRates()
    {
        if (RatesNow is not { } rates) return;
        rates.Say = SayRates;
        rates.SayHeld();
    }

    /// <summary>No chat until the next field: what comes now is said there.</summary>
    static void LeaveRates()
    {
        if (RatesNow is { } rates) rates.Say = null;
    }

    static void SayRates(RatesSay what)
    {
        if (RatesNow is { } rates) ChatLog.ShowSystemNotice?.Invoke(RatesWords.Of(what, rates, UiAssets.OwnText, TimeZoneInfo.Local), 1, true);
    }

    void TickRatesNotice()
    {
        if (!TickLine(ratesLine, RatesNow is { Shown: true }) || ratesLine.Stands) return;
        LoadLine(ratesLine, new RatesNoticeController
        {
            Rates = RatesNow, Words = UiAssets.OwnText, Open = OpenRates, Above = () => (TickerShown ? 1 : 0) + (restartLine.Stands ? 1 : 0),
        });
    }

    static void OpenRates() => (Net.LiveSession.Instance?.RatesPanel ?? offlineRatesPanel)?.Open();

    /// <summary>ratesnotice: the line; rateswindow: what every player sees; ratesadmin, ratesalways and ratesevent: an admin's three pages.</summary>
    void RatesShot(string name)
    {
        if (offlineRates == null)
        {
            offlineRates = new();
            offlineRatesPanel = new(offlineRates, ServerWindowsNow, UiAssets.OwnText, TimeZoneInfo.Local);
        }
        offlineRates.Say = SayRates;
        offlineRates.Asked();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var raised = new ServerRateSet(200, 200, 150, 100);
        offlineRates.Take(new RatesMessage(name == "ratesnotice" ? RatesKind.State : RatesKind.Open, false, "", name is "ratesadmin" or "ratesalways" or "ratesevent",
            ServerRateSet.AllOne, new RatesEvent(raised, now - 3600, now + 2 * 86400), now, raised));
        ServerWindowsNow.Shown?.ShowTab(name switch { "ratesalways" => 1, "ratesevent" => 2, _ => 0 });
    }
}
