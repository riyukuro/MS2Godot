using System.Collections.Generic;
using Ms2.Net.Packets;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>What the mouse can be on in the window of a limited offer. The movie calls its Close "minimize": the offer stays as a badge.</summary>
public enum LimitedOfferSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Goods, Buy, Buy2 }

/// <summary>An offer of the market that is sold for a while (UIAdPushLimitedDialog), whoever draws it: the market's own row of it and
/// what a press on its price reports. A press counts once the price was seen, and once however fast it is given.</summary>
public sealed class LimitedOfferView : WindowView
{
    readonly RestedPress press = new();

    public MarketRow Row { get; private set; }
    public string Title { get; private set; } = "";
    /// <summary>The price is not taken yet, or was taken just now.</summary>
    public bool Waits => press.Waits;
    /// <summary>What the drawer shows anew.</summary>
    public Action<PlacedMarks> Moved = static _ => { };
    /// <summary>The offer is bought, for this money.</summary>
    public Action<MeratKey, int> Bought = static (_, _) => { };
    public Func<IDictionary<string, object>> GoodsTip = static () => null;
    /// <summary>The data is the global client's, whose movie covers the whole card when none is left or its time is over.</summary>
    public bool Global;

    /// <summary>A dark ground with <see cref="Cover"/> lies over the card.</summary>
    public bool Covered => Global && (Row is { SoldOut: true } or { Expired: true });
    /// <summary>The large words on that ground.</summary>
    public string Cover => !Covered ? null : Row.SoldOut ? AdPushLimitedWindow.NoneLeft : AdPushLimitedWindow.Expired;
    /// <summary>The words in the place of the price, null while a price stands there: under the cover the global movie still shows it.</summary>
    public string InsteadOfPrice => Row is not { Gone: true } r ? null
        : Global ? r.LimitReached ? AdPushLimitedWindow.NotAgain : null
        : r.Expired ? AdPushLimitedWindow.Expired : AdPushLimitedWindow.SoldOut;

    public bool CanBuy => Row is { Gone: false, Oid.Length: > 0 };

    public void Show(MarketRow row, string title)
    {
        // the same price again (its picture came) was seen before
        if (Row == null || MeratMarketWindow.PriceThing(Row) != MeratMarketWindow.PriceThing(row) || MeratMarketWindow.PriceThing(Row, true) != MeratMarketWindow.PriceThing(row, true)) press.Shown();
        (Row, Title) = (row, title ?? "");
        Moved(PlacedMarks.States | PlacedMarks.Content);
    }

    public void Run(double dt)
    {
        if (press.Run(dt)) Moved(PlacedMarks.States);
    }

    public void PickBuy(bool second)
    {
        if (!CanBuy || second && !Row.TwoPrices || !press.Meant()) return;
        press.Picked();      // the second of a quick two is not another order
        Bought(MeratMarketRows.ParseKey(Row.Oid), second ? Row.PriceType2 : Row.PriceType);
        Moved(PlacedMarks.States);
    }
}

/// <summary>
/// The window of a limited offer without its pictures: a title that is dragged, the market's card of the offer with one or two prices, and
/// the button that puts it away as a badge. The places are uiadpushlimiteddialog's.
/// </summary>
public sealed class AdPushLimitedWindow : PlacedWindow
{
    public const double W = 562, H = 365, CardX = 12, CardY = 50;
    const double BuyY = 232, BuyHigh = 60;
    /// <summary>What stands in the place of the price: the time is over, or all are sold and bought, which the older original calls the same.</summary>
    public const string Expired = "$s_meratmarket_text_limited_expired", SoldOut = "$s_vip_goods_dialog_buy_limit";
    /// <summary>The global movie's words: over the card when none is left, and in the place of the price when one had bought all one may as well.</summary>
    public const string NoneLeft = "$s_meratmarket_text_limited_soldout", NotAgain = "$s_meratmarket_btn_soldout_premium";

    static readonly PressSounds sounds = PressSounds.Of(
        (LimitedOfferSpot.None, "nothing"), (LimitedOfferSpot.Body, "the frame"), (LimitedOfferSpot.Bar, "the title bar"), (LimitedOfferSpot.Goods, "the tooltip of the goods"));

    public LimitedOfferView View { get; }

    public AdPushLimitedWindow(LimitedOfferView view)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = what => Relay(what);
    }

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 42;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;
    public override string PressSound(double x, double y) => View.Waits && HitTest(x, y).Part is (int)LimitedOfferSpot.Buy or (int)LimitedOfferSpot.Buy2 ? null : base.PressSound(x, y);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)LimitedOfferSpot.Close, 0, 525, 10, 26, 27);
        if (View.Row is not { } r) return;
        into.Add((int)LimitedOfferSpot.Goods, 0, CardX, CardY, MeratMarketWindow.CardWidth, MeratMarketWindow.CardHeight);
        if (r.Gone) return;
        if (r.TwoPrices) into.Add((int)LimitedOfferSpot.Buy2, 0, CardX + 340 - MeratMarketWindow.SecondPrice, CardY + BuyY, MeratMarketWindow.SecondPrice, BuyHigh, MeratMarketWindow.PriceThing(r, true), !View.CanBuy);
        into.Add((int)LimitedOfferSpot.Buy, 0, CardX + 340, CardY + BuyY, 189, BuyHigh, MeratMarketWindow.PriceThing(r), !View.CanBuy);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((LimitedOfferSpot)hit.Part)
        {
            case LimitedOfferSpot.Buy: View.PickBuy(false); break;
            case LimitedOfferSpot.Buy2: View.PickBuy(true); break;
        }
    }

    /// <summary>The goods stay explained while a price that lies on them is pressed.</summary>
    protected override bool KeepsItsTooltip(int part) => OnCard(part) || base.KeepsItsTooltip(part);
    public static bool OnCard(int part) => (LimitedOfferSpot)part is LimitedOfferSpot.Goods or LimitedOfferSpot.Buy or LimitedOfferSpot.Buy2;

    protected override bool Runs => View.Waits;
    protected override void Run(double dt) => View.Run(dt);

    public override string PadWord(PlaceHit hit) => (LimitedOfferSpot)hit.Part switch
    {
        LimitedOfferSpot.Buy or LimitedOfferSpot.Buy2 => "$s_marketbill_btn_buy",
        LimitedOfferSpot.Goods => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => View.CanBuy ? ((int)LimitedOfferSpot.Buy, 0) : ((int)LimitedOfferSpot.Close, 0);
}

/// <summary>A limited offer drawn by the engine, on the stage of the dialogs.</summary>
public sealed class AdPushLimitedWindowHost : PlacedWindowHost
{
    public readonly AdPushLimitedWindow Window;

    public AdPushLimitedWindowHost(AdPushLimitedDialogController controller) : this(controller, new AdPushLimitedWindow(new LimitedOfferView())) { }

    AdPushLimitedWindowHost(AdPushLimitedDialogController controller, AdPushLimitedWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;

    protected override void ShowTooltip(in Place part)
    {
        if (AdPushLimitedWindow.OnCard(part.Part) && Window.View.GoodsTip() is { Count: > 0 } tip)
            Tooltip(Host.ToAs(tip), AdPushLimitedWindow.CardX, AdPushLimitedWindow.CardY, MeratMarketWindow.CardWidth, MeratMarketWindow.CardHeight);
    }

    /// <summary>The prices lie on the card, which keeps its tooltip under them.</summary>
    protected override bool SameTooltip(PlaceHit from, PlaceHit to) => AdPushLimitedWindow.OnCard(from.Part) && AdPushLimitedWindow.OnCard(to.Part);
}
