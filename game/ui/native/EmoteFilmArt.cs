using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>What a feeling over a head (<see cref="EmoticonSign"/>) is drawn from: anger, joy, a question... Each is a small movie of its own
/// without a script, one clip that plays round and round until the sign goes.</summary>
public sealed class EmoteFilmArt : HeadSignArt
{
    /// <summary>What the name of such a movie begins with; the cards of the finger game (<see cref="EmoticonCardArt.Prefix"/>) begin so too.</summary>
    public const string Prefix = "Emo_";

    static readonly ConditionalWeakTable<UiAssets, Dictionary<string, EmoteFilmArt>> all = new();

    // as far over its point as every emoticon
    const float Under = 15;

    EmoteFilmArt(UiAssets assets, string movie) : base(assets, movie, "feelings over the heads", Ask, NativeWindowArt.StartPart(assets, movie, EmoteFilmArt.Ask)) { }

    /// <summary>The name is that of a movie file which holds a feeling.</summary>
    public static bool Takes(string name) => name != null && name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
        && name.EndsWith(".swf", StringComparison.OrdinalIgnoreCase) && !name.StartsWith(EmoticonCardArt.Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The art of the movie file, begun on a worker with the first call.</summary>
    public static EmoteFilmArt Of(UiAssets assets, string file)
    {
        var arts = all.GetValue(assets, static _ => new(StringComparer.OrdinalIgnoreCase));
        string movie = file.GetBaseName();
        return arts.TryGetValue(movie, out var art) ? art : arts[movie] = new EmoteFilmArt(assets, movie);
    }

    public static void Ask(NativePictures pics) => Film(pics);

    static NativePicture Film(NativePictures pics) => pics.Playing(NativeArt.OnStage, Transform2D.Identity);

    internal double Fps { get; private set; }

    protected override string LayOut(NativePictures pics)
    {
        Fps = pics.Rate;
        // the movie puts the clip over the point by the size it has as it comes, wherever in the clip that begins
        var size = pics.BoxAtFirst(NativeArt.OnStage).Size;
        if (size.X <= 0 || size.Y <= 0) return "the clip on the stage";
        At = new Vector2(-size.X / 2, -Under - size.Y);
        return null;
    }

    internal void Paint(PopupInk ink)
    {
        ink.Put(Film(Art.Pictures));
        Painted();
    }

    /// <summary>Where the clip stands from the sign's point.</summary>
    internal Vector2 At { get; private set; }
}
