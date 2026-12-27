using System;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the profile pictures over the heads (<see cref="ProfileSign"/>) are drawn from.</summary>
public sealed class ProfileSignArt : HeadSignArt
{
    public const string Movie = "uipopupprofileimage";
    const string Whole = "profile_ugc_balloon", Slot = Whole + "/m_slot", Image = "m_icon", Alive = "m_bgNormal", Dead = "m_bgDead";

    static readonly ConditionalWeakTable<UiAssets, ProfileSignArt> all = new();

    NativeSweep whole;
    Vector2 image;

    ProfileSignArt(UiAssets assets) : base(assets, Movie, "profile pictures", Ask, NativeWindowArt.StartPart(assets, Movie, ProfileSignArt.Ask)) { }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static ProfileSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new ProfileSignArt(a));

    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Whole);
        Under(pics, false);
        Under(pics, true);
        Over(pics);
    }

    internal double Fps => whole.Fps;

    protected override string LayOut(NativePictures pics)
    {
        whole = pics.Tracks(Whole);
        var steps = PopupSteps.Profile();
        if (whole.Parts.Count != 1 || whole.Frames != steps.Last + 1 || pics.FrameOf(Whole, "_show") != steps.First
            || pics.FrameOf(Whole, "_hide") != steps.Going) return "the frames of the profile picture";
        if (pics.PlaceOf(Slot, Image) is not { } at) return "the place of the profile picture";
        image = at;
        return null;
    }

    /// <summary>The item everything stands in, which comes and goes as the movie's.</summary>
    internal LayerTrack Build(LayerTree tree, DrawLayer under) => tree.Track(under, whole.Parts[0]);

    static NativePicture Under(NativePictures pics, bool dead) =>
        pics.Part(Slot, dead ? "dead" : "alive", dead ? static (name, _) => name is not (Image or Alive) : static (name, _) => name is not (Image or Dead),
            0, Transform2D.Identity, to: pics.DepthOf(Slot, Image) ?? 0);
    static NativePicture Over(NativePictures pics) =>
        pics.Part(Slot, "over", static (name, _) => name != Image, 0, Transform2D.Identity, from: pics.DepthOf(Slot, Image) ?? 0);

    internal void Paint(PopupInk ink, bool dead, Texture2D picture)
    {
        ink.Put(Under(Art.Pictures, dead));
        if (picture != null) ink.Put(picture, new Rect2(image, BalloonSignArt.ImageSize));
        ink.Put(Over(Art.Pictures));
        Painted();
    }
}
