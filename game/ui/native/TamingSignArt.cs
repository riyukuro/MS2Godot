using System.Runtime.CompilerServices;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the taming gauges over the field pets (<see cref="TamingSign"/>) are drawn from: the frame of the gauge's movie, and its
/// bar in the four grades, stretched as the movie stretches it.</summary>
public sealed class TamingSignArt : HeadSignArt
{
    public const string Movie = "uitamingbar";
    const string Whole = "entity_TamingBar", Bar = "m_bar";

    static readonly ConditionalWeakTable<UiAssets, TamingSignArt> all = new();

    NativePicture back, front;
    string bar;
    Transform2D at;
    float high;

    TamingSignArt(UiAssets assets) : base(assets, Movie, "taming gauges", Ask, NativeWindowArt.StartPart(assets, Movie, TamingSignArt.Ask)) { LayOutAhead(); }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static TamingSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new TamingSignArt(a));

    public static void Ask(NativePictures pics)
    {
        Behind(pics);
        Over(pics);
        if (pics.ClassOf(Whole, Bar) is not { } bar) return;
        for (int i = 0; i < TamingSteps.Grades; i++) pics.Stretch(bar, TamingSteps.Whole, High(pics, bar), frame: i * TamingSteps.Grade);
    }

    // the gauge's own shapes lie below and above the bar
    static NativePicture Behind(NativePictures pics) => pics.Part(Whole, "back", Unnamed, 0, Transform2D.Identity, to: 1);
    static NativePicture Over(NativePictures pics) => pics.Part(Whole, "front", Unnamed, 0, Transform2D.Identity, from: 3);
    static bool Unnamed(string name, string symbol) => name == null;
    static float High(NativePictures pics, string bar) => SizeOf(pics, bar).Y;
    static Vector2 SizeOf(NativePictures pics, string bar) => (pics.BoundsOf(bar) ?? default).Size;

    protected override string LayOut(NativePictures pics)
    {
        if (pics.ClassOf(Whole, Bar) is not { } found || pics.TransformOf(Whole, Bar) is not { } place) return "the gauge's bar";
        (bar, at, high) = (found, place, High(pics, found));
        (back, front) = (Behind(pics), Over(pics));
        if (back.Quads.Count == 0 || front.Quads.Count == 0) return "the gauge's frame";
        for (int i = 0; i < TamingSteps.Grades; i++)
            if (pics.FrameOf(bar, "rank" + (char)('1' + i)) != i * TamingSteps.Grade) return "the bar's grades";
        return Mathf.RoundToInt(SizeOf(pics, bar).X) == TamingSteps.Whole ? null : "the bar's width";
    }

    /// <summary>Makes the items of a gauge in <paramref name="tree"/>; gives the layer of its bar.</summary>
    internal DrawLayer Build(LayerTree tree)
    {
        if (back.Quads[0].Tex == null) TakePages();
        tree.Put(tree.Root, back);
        var layer = tree.Add(tree.Root);
        RenderingServer.CanvasItemSetTransform(layer.Id, at);
        tree.Put(tree.Root, front);
        Painted();
        return layer;
    }

    /// <summary>Draws the bar in a width and a grade.</summary>
    internal void Fill(DrawLayer layer, float width, int frame)
    {
        layer.Clear();
        if (width <= 0) return;
        var p = Art.Pictures.Stretch(bar, width, high, frame: frame);
        for (int i = 0; i < p.Quads.Count;) i = p.DrawRun(layer.Id, i);
    }
}
