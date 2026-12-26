using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The phone's page of a chat tab's settings: the shared host with the field of the tab's name.</summary>
public sealed class PhoneChatTabHost(UiController controller, PhoneChatTabWindow window, Action released) : PhoneProgressHost(controller, window, released)
{
    public readonly PhoneChatTabWindow Window = window;
    PhoneTextLine name;

    protected override void Built(AsMovieClip e)
    {
        name = WrittenLine(e, "m_tab", Window.NameSize, ChatTabView.NameChars);
        Window.View.TakeLine(name);
        Window.PlacesChanged = PlaceAgain;
        name.Changed += Window.View.NameTyped;
        name.FocusChanged += _ => Window.Mark(Window.Look);
        base.Built(e);
    }

    protected override void Placed(double x, double y, double scale)
    {
        if (name != null) PlaceField(name.Field, Window.NameTextBox, Window.NameSize);
    }
}
