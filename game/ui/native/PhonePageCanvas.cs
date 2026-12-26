using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of a phone's page that needs nothing but its parts. A slot whose part says which item it shows (<see cref="PhonePart.Shows"/>)
/// is drawn as every item slot.</summary>
sealed partial class PhonePageCanvas : PhoneCanvas
{
    static readonly StringName NodeName = "PhonePageCanvas";
    /// <summary>What it draws, and the pictures and letters it draws it with (for the scripted runs and the picture check).</summary>
    public PhoneWindow Page { get; }
    public PhoneSet Set { get; }

    public PhonePageCanvas(string movie, PhoneWindowHost host, PhoneWindow page, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
        : base(movie, host, assets, set.Art, set.Ink, image, missing)
    {
        (Page, Set) = (page, set);
        Name = NodeName;
    }

    readonly BagSlotLook look = new();
    readonly List<(string Name, object Value)> members = new();
    protected override BagSlotLook LookOf(PhoneArea area, PhonePart part)
    {
        if (part.Shows is not ItemInfoSlot item || (Page as PhoneProgressWindow)?.Shown is not { } view) return null;
        look.Read(view.Members(item, members) ? members : null);
        return look;
    }
}
