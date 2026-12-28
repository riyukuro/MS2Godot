using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The phone's panel of the emotes: the shared host with the search in its title bar.</summary>
public sealed class PhoneEmoteHost(UiController controller, PhoneEmoteWindow window, Action released) : PhoneProgressHost(controller, window, released)
{
    public readonly PhoneEmoteWindow Window = window;
    PhoneTextLine search;

    protected override void Built(AsMovieClip e)
    {
        if (Window.View.HasTools)
        {
            search = WrittenLine(e, "m_inputSearch", Window.SearchTextSize, EmoteView.SearchChars);
            Window.View.TakeLine(search);
            Window.PlacesChanged = PlaceAgain;
            search.Changed += () => { Window.SearchTyped(); PlaceAgain(); };       // the cross that clears a text stands in its field
            search.FocusChanged += on => { if (on) Window.SearchTyped(); else Window.SearchLeft(); };
        }
        base.Built(e);
    }

    protected override void Placed(double x, double y, double scale)
    {
        if (search != null) PlaceField(search.Field, Window.SearchTextBox, Window.SearchTextSize);
    }
}
