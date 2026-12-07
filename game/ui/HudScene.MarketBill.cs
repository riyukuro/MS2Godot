using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;

namespace Ms2Godot.Ui;

/// <summary>
/// The merat bill dialog (UIMarketBillDialog 0x4f17, <see cref="MarketBillDialogController"/>), opened by buying a star item
/// from the shop or a merat market / limited-bundle product and answered by the merat market buy packets (send 0x39, answer
/// 0x6C). Live only. Closing 0x4f17 never cancels pending purchases (CMeratMarketMan::OnDialogClosed, meratmarketman.cpp:1602-1611,
/// only cancels on 0x4ec1 or 0x4e3b while buyType == 4; UIMarketBillDialog::OnClickBuy closes 0x4f17 immediately after starting).
/// </summary>
public partial class HudScene
{
    MarketBillDialogController marketBill;
    /// <summary>The open market bill dialog, for the live harness.</summary>
    public MarketBillDialogController MarketBillDialog => MarketBillOpen ? marketBill : null;
    MovieDialog marketBillMovie;

    bool MarketBillOpen => marketBill != null && !marketBill.IsClosed;
    public bool MarketBillOpenScripted => MarketBillOpen;

    public void ScriptedMarketBillDoubleClickBuy()
    {
        if (marketBill == null) return;
        marketBill.OnCallback("onClickBuy", Array.Empty<object>());
        marketBill.OnCallback("onClickBuy", Array.Empty<object>());
    }

    /// <summary>Takes the purchase queue off the session's link-lost event (the session outlives this HUD across a server
    /// change): run when the HUD leaves the tree.</summary>
    Action unbindMeratQueue;

    /// <summary>The shop's purchase queue is bound to the live session once, with the texts of its boxes.</summary>
    void BindMeratQueue(Ms2Godot.Net.LiveSession live, ShopController shopController)
    {
        var q = shopController.Purchases;
        var tables = hudModel.Tables;
        q.Send = live.SendMeretMarketBuy;
        q.Notice = SystemNoticeText;
        q.Text = id => tables.Common(id) ?? "";
        q.TextKey = key => tables.Common(key) ?? key;
        q.PriceText = (kind, amount) => shopController.CurrencyPriceText(kind, amount);
        q.CloseBill = () => { if (MarketBillOpen) marketBill.Close(); };
        q.ShowResult = (caption, message, _) =>
        {
            var d = MessageBoxQueue.Create(0, message, null, "");
            d.Title = caption;
            MessageBoxQueue.Show(d);
        };
        shopController.OpenMarketBill += OpenMarketBill;
        Action cancel = q.Cancel;
        live.GameLinkLost += cancel;
        unbindMeratQueue = () => live.GameLinkLost -= cancel;
    }

    void OpenMarketBill(MarketBillParam param)
    {
        if (MarketBillOpen) return;
        if (marketBillMovie != null) { marketBillMovie.Host.Unload(); marketBillMovie.QueueFree(); marketBillMovie = null; }
        var tables = hudModel.Tables;
        var c = new MarketBillDialogController
        {
            Text = key => tables.Common(key) ?? key,
            TextId = id => tables.Common(id) ?? "",
            Notice = SystemNoticeText,
            PriceText = (kind, amount) => ShopController.FormatCurrencyPrice(tables, hudModel.IsFeatureEnabled(Feature.RedMerat), kind, amount),
            CurrencyName = kind => ShopController.FormatCurrencyName(tables, kind),
            PlayerName = () => hudModel.HasLocalPlayer ? hudModel.Player.Name : "",
        };
        c.SetParam(param);
        c.Unloaded += () =>
        {
            // UIMarketBillDialog::OnClickBuy (uimarketbilldialog.cpp:878-882) closes 0x4f17 right after starting the buy;
            // CMeratMarketMan::OnDialogClosed (meratmarketman.cpp:1602-1611) never cancels Purchases on 0x4f17 unload.
            marketBillMovie?.Host.Unload(); marketBillMovie?.QueueFree(); marketBillMovie = null;
        };
        marketBill = c;
        BindBoxAnswers();
        marketBillMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"merat bill: load={marketBillMovie.Loaded}");
        uiRoot.AddChild(marketBillMovie);
    }
}
