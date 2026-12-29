using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The button that leaves a salon drawn natively: the lobby's corner button with its door, as <see cref="SceneTitleCanvas"/> has it.</summary>
public sealed partial class SceneExitCanvas : PlacedCanvas
{
    public const string Movie = "uiscenegamebeautyshop";
    static readonly StringName NodeName = "SceneExitCanvas";
    readonly SceneExitWindow win;

    public SceneExitCanvas(SceneExitHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    public static void Ask(NativePictures p) { Rests(p, SceneTitleCanvas.Corner); p.Get(SceneTitleCanvas.ExitIcon); }

    protected override bool HasLight => false;
    protected override void DrawGround(DrawLayer back, DrawLayer front) { }
    protected override Face? FaceOf(in Place p) => new Face(SceneTitleCanvas.Corner, "$s_common_exit") { Icon = SceneTitleCanvas.ExitIcon, State = win.View.IsHeld ? "down" : null, Middle = true, Wide = SceneExitWindow.Wide, High = SceneExitWindow.High, Letters = true };
}
