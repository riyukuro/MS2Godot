using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The phone's window of a scroll on the stage of the dialogs, on the controller of the desktop window (<see cref="ScrollWindowHost"/>).</summary>
public sealed class PhoneScrollHost : PhoneWindowHost
{
    public readonly PhoneScrollWindow Window;
    readonly ScrollDialogController controller;

    public PhoneScrollHost(ScrollDialogController controller, PhoneScrollWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Translate = Localize;
        window.Tip = binding => controller.TipOf(binding) as IReadOnlyDictionary<string, object>;
        window.ItemAt = controller.ItemAt;
        window.CloseAsked = controller.Close;
        window.State.Opening = host =>
        {
            var e = Build(host);
            window.MarkAll();
            return e;
        };
        ScrollWindowHost.Wire(window.State, controller);
        controller.Native = window.State;
    }

    public string Movie => controller.Movie;
    public bool Members(string binding, List<(string Name, object Value)> members) => controller.SlotMembers(binding, members);

    public override void Release()
    {
        if (controller.Native == Window.State) controller.Native = null;
        Window.Closed();
    }
}
