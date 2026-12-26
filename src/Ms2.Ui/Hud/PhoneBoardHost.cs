using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The phone's limit break or transfer window on the stage of the dialogs, on the controller of the desktop window.</summary>
public sealed class PhoneBoardHost : PhoneWindowHost
{
    public readonly PhoneBoardWindow Window;
    readonly IBoardController controller;

    public PhoneBoardHost(IBoardController controller, PhoneBoardWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Translate = Localize;
        window.Tip = binding => controller.GetSlotTooltip(binding) as IReadOnlyDictionary<string, object>;
        window.ItemAt = controller.ItemAt;
        window.CloseAsked = controller.Close;
        window.State.Opening = host =>
        {
            var e = Build(host);
            window.Begin();
            return e;
        };
        BoardWindowHost.Wire(window.State, controller);
        controller.Native = window.State;
    }

    /// <summary>What a slot shows, by the controller's names.</summary>
    public bool Members(string binding, List<(string Name, object Value)> members) => controller.SlotMembers(binding, members);

    public override void Release()
    {
        if (controller.Native == Window.State) controller.Native = null;
        Window.Closed();
    }
}
