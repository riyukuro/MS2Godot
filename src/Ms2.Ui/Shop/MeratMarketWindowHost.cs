using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Shop;

/// <summary>The Meret Market drawn by the engine, on the stage of the dialogs. What it reports reaches
/// <see cref="MeratMarketDialogController"/> as the movie's callbacks do.</summary>
public sealed class MeratMarketWindowHost : PlacedWindowHost
{
    public readonly MeratMarketWindow Window;

    public MeratMarketWindowHost(MeratMarketDialogController controller) : this(controller, new MeratMarketWindow(new MeratMarketView())) { }

    MeratMarketWindowHost(MeratMarketDialogController controller, MeratMarketWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
        window.View.Key = Key;
    }

    // wider than the stage of the client's own largest interface
    protected override bool Fits => true;

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        AddField(e, "m_inputSearchAll", MeratMarketView.SearchChars, MeratMarketWindow.SearchX + MeratMarketWindow.TextX, MeratMarketWindow.ShopY + MeratMarketWindow.TextY,
            MeratMarketWindow.GoX - 4 - MeratMarketWindow.SearchX - MeratMarketWindow.TextX, 22);
        Window.View.TakeLine(Window.Field);
    }

    void Key(bool enter)
    {
        if (Window.Field is not { } f) return;
        if (!enter) f.Focus(!f.Focused);
        else if (f.Focused) Window.View.PickSearch();
    }

    protected override void ShowTooltip(in Place at)
    {
        switch (TooltipOf(at))
        {
            case string { Length: > 0 } text: TextTooltip(text, at.X, at.Y, at.Width, at.Height, 5); break;
            case IDictionary<string, object> tip: Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height); break;
        }
    }

    /// <summary>What the tooltip of a part tells: a text, an item's tooltip, null for none.</summary>
    public object TooltipOf(in Place at)
    {
        var view = Window.View;
        switch ((MeratSpot)at.Part)
        {
            case MeratSpot.Offer or MeratSpot.Needs or MeratSpot.Buy or MeratSpot.Buy2: return Window.RowOf(at.Index) is { Blind: false } row ? view.OfferTip(row) : null;
            case MeratSpot.Worn or MeratSpot.WornOff: return (uint)at.Index < (uint)view.Figure.Worn.Count ? view.Figure.Worn[at.Index].Tip() : null;
            case MeratSpot.Tab: return view.TabOf(at.Index) is { } tab ? Localize(tab.Tooltip) : null;
            case MeratSpot.Seller: return view.Page is { } p && (uint)at.Index < (uint)p.Sellers.Count ? p.Sellers[at.Index].Tooltip : null;
            default: return KeyOf(at) is { } key ? Localize("$s_meratmarket_tooltip_" + key) : null;
        }
    }

    static string KeyOf(in Place at) => (MeratSpot)at.Part switch
    {
        MeratSpot.StarShop => "tab_starshop",
        MeratSpot.Search => "shop_input_search",
        MeratSpot.Sort => "shop_dropdown_sort",
        MeratSpot.Gender => at.Index switch { 0 => "shop_radio_filter_gender_male", 1 => "shop_radio_filter_gender_female", _ => "shop_radio_filter_gender_all" },
        MeratSpot.Refresh => "btn_refresh",
        MeratSpot.BuyMerets => "basket_btn_buy_merat",
        MeratSpot.ToBasket => "btn_to_basket",
        MeratSpot.Estimate => "btn_blueprint_calculate",
        MeratSpot.House or MeratSpot.HouseShown => "btn_blueprint_modelhouse",
        MeratSpot.Recipe => "btn_recipe",
        MeratSpot.Inside => "btn_preview",
        MeratSpot.Save => "btn_add_bookmark",
        MeratSpot.Report => "btn_report",
        MeratSpot.TickAll => "basket_check_all",
        MeratSpot.Remove => "basket_btn_remove_item",
        MeratSpot.BuyTicked => "basket_btn_buy",
        MeratSpot.SellerOff => "bookmark_btn_remove_seller",
        MeratSpot.NewDesign => "myshop_btn_addnew",
        MeratSpot.Collect => "myshop_btn_calculate",
        MeratSpot.History => "myshop_btn_history",
        MeratSpot.Model => at.Index == 0 ? "radio_mychar" : "radio_mannequin",
        MeratSpot.Coloring => "check_preview_coloring",
        MeratSpot.BuyWorn => "btn_buy_equip_all",
        MeratSpot.OwnClothes => "btn_show_myequip",
        MeratSpot.Bare => "btn_unequip_all",
        _ => null,
    };
}
