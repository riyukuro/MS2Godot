using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>The UGC OX quiz event's notice and confirmation texts (client/ms2/unit_140dfef30_ugcoxevent.cpp).</summary>
public static class UgcOxTexts
{
    public const string RuleKey = "s_ugcox_rule_notify", CreateConfirmKey = "s_ugcox_create_confirm", CreateCompleteKey = "s_ugcox_create_complete",
        MoveConfirmKey = "s_ugcox_move_eventmap_confirm", MoveHomeConfirmKey = "s_ugcox_move_home_confirm",
        EntryFeeLackKey = "s_ugcox_enter_fail_entry_fee_lack",
        ShutdownKey = "s_ugcox_create_fail_shutdown", FinishWarningKey = "s_ugcox_finish_warning_host", FinishFailKey = "s_ugcox_finish_fail_by_round";

    /// <summary>FUN_140e011c0 @0x140e011c0: the rule text, the fee grouped (FUN_1409404f0), the host share 100 minus the entrants'.</summary>
    public static string Rules(string template, UgcOxRules r) => (template ?? "")
        .Replace("{name}", r.Name)
        .Replace("{entryFee}", NumberText.Group(r.Fee.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        .Replace("{entryMax}", r.Max.ToString(System.Globalization.CultureInfo.InvariantCulture))
        .Replace("{shareRateHost}", (100 - r.ShareRate).ToString(System.Globalization.CultureInfo.InvariantCulture))
        .Replace("{shareRateEntry}", r.ShareRate.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>FormatMoveHomeConfirm @0x140e013e0 (unit_140dfef30_ugcoxevent.cpp:715): s_ugcox_move_home_confirm with {name}.</summary>
    public static string MoveHomeConfirm(string template, string name) => (template ?? "")
        .Replace("{name}", name ?? "");

    /// <summary>FUN_140e003b0 @0x140e003b0: the created notice with the event fee grouped.</summary>
    public static string Created(string template, long fee) => (template ?? "")
        .Replace("{eventFee}", NumberText.Group(fee.ToString(System.Globalization.CultureInfo.InvariantCulture)));
}
