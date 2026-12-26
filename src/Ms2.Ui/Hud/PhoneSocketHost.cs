using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The phone's gems and sockets window on the stage of the dialogs, on the controller of the desktop window.</summary>
public sealed class PhoneSocketHost : PhoneWindowHost
{
    public readonly PhoneSocketWindow Window;
    readonly ISocketController controller;

    public PhoneSocketHost(ISocketController controller, PhoneKit kit) : this(controller, new PhoneSocketWindow(kit, controller)) { }

    PhoneSocketHost(ISocketController controller, PhoneSocketWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Translate = Localize;
        window.Tip = binding => controller.GetSlotTooltip(binding) as IReadOnlyDictionary<string, object>;
        window.ItemAt = binding => controller.ItemAt(binding)?.Uid ?? 0;
        window.CloseAsked = controller.Close;
        window.State.Opening = host =>
        {
            var e = Build(host);
            window.Begin();
            return e;
        };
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
