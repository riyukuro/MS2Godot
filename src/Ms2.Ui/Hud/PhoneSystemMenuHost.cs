using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>Puts the phone's Esc menu in the movie's place, with the calls of <see cref="SystemMenuWindowHost"/>.</summary>
public sealed class PhoneSystemMenuHost : PhoneWindowHost
{
    public readonly PhoneSystemMenuWindow Window;
    readonly SystemMenuController controller;

    public PhoneSystemMenuHost(SystemMenuController controller, PhoneSystemMenuWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        var menu = window.Menu;
        menu.Opening = Build;
        SystemMenuWindowHost.Connect(menu, controller, (name, args) => Send(name, args));
        window.CloseAsked = () => Send("onCloseDialog");
        window.Translate = Localize;
        controller.Native = menu;
    }

    protected override void Built(AsMovieClip e) => Window.Start();

    public override void Release()
    {
        if (controller.Native == Window.Menu) controller.Native = null;
        Window.Closed();
    }
}
