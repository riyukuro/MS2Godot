using Ms2.Ui.Hud;

namespace Ms2.Ui.Shop;

/// <summary>
/// The bill of a salon, of the dye workshop or of the wedding hall without its places: what is done for how much, the sum, and the coupon
/// that can pay instead. <see cref="BillDialogController"/> knows the prices and hands on the answer.
/// </summary>
public sealed class ServiceBillView : WindowView
{
    public const string Title = "$s_bill_title", OkLabel = "$s_common_confirm", CancelLabel = "$s_common_cancel", TotalLabel = "$s_bill_total";

    public Action<BillChange> Moved = static _ => { };

    // ---- what the controller says

    public string Category { get; private set; } = "";
    public IReadOnlyList<(string Detail, string PriceText)> Rows { get; private set; } = [];
    /// <summary>Every row stands under the category's name again: the dye workshop's bill, a row for each item.</summary>
    public bool EachNamed { get; private set; }
    /// <summary>What the coupon pays for; empty when nothing takes one.</summary>
    public string CouponText { get; private set; } = "";
    public string Warning { get; private set; } = "";
    /// <summary>The bag holds the coupon.</summary>
    public bool HasCoupon { get; private set; }
    /// <summary>The coupon pays: it goes first, as long as the player does not say otherwise.</summary>
    public bool UsesCoupon { get; private set; }

    BillData bill;
    public void Show(BillData d)
    {
        (Category, Rows, EachNamed) = (d.Category ?? "", d.Rows ?? [], d.ShopKind == 0);
        (CouponText, HasCoupon) = (d.CheckText ?? "", d.Checked);
        Warning = CouponText.Length > 0 ? d.Warning ?? "" : "";
        bill = d;
        UsesCoupon = CouponText.Length > 0 && HasCoupon && !d.CouponKept;
        press.Shown();
        Moved(BillChange.All);
    }

    public string Sum { get; private set; } = "";
    /// <summary>The names of the moneys the sum is taken from, one per line; empty for one money.</summary>
    public string SumNames { get; private set; } = "";
    /// <summary>The price before a sale; empty without one.</summary>
    public string Before { get; private set; } = "";
    /// <summary>The sale is the one of the internet cafes.</summary>
    public bool OfCafe { get; private set; }

    public void ShowSum(string sum, string names, string before, bool cafe)
    {
        if ((Sum, SumNames, Before, OfCafe) == (sum, names, before, cafe)) return;
        bool other = Sum.Length > 0;
        (Sum, SumNames, Before, OfCafe) = (sum, names, before, cafe);
        if (other) press.Shown();
        Moved(BillChange.Sums | BillChange.Buttons);
    }

    // ---- what the window reports

    readonly RestedPress press = new();
    /// <inheritdoc cref="RestedPress.Waits"/>
    public bool Waits => press.Waits;
    public void Run(double dt) { if (press.Run(dt)) Moved(BillChange.Buttons); }

    public void PickCoupon()
    {
        if (!HasCoupon || CouponText.Length == 0 || !press.Picked()) return;
        UsesCoupon = !UsesCoupon;
        bill.CouponKept = !UsesCoupon;
        Moved(BillChange.Buttons);
    }

    public void PickOk() { if (press.Meant()) Tell("OnSubmit", Ok, UsesCoupon); }
    /// <summary>Goes back at any time, also while a press on the price does not count yet.</summary>
    public void PickCancel() => Tell("OnSubmit", Cancelled, UsesCoupon);
    const int Ok = 0, Cancelled = 1;
}
