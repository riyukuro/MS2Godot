using Ms2.Ui.Shop;

namespace Ms2Godot.Ui;

/// <summary>The bill's own drawing (<see cref="Native.MarketBillCanvas"/>, on phones <see cref="PhoneMarketBillWindow"/>), for every window
/// that sells for merets; its movie opens as the other windows' do.</summary>
public partial class HudScene
{
    ProgressLook marketBillLook;

    ProgressLook MarketBillLook() => marketBillLook ??= new(Native.MarketBillCanvas.Movie, Native.MarketBillCanvas.Ask)
    {
        Shown = () => MarketBillOpen ? marketBillMovie : null,
        IsNative = () => marketBill?.Native != null,
        Again = () =>
        {
            if (!marketBill.CanShowAgain) return;
            var was = marketBill.Native?.Written ?? default;
            marketBillMovie = marketBillMovie.ReplacedBy(() => NewMarketBillView(marketBill));
            marketBill.Native?.Resume(was);
        },
    };

    MovieDialog NewMarketBillView(MarketBillDialogController c)
    {
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(MarketBillLook(), c, PhoneMarketBillWindow.LayoutWidth,
            () => { var h = new MarketBillWindowHost(c); return (h, (art, image, missing) => new Native.MarketBillCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneMarketBillWindow(kit); return (new PhoneMarketBillHost(c, page), page); });
    }

    MarketBillWindow NativeMarketBill => (marketBillMovie?.View?.Native as Native.MarketBillCanvas)?.Window;
    PhoneMarketBillWindow PhoneMarketBill => (marketBillMovie?.View?.Native as Native.PhonePageCanvas)?.Page as PhoneMarketBillWindow;
}
