using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The Korean cash shop's own drawing (<see cref="Native.CashShopCanvas"/>, on phones <see cref="PhoneCashShopWindow"/>); its movie
/// opens as the other windows' do.</summary>
public partial class HudScene
{
    ProgressLook cashShopLook;

    ProgressLook CashShopLook() => cashShopLook ??= new(Native.CashShopCanvas.Movie, Native.CashShopCanvas.Ask)
    {
        Shown = () => CashShopOpen ? cashShopMovie : null,
        IsNative = () => cashShop?.Native != null,
        Again = () =>
        {
            var was = cashShop.Native;
            cashShopMovie = cashShopMovie.ReplacedBy(() => NewCashShopView(cashShop));
            if (was != null) cashShop.Native?.Resume(was);
        },
    };

    MovieDialog NewCashShopView(CashShopDialogController c)
    {
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(CashShopLook(), c, PhoneCashShopWindow.LayoutWidth,
            () => { var h = new CashShopWindowHost(c); return (h, (art, image, missing) => new Native.CashShopCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneCashShopWindow(kit); return (new PhoneCashShopHost(c, page), page); });
    }
}
