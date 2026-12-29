using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>A field's screen mask, drawn from <see cref="NativeScreenMask"/>: the only clip on the stage of the mask's own movie file,
/// stretched whole, as the movie stretches the box around it: the clip's own grid of nine does not count there. It is drawn once and again only for another window size.</summary>
public sealed partial class ScreenMaskCanvas : NativeWindowCanvas
{
    static readonly StringName NodeName = "ScreenMask";
    readonly NativeScreenMask mask;
    DrawLayer picture;

    public ScreenMaskCanvas(NativeScreenMask mask, string movie, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(movie, null, mask, assets, art, image, missing)
    {
        this.mask = mask;
        Name = NodeName;
    }

    /// <summary>The movie of a field's mask ("BG_mask_shadow.swf").</summary>
    public static string MovieOf(string bgMask) => System.IO.Path.GetFileNameWithoutExtension(bgMask);

    public static void Ask(NativePictures pics) => pics.Get(NativeArt.OnStage);

    protected override void Make() => picture = NewLayer();

    protected override void Fill()
    {
        picture.Clear();
        var whole = pics.Get(NativeArt.OnStage);
        var box = whole.Bounds;
        DrawPicture(picture, whole, -box.Position);
        Put(picture, new Transform2D(0, new Vector2((float)mask.Width, (float)mask.Height) / box.Size, 0, Vector2.Zero));
        mask.Drawn();
    }
}
