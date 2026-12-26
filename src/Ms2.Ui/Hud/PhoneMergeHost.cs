using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The phone's item merge window on the stage of the dialogs, on the controller of the desktop window (<see cref="MergeWindowHost"/>).</summary>
public sealed class PhoneMergeHost : PhoneWindowHost
{
    public readonly PhoneMergeWindow Window;
    readonly ItemMergeOptionDialogController controller;

    public PhoneMergeHost(ItemMergeOptionDialogController controller, PhoneMergeWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Translate = Localize;
        window.Tip = binding => controller.TipOf(binding) as IReadOnlyDictionary<string, object>;
        window.ItemAt = controller.ItemAt;
        window.PickedSlot = controller.PickedSlot;
        window.CloseAsked = controller.Close;
        window.State.Opening = host =>
        {
            var e = Build(host);
            window.Begin();
            return e;
        };
        MergeWindowHost.Wire(window.State, controller);
        controller.Native = window.State;
    }

    public bool Members(string binding, List<(string Name, object Value)> members) => controller.SlotMembers(binding, members);

    /// <summary>The item in a slot has a merged value already.</summary>
    public bool Merged(string binding) => controller.MergedAt(binding);

    public override void Release()
    {
        if (controller.Native == Window.State) controller.Native = null;
        Window.Closed();
    }
}
