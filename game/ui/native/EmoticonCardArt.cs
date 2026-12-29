using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>What the card of the finger game over a head (<see cref="EmoticonSign"/>) is drawn from. Each card is a movie of its own, which plays
/// once: the card comes, stands and goes.</summary>
public sealed class EmoticonCardArt : HeadSignArt
{
    /// <summary>What the name of a card's movie begins with.</summary>
    public const string Prefix = "Emo_rpsgame_";
    /// <summary>Where the card stands over its point: a card of 62 by 68 is there in the middle, as far above it as an emoticon.</summary>
    internal static readonly Vector2 At = new(-31, -83);

    static readonly ConditionalWeakTable<UiAssets, Dictionary<string, EmoticonCardArt>> all = new();

    readonly string card;
    NativeSweep.Part motion;

    EmoticonCardArt(UiAssets assets, string movie) : base(assets, movie, "cards of the finger game", Ask, NativeWindowArt.StartPart(assets, movie, EmoticonCardArt.Ask))
    {
        card = Card(movie);
    }

    /// <summary>The art of the card's movie (its name may end in .swf), begun on a worker with the first call.</summary>
    public static EmoticonCardArt Of(UiAssets assets, string movie)
    {
        var arts = all.GetValue(assets, static _ => new(StringComparer.OrdinalIgnoreCase));
        movie = movie.GetBaseName();
        return arts.TryGetValue(movie, out var art) ? art : arts[movie] = new EmoticonCardArt(assets, movie);
    }

    static string Motion(string movie) => movie + "_fla.RSP_Motion_1";
    static string Card(string movie) => Motion(movie) + "/" + NativeArt.Unnamed;

    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Motion(pics.Movie));
        string card = Card(pics.Movie);
        for (int f = 0; f <= Settled; f++) Ground(pics, card, f);
        Light(pics, card);
    }

    // the light over a card is a clip that begins at this frame of the card, over all of the card's own parts but one that lies under it
    const int LightDepth = 11;
    internal const int LightFrame = 9;
    /// <summary>The frame of the card from which on its own parts stay as they are: only the clips in it go on.</summary>
    internal const int Settled = 11;

    static NativePicture Ground(NativePictures pics, string card, int frame) =>
        pics.Part(card, "ground", static (_, _) => true, frame, Transform2D.Identity, to: LightDepth - 1, nested: frame < Settled ? frame : NativePictures.Plays);
    static NativePicture Light(NativePictures pics, string card) =>
        pics.Part(card, "light", static (_, _) => true, LightFrame, Transform2D.Identity, from: LightDepth, nested: NativePictures.Plays);

    /// <summary>For the checks: the light over the card of these pictures' movie.</summary>
    internal static NativePicture LightOf(NativePictures pics) => Light(pics, Card(pics.Movie));

    internal double Fps { get; private set; }
    /// <summary>The last frame of the way the card comes and goes.</summary>
    internal int Last => motion.Frames.Length - 1;
    protected override string LayOut(NativePictures pics)
    {
        Fps = pics.Rate;
        var parts = pics.Tracks(Motion(pics.Movie)).Parts;
        motion = parts.Count == 1 ? parts[0] : null;
        return motion == null || pics.Timeline(card).Frames <= Settled ? "how a card comes and goes" : null;
    }

    internal LayerTrack Build(LayerTree tree) => tree.Track(tree.Root, motion);

    /// <summary>The card without its light, at a frame of its own.</summary>
    internal void Paint(PopupInk ink, int frame)
    {
        ink.Put(Ground(Art.Pictures, card, frame));
        Painted();
    }

    /// <summary>Whether the light can be drawn at once. Asked for when the card begins, some frames ahead of it.</summary>
    internal bool LightReady => There("light", pics => Light(pics, card));

    internal void PaintLight(PopupInk ink) => ink.Put(Light(Art.Pictures, card));
}
