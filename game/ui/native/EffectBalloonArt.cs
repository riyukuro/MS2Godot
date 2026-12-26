using System.Runtime.CompilerServices;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>What the icons of effects over the heads (<see cref="EffectBalloonSign"/>) are drawn from.</summary>
public sealed class EffectBalloonArt : HeadSignArt
{
    public const string Movie = "uibuffballoon";
    const string Whole = "buff_ballon", Image = "m_icon";
    static readonly Vector2 ImageSize = new(40, 40);

    static readonly ConditionalWeakTable<UiAssets, EffectBalloonArt> all = new();

    Vector2 image;

    EffectBalloonArt(UiAssets assets) : base(assets, Movie, "effect balloons", Ask, NativeWindowArt.StartPart(assets, Movie, EffectBalloonArt.Ask)) { }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static EffectBalloonArt Of(UiAssets assets) => all.GetValue(assets, static a => new EffectBalloonArt(a));

    public static void Ask(NativePictures pics)
    {
        Under(pics);
        Over(pics);
    }

    internal double Fps { get; private set; }

    protected override string LayOut(NativePictures pics)
    {
        Fps = pics.Rate;
        if (pics.PlaceOf(Whole, Image) is not { } at) return "the place of the effect's icon";
        image = at;
        return null;
    }

    static NativePicture Under(NativePictures pics) =>
        pics.Part(Whole, "under", static (name, _) => name != Image, 0, Transform2D.Identity, to: pics.DepthOf(Whole, Image) ?? 0, nested: NativePictures.Plays);
    static NativePicture Over(NativePictures pics) =>
        pics.Part(Whole, "over", static (name, _) => name != Image, 0, Transform2D.Identity, from: pics.DepthOf(Whole, Image) ?? 0, nested: NativePictures.Plays);

    internal void Paint(PopupInk ink, Texture2D icon)
    {
        var pics = Art.Pictures;
        ink.Put(Under(pics));
        if (icon != null) ink.Put(icon, new Rect2(image, ImageSize));
        ink.Put(Over(pics));
        Painted();
    }
}
