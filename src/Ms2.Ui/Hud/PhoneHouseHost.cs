using Ms2.Avm2;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The dialog of <see cref="PhoneHouseWindow"/>. The original has none: what it shows belongs to the controllers of the house's own
/// windows, and this one only gives it a place among the dialogs. While the page is closed it is a piece of the HUD, which leaves the
/// stick its finger; the open page is a window for a finger and takes the back key.
/// </summary>
public sealed class PhoneHouseController : UiController
{
    public const string MovieName = "uiphonehouse";
    public override string Movie => MovieName;
    protected override string EntityMethod => "startOpen";

    internal PhoneHouseWindow Window;
    internal Func<UiHost, AsObject> Opening;
    public override AsObject FindEntity() => Opening?.Invoke(Host);

    public override bool AlwaysOn => true;
    public override bool ReopenedAtFieldEnter => Window is not { Open: true };
    public override bool PlaysDialogSound => false;
    /// <summary>It counts in the screen's pixels from the stage's corner.</summary>
    public override void Layout(double stageW, double stageH) { }

    /// <summary>The key steps back in the page and closes it; the card and the row leave it to the game.</summary>
    public override bool EscapeKey()
    {
        if (Window is not { Open: true } w) return false;
        w.Back();
        return true;
    }
}

/// <summary>The house on a phone on the stage of the dialogs.</summary>
public sealed class PhoneHouseHost : PhoneWindowHost
{
    public readonly PhoneHouseWindow Window;
    readonly PhoneHouseController controller;

    public PhoneHouseHost(PhoneHouseController controller, PhoneHouseWindow window, double stageWidth, double stageHeight)
        : base(PhoneHouseController.MovieName, window, stageWidth, stageHeight)
    {
        (this.controller, Window) = (controller, window);
        (controller.Window, controller.Opening) = (window, Build);
        window.Words = Localize;
    }

    /// <summary>A tap on the card brings nothing in front of a window that lies over it.</summary>
    protected override bool RaisedByPress => Window.Open;

    public override void Release()
    {
        if (controller.Window == Window) (controller.Window, controller.Opening) = (null, null);
        Window.Unfollow();
    }
}
