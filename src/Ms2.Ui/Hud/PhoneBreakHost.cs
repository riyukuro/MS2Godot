using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The phone's dismantle or donation window on the stage of the dialogs, on the controller of the desktop window.</summary>
public sealed class PhoneBreakHost : PhoneWindowHost
{
    public readonly PhoneBreakWindow Window;
    readonly ItemBreakDialogController controller;

    public PhoneBreakHost(ItemBreakDialogController controller, PhoneBreakWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Translate = Localize;
        window.Tip = binding => controller.GetSlotTooltip(binding) as IReadOnlyDictionary<string, object>;
        window.ItemAt = controller.ItemAt;
        window.Common = key => controller.Model?.Tables.Common(key);
        window.CloseAsked = controller.Close;
        window.PutIn = controller.AddFromInventory;
        window.TakeOut = slot => { if (controller.SlotIndex(slot) is >= 0 and var i) controller.RemoveFromSlot(i); };
        controller.CountAsked = window.AskCount;
        window.State.Opening = host =>
        {
            var e = Build(host);
            window.Begin();
            return e;
        };
        window.State.SetSlots(controller.SlotNames);
        BreakWindowHost.Wire(window.State, controller);
        controller.Native = window.State;
    }

    /// <summary>What a slot shows: the bag's by its number, the others by the controller's names.</summary>
    public bool Members(PhoneArea area, PhonePart part, List<(string Name, object Value)> members) =>
        Window.BagMembers(area, part, members) ?? part.Binding != null && controller.SlotMembers(part.Binding, members);
    public bool Members(string binding, List<(string Name, object Value)> members) => controller.SlotMembers(binding, members);

    public override void Release()
    {
        if (controller.Native == Window.State) (controller.Native, controller.CountAsked) = (null, null);
        Window.Closed();
    }
}
