using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of a <see cref="PhonePlainWindow"/>: its parts and the items in its slots.</summary>
sealed partial class PhonePlainCanvas : PhoneCanvas
{
    static readonly StringName NodeName = "PhonePlainCanvas";
    public PhonePlainWindow Window { get; }
    /// <summary>The pictures and letters it draws with (for the scripted runs).</summary>
    public PhoneSet Set { get; }
    readonly BagSlotLook look = new();
    readonly List<(string Name, object Value)> members = new();

    public PhonePlainCanvas(string movie, PhonePlainHost host, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
        : base(movie, host, assets, set.Art, set.Ink, image, missing)
    {
        (Window, Set) = (host.Window, set);
        Name = NodeName;
    }

    protected override BagSlotLook LookOf(PhoneArea area, PhonePart part)
    {
        if (part.Binding == null) return null;
        members.Clear();
        look.Read(Window.ShownOn(part.Binding, members) ? members : null);
        return look;
    }
}
