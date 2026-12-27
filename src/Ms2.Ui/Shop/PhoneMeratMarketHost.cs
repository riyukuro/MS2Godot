using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Shop;

/// <summary>The phone's page of the Meret Market: the shared host with the search over all shops in its title bar.</summary>
public sealed class PhoneMeratMarketHost : PhoneProgressHost
{
    public readonly PhoneMeratMarketWindow Window;
    PhoneTextLine search;

    public PhoneMeratMarketHost(MeratMarketDialogController controller, PhoneMeratMarketWindow window) : base(controller, window, () => { if (controller.Native == window.View) controller.Native = null; })
    {
        Window = window;
        window.PlacesChanged = PlaceAgain;
        window.FigureAt = (w, h) => FormattableString.Invariant($"img://{Host?.Id}:avatar/{w}/{h}");
        controller.Native = window.View;
        window.View.Key = enter => { if (enter && search is { Focused: true }) window.Seek(); };
    }

    protected override void Built(AsMovieClip e)
    {
        search = WrittenLine(e, "m_inputSearchAll", Window.SearchTextSize, MeratMarketView.SearchChars);
        Window.View.TakeLine(search);
        search.Changed += () => { Window.SearchTyped(); PlaceAgain(); };       // the cross that clears a text stands in its field
        search.FocusChanged += _ => Window.SearchTyped();
        base.Built(e);
    }

    protected override void Placed(double x, double y, double scale)
    {
        if (search != null && !Window.SearchBox.Empty) PlaceField(search.Field, Window.SearchTextBox, Window.SearchTextSize);
    }
}
