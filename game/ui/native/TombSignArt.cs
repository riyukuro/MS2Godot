using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the gauge over a tomb (<see cref="TombSign"/>) is drawn from: the pictures of its movie, how they move and fade, and how far
/// the bar shows in each frame.</summary>
public sealed class TombSignArt : HeadSignArt
{
    public const string Movie = "uitombgaugebar";
    const string Whole = "tombGaugeBar", Seconds = "m_remainTime";

    static readonly ConditionalWeakTable<UiAssets, TombSignArt> all = new();

    // the children of one depth follow one another in time and show the same picture: they are one part here
    NativeSweep.Part[] under, bar;
    Rect2[] holes;
    PictureText seconds;

    TombSignArt(UiAssets assets) : base(assets, Movie, "gauges over tombs", Ask, NativeWindowArt.StartPart(assets, Movie, TombSignArt.Ask)) { LayOutAhead(); }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static TombSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new TombSignArt(a));

    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Whole);
        Field(pics);
    }

    static PictureText Field(NativePictures pics) =>
        pics.Part(Whole, Seconds, static (n, _) => n == Seconds, 0, Transform2D.Identity).Texts is { Count: > 0 } t ? t[0] : null;

    internal double Fps { get; private set; }

    protected override string LayOut(NativePictures pics)
    {
        var clip = pics.Tracks(Whole);
        Fps = clip.Fps;
        seconds = Field(pics);
        if (clip.Frames <= TombSteps.Last || pics.FrameOf(Whole, "normal") != TombSteps.Rest) return "the frames of the coming";
        for (int stage = 0; stage < TombSteps.Stages; stage++)
            if (pics.FrameOf(Whole, "hit" + stage) != TombSteps.FirstOf(stage)) return "the frames of a hit";
        var parts = clip.Parts.Where(p => p.Name != Seconds).GroupBy(p => p.Depth).OrderBy(g => g.Key).ToArray();
        under = parts.Where(g => g.All(p => p.Behind == null)).Select(g => Joined(g, clip.Frames)).ToArray();
        bar = parts.Where(g => g.All(p => p.Behind != null)).Select(g => Joined(g, clip.Frames)).ToArray();
        if (bar.Length == 0 || under.Length + bar.Length != parts.Length) return "how far the bar shows";
        holes = new Rect2[clip.Frames];
        foreach (var p in clip.Parts)
            if (p.Behind is { } hole)
                for (int f = p.First; f < p.Frames.Length && f < hole.Frames.Length; f++) holes[f] = hole.Frames[f] * hole.Box;
        return null;
    }

    static NativeSweep.Part Joined(IGrouping<int, NativeSweep.Part> parts, int count)
    {
        var first = parts.First();
        var frames = new (Transform2D, Color)[count];
        Array.Fill(frames, (Transform2D.Identity, Colors.Transparent));
        foreach (var p in parts) for (int f = p.First; f < p.Frames.Length && f < count; f++) frames[f] = p.Frames[f];
        return new NativeSweep.Part { Depth = first.Depth, Pictures = first.Pictures, Add = first.Add, Frames = frames };
    }

    /// <summary>The items of one gauge.</summary>
    internal sealed class Parts
    {
        internal LayerTrack[] Tracks;
        internal DrawLayer Hole, Seconds;
        internal Rect2[] Holes;
        Rect2 hole;

        public void Show(int frame)
        {
            foreach (var t in Tracks) t.Show(frame);
            if (Holes[frame] == hole) return;
            RenderingServer.CanvasItemSetCustomRect(Hole.Id, true, hole = Holes[frame]);
        }
    }

    internal Parts Build(LayerTree tree)
    {
        if (bar[0].Pictures[0].Quads[0].Tex == null) TakePages();
        var parts = new Parts { Holes = holes };
        var below = Array.ConvertAll(under, p => tree.Track(tree.Root, p));
        parts.Hole = tree.Add(tree.Root);
        RenderingServer.CanvasItemSetClip(parts.Hole.Id, true);
        parts.Tracks = [.. below, .. Array.ConvertAll(bar, p => tree.Track(parts.Hole, p))];
        parts.Seconds = tree.Add(tree.Root);
        Painted();
        return parts;
    }

    /// <summary>The seconds a player who is down has left, in the middle of their field.</summary>
    internal void Write(Parts parts, CanvasItem host, float zoom, string text)
    {
        parts.Seconds.Clear();
        if (seconds is not { } t || string.IsNullOrEmpty(text)) return;
        Art.Text.Follow(host);
        Art.Text.Zoom = zoom;
        Art.Text.Draw(parts.Seconds.Id, t.Style, text, t.Rect, t.Start, t.Scale, t.Style.Color, parts.Seconds.Pages);
        Art.Text.Zoom = 1;
        TextPainter.End();
    }
}
