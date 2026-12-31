using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Shop;

/// <summary>The bill drawn by the engine, on the stage of the dialogs. What it reports reaches <see cref="MarketBillDialogController"/> as
/// the movie's callbacks do; the two texts of a gift are fields of the runtime.</summary>
public sealed class MarketBillWindowHost : PlacedWindowHost
{
    const double TextSize = 15;

    public readonly MarketBillWindow Window;
    readonly MarketBillDialogController controller;

    public MarketBillWindowHost(MarketBillDialogController controller) : this(controller, new MarketBillWindow(new MarketBillView())) { }

    MarketBillWindowHost(MarketBillDialogController controller, MarketBillWindow window) : base(controller.Movie, window)
    {
        (Window, this.controller) = (window, controller);
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
        window.Resized = Grown;
    }

    protected override void Built(AsMovieClip e)
    {
        Window.View.TakeFields(TextInput(e, "m_inputGiftCharName", TextSize, MarketBillView.NameChars), TextInput(e, "m_inputGiftMsg", TextSize, MarketBillView.MessageChars), Player, Listen);
        PlaceFields();
    }

    int percent = 100;
    /// <summary>The text size option, and how high the texts are with it.</summary>
    public void SetTextSize(int percent, Func<double> sums, Func<double> notice, bool chances)
    {
        this.percent = percent;
        Window.MeasureBy(sums, notice, chances);
        PlaceFields();
    }

    double height;
    bool gifting;
    void Grown()
    {
        if (Entity == null) return;
        double was = height;
        height = Window.Height;
        // the gift's page only adds to the lower end, so that what the player has just pressed stays under the mouse
        if (gifting == Window.View.Gifting) FitMiddle(was, height); else Fit(height);
        gifting = Window.View.Gifting;
        PlaceFields();
    }

    void PlaceFields()
    {
        if (height == 0) height = Window.Height;
        const double x = MarketBillWindow.BoxX + MarketBillWindow.TextRim, width = MarketBillWindow.BoxWidth - 2 * MarketBillWindow.TextRim;
        double size = TextSize * percent / 100;
        Window.View.Place(BillField.Name, x, MarketBillWindow.NameY + Window.Lower, width, MarketBillWindow.FieldHeight, size);
        Window.View.Place(BillField.Message, x, MarketBillWindow.MessageY + Window.Lower + 5, width, MarketBillWindow.MessageHigh - 10, size);
        Window.View.ShowFields(Window.View.Gifting);
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((BillSpot)at.Part == BillSpot.Chances) Tooltip(AsTooltip.Text(Localize("$s_marketbill_tooltip_probability")), at.X, at.Y, at.Width, at.Height);
        else if ((BillSpot)at.Part == BillSpot.Row && (uint)at.Index < (uint)Window.View.Rows.Count && TipOf(at.Index) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, 88, at.Height);
    }
    public IDictionary<string, object> TipOf(int row) => controller.TipOf(row);
}
