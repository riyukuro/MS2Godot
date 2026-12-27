using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws the phone form of the token pocket.</summary>
sealed partial class PhoneTokenPocketCanvas : PhoneCanvas
{
    static readonly StringName NodeName = "PhoneTokenPocketCanvas";
    public PhoneTokenPocketWindow Window { get; }
    public PhoneSet Set { get; }

    public PhoneTokenPocketCanvas(PhoneTokenPocketHost host, UiAssets assets, PhoneSet set, Func<string, Texture2D> image, Action<string> missing)
        : base(TokenPocketCanvas.Movie, host, assets, set.Art, set.Ink, image, missing) => (Window, Set, Name) = (host.Window, set, NodeName);
}
