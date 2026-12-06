using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// PaybackManagerClient (client/ms2/paybackmanagerclient.cpp): the client side of the merat payback event: the player's payback level
/// and merat (Payback packet kind 0), the product list sorted by start date (kind 1), the availability checks and the period text.
/// The queries need feature 0x109 (<see cref="FeatureEnabled"/>). STILL-OPEN: IsEnabled's content shutdown 0x6f (CContentShutdown, no
/// content shutdown list is kept) and FUN_140a8b490 (the market bill's bottom line, the bill is the shop's).
/// </summary>
public sealed class PaybackManager
{
    /// <summary>The feature the payback needs (CFeatureManager id 0x109).</summary>
    public const int FeatureId = 0x109;

    public PaybackTable Table = PaybackTable.Empty;
    /// <summary>CFeatureManager::IsFeatureEnabled(0x109).</summary>
    public Func<bool> FeatureEnabled = () => true;
    /// <summary>GameEventManagerCli::IsEnabled(L"FinishPayback"): a FinishPayback event is held.</summary>
    public Func<bool> EventHeld = () => false;
    /// <summary>GetServerTime: unix seconds.</summary>
    public Func<long> ServerNow = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    /// <summary>GetStringByKey.</summary>
    public Func<string, string> Text = key => key;

    /// <summary>m_nLevel and m_nMerat.</summary>
    public int Level { get; private set; }
    public uint Merat { get; private set; }
    readonly List<MeratProduct> products = new();
    /// <summary>The product list, by start date.</summary>
    public IReadOnlyList<MeratProduct> Products => products;

    /// <summary>The status changed while the payback is available (FindPaybackDialog(0x4f93)->OnPaybackChanged(old level, old merat)).</summary>
    public event Action<int, uint> StatusChanged;
    /// <summary>The status came while the payback is not available: CUIService::CloseDialog(0x4f93).</summary>
    public event Action CloseDialog;

    /// <summary>OnPaybackPacket @0x140a8afb0: nothing without feature 0x109; kind 0 keeps the level and merat (the dialog closes when the
    /// payback is not available, else it refreshes); kind 1 replaces and sorts the list by start date.</summary>
    public void OnPacket(PaybackMessage m)
    {
        if (!FeatureEnabled()) return;
        switch (m)
        {
            case PaybackStatus s:
                int oldLevel = Level;
                uint oldMerat = Merat;
                Level = s.Level;
                Merat = s.Merat;
                if (!IsAvailable()) CloseDialog?.Invoke();
                else StatusChanged?.Invoke(oldLevel, oldMerat);
                break;
            case PaybackProducts p:
                products.Clear();
                products.AddRange(p.List.OrderBy(StartDate));          // CompareByStartDate (@0x140a8c0c0); std::sort is not stable, equal starts are not told apart
                break;
        }
    }

    static long StartDate(MeratProduct p) => p.Premium?.StartDate ?? 0;

    /// <summary>CMeratMarketPremiumProduct::IsSelling(0) @0x1406a0da0: no dates at all, or now within start..end.</summary>
    public bool IsSelling(MeratProduct p)
    {
        var d = p.Premium;
        if (d == null || (d.StartDate == 0 && d.EndDate == 0)) return true;
        long now = ServerNow();
        return now >= d.StartDate && now <= d.EndDate;
    }

    /// <summary>IsEnabled @0x140a8be80: feature 0x109 and a held FinishPayback event.</summary>
    public bool IsEnabled() => FeatureEnabled() && EventHeld();

    /// <summary>IsAvailable @0x140a8be20: enabled and the server time inside the payback period.</summary>
    public bool IsAvailable() => IsEnabled() && Table.InPeriod(ServerNow());

    /// <summary>The reset window of the month's first minutes (PaybackTable::IsResetWindow).</summary>
    public bool IsResetWindow() => FeatureEnabled() && Table.IsResetWindow(ServerNow());

    /// <summary>GetMenuButton @0x140a8b240: the payback button of the merat market when available.</summary>
    public string MenuButton => IsAvailable() ? "$s_meratmarket_btn_payback" : null;

    /// <summary>GetFirstSellingProduct @0x140a8b360: the first product on sale; null without feature 0x109 or one.</summary>
    public MeratProduct FirstSellingProduct()
    {
        if (!FeatureEnabled()) return null;
        foreach (var p in products) if (IsSelling(p)) return p;
        return null;
    }

    /// <summary>FUN_140a8bf50 @0x140a8bf50: the product is on sale and a product of the list has its id.</summary>
    public bool HasSellingProduct(MeratProduct p)
    {
        if (!FeatureEnabled() || p == null || !IsSelling(p)) return false;
        return products.Any(o => o.Premium?.Id == p.Premium?.Id);
    }

    /// <summary>GetPeriodText @0x140a8ba00: s_payback_dialog_period with the period's first and last day: the month of now, or, when the
    /// start is set and now is in the start's month, from the start's day to the end of the next month, or, in that next month, from the start.</summary>
    public string PeriodText()
    {
        var now = Ms2.Net.MsTime.LocalTm(ServerNow());
        int year = now.Year, month = now.Month, day = 1;
        int endYear = now.Year, endMonth = now.Month, endDay = PaybackTable.DaysInMonth(now.Year, now.Month);
        long startTime = Table.StartTime;
        if (startTime != 0)
        {
            var start = Ms2.Net.MsTime.LocalTm(startTime);
            var end = Ms2.Net.MsTime.LocalTm(PaybackTable.NextMonthStart(startTime));
            if (now.Year == start.Year && now.Month == start.Month)
            {
                day = start.Day;
                endYear = end.Year;
                endMonth = end.Month;
                endDay = PaybackTable.DaysInMonth(end.Year, end.Month);
            }
            else if (now.Year == end.Year && now.Month == end.Month)
            {
                year = start.Year;
                month = start.Month;
                day = start.Day;
            }
        }
        return Ms2.Quest.ClientFormat.Format(Text("s_payback_dialog_period"), year, month, day, endYear, endMonth, endDay);
    }
}
