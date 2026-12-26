using System;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the stamina hexagon beside the own name (<see cref="EpSign"/>) is drawn from: the pictures of its movie, and how its parts
/// fade.</summary>
public sealed class EpSignArt : HeadSignArt
{
    public const string Movie = "uiepprogress";
    const string Whole = "epprogress_entity_body1", Inner = Whole + "/m_ep";
    static readonly string[] Parts = Array.ConvertAll(new int[EpSteps.Parts], static _ => (string)null);

    static EpSignArt() { for (int i = 0; i < Parts.Length; i++) Parts[i] = "gauge" + i; }

    static readonly ConditionalWeakTable<UiAssets, EpSignArt> all = new();

    NativeSweep body, still;
    readonly NativeSweep[] parts = new NativeSweep[EpSteps.Parts];

    EpSignArt(UiAssets assets) : base(assets, Movie, "stamina hexagon", Ask, NativeWindowArt.StartPart(assets, Movie, EpSignArt.Ask)) { }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static EpSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new EpSignArt(a));

    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Whole);
        pics.Tracks(Inner);
        foreach (var p in Parts) pics.Tracks(Inner + "/" + p);
    }

    /// <summary>The hexagon's whole width, rounded up.</summary>
    internal int Width { get; private set; }
    internal double Fps => body.Fps;

    protected override string LayOut(NativePictures pics)
    {
        (body, still) = (pics.Tracks(Whole), pics.Tracks(Inner));
        if (body.Parts.Count != 1 || body.Frames != EpSteps.Last + 1 || pics.FrameOf(Whole, "show") != EpSteps.Full) return "the frames of the hexagon";
        for (int i = 0; i < Parts.Length; i++)
        {
            string part = Inner + "/" + Parts[i];
            parts[i] = pics.Tracks(part);
            if (!still.Parts.Exists(p => p.Name == Parts[i])) return "a part of the hexagon";
            if (parts[i].Frames != EpSteps.Empty + EpSteps.PartRun || pics.FrameOf(part, "recovery") != EpSteps.Recovery
                || pics.FrameOf(part, "normal") != EpSteps.Normal || pics.FrameOf(part, "empty") != EpSteps.Empty) return "the frames of the hexagon's parts";
        }
        Width = Mathf.CeilToInt((pics.BoundsOf(Whole) ?? default).Size.X - 0.01f);
        return Width > 0 ? null : "the hexagon's size";
    }

    /// <summary>Makes the items of the hexagon in <paramref name="tree"/>: the whole, and the pieces of each of its parts.</summary>
    internal (LayerTrack Body, LayerTrack[][] Parts) Build(LayerTree tree)
    {
        if (still.Parts[0].Pictures is { } first && first[0].Quads[0].Tex == null) TakePages();
        var whole = tree.Track(tree.Root, body.Parts[0]);
        var pieces = new LayerTrack[Parts.Length][];
        foreach (var p in still.Parts)
        {
            var track = tree.Track(whole.Layer, p);
            track.Show(0);
            int i = Array.IndexOf(Parts, p.Name);
            if (i >= 0) pieces[i] = parts[i].Parts.ConvertAll(q => tree.Track(track.Layer, q)).ToArray();
        }
        Painted();
        return (whole, pieces);
    }
}
