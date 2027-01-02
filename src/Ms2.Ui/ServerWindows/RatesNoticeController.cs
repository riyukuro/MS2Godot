using Ms2.Net.Packets;
using Ms2.Ui.Launch;

namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The line that tells of rates that are not 1x (docs/live-rates.md): until when, and under it which. The cross puts it away until they
/// change; a press opens their window.
/// </summary>
public sealed class RatesNoticeController : NoticeLineController
{
    public override string TypeName => "RatesNotice";
    protected override int TooltipId => -47;

    public LiveRates Rates;
    /// <summary>The client's own words by their keys.</summary>
    public Func<string, string> Words = static key => key;
    public TimeZoneInfo Zone = TimeZoneInfo.Local;
    public Action Open;

    (ServerRateSet Now, long? Until)? written;
    (string, string) line;

    protected override (string, string) Line()
    {
        if (Rates is not { Shown: true } r) return ("", "");
        if (written != (r.Now, r.Until))
        {
            written = (r.Now, r.Until);
            line = (r.Until is { } until ? RestartWords.Fill(Words, LaunchText.RatesUntil, RatesWords.Time(until, r.ServerNow, Words, Zone)) : Words(LaunchText.RatesTitle),
                RatesWords.List(r.Now, Words));
        }
        return line;
    }

    protected override void Take() => Open?.Invoke();
    protected override void Leave() => Rates?.Fold();
}
