using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the shield gauges over the heads (<see cref="ShieldSign"/>) are drawn from: the pictures of the gauge's movie, and how its
/// parts move and fade.</summary>
public sealed class ShieldSignArt : HeadSignArt
{
    public const string Movie = "uishieldbar";
    const string Whole = "UIShieldBar", Shield = Whole + "/m_shield", Gauge = Shield + "/m_gauge", Bar = Gauge + "/gauge";

    static readonly ConditionalWeakTable<UiAssets, ShieldSignArt> all = new();

    NativeSweep body, gauge;
    NativePicture bar;
    Transform2D at;

    ShieldSignArt(UiAssets assets) : base(assets, Movie, "shield gauges", Ask, NativeWindowArt.StartPart(assets, Movie, ShieldSignArt.Ask)) { LayOutAhead(); }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static ShieldSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new ShieldSignArt(a));

    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Shield);
        pics.Tracks(Gauge);
        pics.Get(Bar);
    }

    /// <summary>The gauge's whole width, rounded up.</summary>
    internal int Width { get; private set; }
    internal double Fps => body.Fps;

    protected override string LayOut(NativePictures pics)
    {
        (body, gauge, bar) = (pics.Tracks(Shield), pics.Tracks(Gauge), pics.Get(Bar));
        if (pics.TransformOf(Whole, "m_shield") is not { } place) return "the gauge's place";
        at = place;
        if (!body.Parts.Any(p => p.Name == "m_gauge") || !gauge.Parts.Any(p => p.Name == "gauge")) return "the gauge";
        if (body.Frames <= ShieldSteps.Gone || pics.FrameOf(Shield, "_hide") != ShieldSteps.Hide) return "the frames of the opening";
        if (gauge.Frames != ShieldSteps.Rest + 1 || pics.FrameOf(Gauge, "defence") != ShieldSteps.Defence) return "the frames of the flash";
        Width = Mathf.CeilToInt(WidthOf(pics) - 0.01f);
        return Width > 0 ? null : "the gauge's size";
    }

    // the movie's component keeps the size it was made with: all parts of the first frames, whether they show or not
    float WidthOf(NativePictures pics)
    {
        Rect2? box = null;
        void Add(NativeSweep clip)
        {
            foreach (var p in clip.Parts)
            {
                if (p.First > 0) continue;
                var own = p.Name switch
                {
                    "m_gauge" => null,
                    "gauge" => pics.BoundsOf(Bar),
                    _ => p.Pictures[0].Bounds,
                };
                if (own is { } b) box = box is { } all ? all.Merge(p.Frames[0].Xf * b) : p.Frames[0].Xf * b;
            }
        }
        // the gauge stands in the clip as it is
        Add(gauge);
        Add(body);
        return (box ?? default).Size.X * at.X.Length();
    }

    /// <summary>Makes the items of a gauge in <paramref name="tree"/>: the parts of the clip, those of the gauge in it, and the bar.</summary>
    internal (LayerTrack[] Body, LayerTrack[] Gauge, DrawLayer Bar) Build(LayerTree tree)
    {
        if (bar.Quads[0].Tex == null) TakePages();
        var shield = tree.Add(tree.Root);
        RenderingServer.CanvasItemSetTransform(shield.Id, at);
        DrawLayer inner = null, filled = null;
        var outer = body.Parts.ConvertAll(p =>
        {
            var track = tree.Track(shield, p);
            if (p.Name == "m_gauge") inner = track.Layer;
            return track;
        }).ToArray();
        var parts = gauge.Parts.ConvertAll(p =>
        {
            var track = tree.Track(inner, p);
            if (p.Name != "gauge") return track;
            filled = tree.Add(track.Layer);
            tree.Put(filled, bar);
            return track;
        }).ToArray();
        Painted();
        return (outer, parts, filled);
    }
}
