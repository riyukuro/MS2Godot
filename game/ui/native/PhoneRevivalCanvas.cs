using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws the phone's revival card.</summary>
sealed partial class PhoneRevivalCanvas : PhoneCanvas
{
    static readonly StringName NodeName = "PhoneRevivalCanvas";
    /// <summary>What it draws, and the pictures and letters it draws it with (for the scripted runs and the picture check).</summary>
    public PhoneRevivalWindow Window { get; }
    public PhoneSet Set { get; }

    public PhoneRevivalCanvas(PhoneRevivalHost host, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
        : base(RevivalCanvas.Movie, host, assets, set.Art, set.Ink, image, missing)
    {
        (Window, Set) = (host.Window, set);
        Name = NodeName;
    }

    protected override BagSlotLook LookOf(PhoneArea area, PhonePart part) => null;
}
