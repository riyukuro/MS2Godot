namespace Ms2.Ui.Hud;

/// <summary>The phone's page of the Korean cash shop.</summary>
public sealed class PhoneCashShopHost : PhoneProgressHost
{
    public PhoneCashShopHost(CashShopDialogController controller, PhoneCashShopWindow page) : base(controller, page, () => { if (controller.Native == page.View) controller.Native = null; })
    {
        page.TipOf = r => controller.GetTooltip([r.Number]);
        controller.Native = page.View;
    }
}
