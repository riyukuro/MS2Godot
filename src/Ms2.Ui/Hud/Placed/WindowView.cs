using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// What a controller tells its window and what the window reports, apart from how it is drawn: the window with a mouse and the page of
/// the phone both hold one, so the rules of a window are written once. The host that joins it says the rest.
/// </summary>
public abstract class WindowView
{
    /// <summary>Puts the window on the stage of the dialogs.</summary>
    public Func<UiHost, AsObject> Opening;
    public AsObject Open(UiHost host) => Opening?.Invoke(host);
    /// <summary>The size the window is centred by.</summary>
    public (double Width, double Height) CentredSize;
    /// <summary>It opens at the left edge of the stage, halfway down.</summary>
    public bool AtLeft;
    /// <summary>It fills the screen: nothing centres or drags it.</summary>
    public bool CoversStage;
    /// <summary>Closes the innermost box that is open over it; whether there was one.</summary>
    public Func<bool> Back = static () => false;
    public bool StepBack() => Back();
    /// <summary>Reports as the movie's callbacks do, and gives the controller's answer.</summary>
    public Func<string, object[], object> Report = static (_, _) => null;
    protected object Tell(string name, params object[] args) => Report(name, args);

    // ---- the items it shows

    public UiModel Model;
    /// <summary>What a slot shows of its item (<see cref="BagSlotLook.Read"/>); false for an empty one.</summary>
    public bool Members(ItemInfoSlot slot, List<(string Name, object Value)> into)
    {
        into.Clear();
        return slot != null && Model != null && slot.Members(into, Model, Model.ItemSlotSources);
    }
    public IDictionary<string, object> TipOf(ItemInfoSlot slot) => Model != null && slot?.Tooltip(Model) is { Count: > 0 } tip ? tip : null;

    /// <summary>Puts the window in its place on the stage of the dialogs, its middle unless it says otherwise.</summary>
    public bool Align(UiHost host, double stageW, double stageH)
    {
        if (CoversStage) return true;
        host.Set(host.Entity, "x", AtLeft ? 0 : (stageW - CentredSize.Width) / 2);
        host.Set(host.Entity, "y", (stageH - CentredSize.Height) / 2);
        return true;
    }
}
