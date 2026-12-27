using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The phone's page of the trophies: the shared host with the search in its title bar.</summary>
public sealed class PhoneAchieveHost : PhoneProgressHost
{
    public readonly PhoneAchieveWindow Window;
    PhoneTextLine search;

    public PhoneAchieveHost(AchieveController controller, PhoneAchieveWindow window) : base(controller, window, () => { if (controller.Native == window.View) controller.Native = null; })
    {
        Window = window;
        window.PlacesChanged = PlaceAgain;
        controller.Native = window.View;
    }

    protected override void Built(AsMovieClip e)
    {
        search = WrittenLine(e, "m_searchInput", Window.SearchTextSize, AchieveView.SearchChars);
        Window.View.TakeLine(search);
        search.Changed += () => { Window.SearchTyped(); PlaceAgain(); };       // the cross that clears a text stands in its field
        search.FocusChanged += on => { if (on) Window.SearchTyped(); else Window.SearchLeft(); };
        base.Built(e);
    }

    protected override void Placed(double x, double y, double scale)
    {
        if (search != null && !Window.SearchBox.Empty) PlaceField(search.Field, Window.SearchTextBox, Window.SearchTextSize);
    }
}
