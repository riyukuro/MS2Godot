using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>A phone's page of the player's progress on the stage of the dialogs: what it reports reaches the window's controller as the
/// movie's callbacks do, so its rules and packets are the same ones as with a mouse. The controller holds the page's view until it goes.</summary>
public class PhoneProgressHost : PhoneWindowHost
{
    readonly PhoneProgressWindow page;
    readonly Action released;

    /// <param name="released">The controller lets go of the page's view.</param>
    public PhoneProgressHost(UiController controller, PhoneProgressWindow page, Action released) : base(controller.Movie, page, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.page, this.released) = (page, released);
        page.Shown.Opening = Build;
        page.Shown.Report = (name, args) => Send(name, args);
        page.CloseAsked = () => Send("onCloseDialog");
        page.Translate = Localize;
    }

    protected override void Built(AsMovieClip e) => page.Start();

    protected override string GuidePart(string name) => page.GuidePart(name);

    public override void Release()
    {
        released();
        page.Closed();
    }
}
