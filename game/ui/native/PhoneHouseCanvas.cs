using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of the house on a phone.</summary>
sealed partial class PhoneHouseCanvas : PhoneCanvas
{
    static readonly StringName NodeName = "PhoneHouseCanvas";
    public PhoneHouseWindow Window { get; }
    /// <summary>The pictures and letters it draws with (for the check of the drawn page).</summary>
    public PhoneSet Set { get; }

    public PhoneHouseCanvas(PhoneHouseHost host, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
        : base(PhoneHouseController.MovieName, host, assets, set.Art, set.Ink, image, missing)
    {
        (Window, Set) = (host.Window, set);
        Name = NodeName;
    }

    protected override BagSlotLook LookOf(PhoneArea area, PhonePart part) => part.Name == PhoneHouseWindow.GiftSlot ? Window.Gift : null;
}
