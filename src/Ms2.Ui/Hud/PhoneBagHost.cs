using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The phone bag on the stage of the dialogs. Its player holds the search text field, which keeps the runtime's editing and input
/// method; the window draws the text while nobody types. What the window reports reaches <see cref="InventoryController"/> as the
/// movie's callbacks do, so the bag's rules and its packets are the same ones.
/// </summary>
public sealed class PhoneBagHost : PhoneWindowHost, Guide.IGuideSlots
{
    public readonly PhoneBagWindow Window;
    public AsTextField Search { get; private set; }
    readonly InventoryController controller;

    public PhoneBagHost(InventoryController controller, PhoneBagWindow window)
        : base(controller.Movie, window, BagWindowHost.StageWidth, BagWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Opening = Build;
        window.Report = (name, args) => Send(name, args);
        window.TabSelected = controller.SelectTabButton;
        window.SlotMembers = (slot, list) => controller.BuildSlotMembers(slot, true, list);
        window.ItemAt = controller.ShownUidAt;
        window.Translate = Localize;
        window.CloseAsked = () => Send("onCloseDialog");
        window.SearchFocus = Focus;
        window.WindowFocus = on => Player.SetFocus(on ? Entity : null, null);
        window.SearchTextSet = text => { if (Search != null && Search.text != text) { Search.text = text; Search.setSelection(text.Length, text.Length); } };
        controller.Native = window;
    }

    void Focus(bool on)
    {
        if (on) Search.visible = true;
        Player.SetFocus(on ? Search : null, null);
    }

    protected override string GuidePart(string name) => name switch
    {
        "m_itemEnchant" => "change " + nameof(BagChange.Enchant),
        "m_itemOption" => name,
        "m_itemSocketAndGem" => "change " + nameof(BagChange.Sockets),
        // the character's own window is the other half of this one
        "m_title" when Window.HasTitles => "titles",
        _ => null,
    };
    public (double X, double Y)? SlotTop(int slot)
    {
        if (!Window.Popup.Hidden) return null;
        foreach (var p in Window.Grid.List.Parts)
            if (p.Slot == slot) return PhoneWindow.Seen(Window.Grid, p) is { } at && OnStage(at) is var (x, y, w) ? (x + w / 2, y) : null;
        return null;
    }
    /// <summary>The upper left corner of a category's button, or of the button that goes on to it while it is scrolled away.</summary>
    public (double X, double Y)? KindAt(int tab) =>
        Window.Popup.Hidden && (uint)tab < (uint)Window.Kinds.List.Parts.Count
        && (PhoneWindow.Seen(Window.Kinds, Window.Kinds.List.Parts[tab]) ?? Window.Kinds.Find("categories next")?.Box) is { } at && OnStage(at) is var (x, y, _) ? (x, y) : null;
    protected override string GuideMenu(string name) => name switch
    {
        "m_itemOption" => "bag more",
        "m_title" => Window.ShowsCharacter ? "character more" : "character",
        _ => null,
    };

    protected override void Built(AsMovieClip e)
    {
        var f = Search = TextInput(e, "m_inputSearch", Window.SearchTextSize, BagWindow.SearchMaxChars);
        f.visible = false;
        Listen(f, "change", _ => { Window.SearchChanged(f.text); controller.OnSearchTextChanged(); });
        Listen(f, "focusIn", _ => Window.SearchFocusChanged(true));
        Listen(f, "focusOut", _ => { f.visible = false; Window.SearchFocusChanged(false); });
        Window.Start();
    }

    protected override void Placed(double x, double y, double scale)
    {
        if (Search != null) PlaceField(Search, Window.SearchTextBox, Window.SearchTextSize);
    }

    protected override long ItemIn(string binding) => controller.FindSlotItem(binding)?.Uid ?? 0;

    /// <summary>Without the window the controller is as after its movie's unload: what it still sends the released host does nothing.</summary>
    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
        Window.Closed();
    }
}
