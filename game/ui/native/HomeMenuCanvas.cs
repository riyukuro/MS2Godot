using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The menu over a house drawn by the engine (<see cref="HomeMenuWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class HomeMenuCanvas : PlacedCanvas
{
    public const string Movie = "uihomemenudialog";
    const string Dialog = "uihomemenudialog_dialog", Ground = "m_background";
    static readonly StringName NodeName = "HomeMenuCanvas";
    static readonly Vector2 ShopMiddle = At(HomeMenuWindow.ShopReach, HomeMenuWindow.ShopReach);
    /// <summary>The states whose rows differ in length: the movie has a ground for each.</summary>
    static readonly string[] states = ["default", "default_craft", "design_craft", "other"];

    readonly HomeMenuWindow win;

    public HomeMenuCanvas(HomeMenuWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    protected override bool HasLight => false;

    static NativePicture GroundOf(NativePictures p, string state) => p.Part(Dialog, "ground", static (n, _) => n == Ground, p.FrameOf(Dialog, state), Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        foreach (string s in states) GroundOf(p, s);
        foreach (var tool in HomeMenuDialogController.AllTools)
        {
            Rests(p, tool.Picture);
            foreach (string s in new[] { "selected_up", "selected_over", "selected_down" }) p.Get(tool.Picture, p.State(tool.Picture, s).End);
        }
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        int count = win.View.Items.Count;
        if (count == 0) return;
        foreach (string s in states)
            if (HomeMenuDialogController.ToolsOf(s).Count == count) { DrawPicture(back, GroundOf(pics, s), Vector2.Zero); return; }
    }

    protected override Face? FaceOf(in Place p)
    {
        if ((HomeMenuSpot)p.Part != HomeMenuSpot.Tool || win.ItemOf(p.Hit) is not { Tool.Picture: { } picture } item) return null;
        return new(picture) { Selected = item.Selected, Off = HomeMenuWindow.IsShop(item.Tool) ? ShopMiddle : Vector2.Zero };
    }
}
