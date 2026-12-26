using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of the phone's Esc menu.</summary>
sealed partial class PhoneSystemMenuCanvas : PhoneCanvas
{
    static readonly StringName NodeName = "PhoneSystemMenuCanvas";
    /// <summary>What it draws, and the pictures and letters it draws it with (for the scripted runs and the picture check).</summary>
    public PhoneSystemMenuWindow Window { get; }
    public PhoneSet Set { get; }

    public PhoneSystemMenuCanvas(PhoneSystemMenuHost host, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
        : base(SystemMenuCanvas.Movie, host, assets, set.Art, set.Ink, image, missing)
    {
        (Window, Set) = (host.Window, set);
        Name = NodeName;
    }

    protected override BagSlotLook LookOf(PhoneArea area, PhonePart part) => null;
}
