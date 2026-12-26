using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of the phone's furnishing palette: its parts, and the pieces in their slots.</summary>
sealed partial class PhoneFurnitureCanvas : PhoneCanvas
{
    static readonly StringName NodeName = "PhoneFurnitureCanvas";
    public PhoneFurnitureWindow Window { get; }
    /// <summary>The pictures and letters it draws with (for the check of the drawn window).</summary>
    public PhoneSet Set { get; }
    readonly BagSlotLook look = new();
    readonly List<(string, object)> members = new();

    public PhoneFurnitureCanvas(string movie, PhoneFurnitureHost host, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
        : base(movie, host, assets, set.Art, set.Ink, image, missing)
    {
        (Window, Set) = (host.Window, set);
        Name = NodeName;
    }

    protected override BagSlotLook LookOf(PhoneArea area, PhonePart part) => PhoneFurnitureWindow.Read(part, look, members) ? look : null;
}
